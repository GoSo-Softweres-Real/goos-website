const CORS = {
  'Access-Control-Allow-Origin': '*',
  'Access-Control-Allow-Methods': 'GET,POST,OPTIONS',
  'Access-Control-Allow-Headers': 'Content-Type',
};
const STORE_KEY = 'goos-store-items';
const MAX_ITEMS = 500;

async function readItems(env) {
  if (!env.STORE_KV) return [];
  try {
    const raw = await env.STORE_KV.get(STORE_KEY);
    const list = raw ? JSON.parse(raw) : [];
    return Array.isArray(list) ? list : [];
  } catch { return []; }
}

function clean(v, max) {
  return String(v == null ? '' : v).replace(/[\u0000-\u001f\u007f]/g, ' ').trim().slice(0, max);
}

export default {
  async fetch(request, env) {
    const url = new URL(request.url);
    const cors = CORS;
    if (request.method === 'OPTIONS') return new Response(null, { headers: cors });

    if (url.pathname === '/health') {
      return Response.json({ ok: true, service: 'goos-payments', stripe: !!env.STRIPE_SECRET_KEY, store: !!env.STORE_KV, abstractCompanyEnrichment: !!env.ABSTRACT_COMPANY_ENRICHMENT_API_KEY }, { headers: cors });
    }

    // ===== GoOS software update API =====
    if ((url.pathname === '/update' || url.pathname === '/software-update' || url.pathname === '/api/update') && request.method === 'GET') {
      try {
        const upstream = 'https://raw.githubusercontent.com/GoSo-Softweres-Real/goos-website/main/api/software-update.json';
        const r = await fetch(upstream, {
          headers: { 'User-Agent': 'GoOS-Cloudflare-Worker', 'Cache-Control': 'no-cache', 'Pragma': 'no-cache' },
          cf: { cacheTtl: 0, cacheEverything: false }
        });
        const data = await r.json();
        const product = (typeof data.product === 'string' && data.product.includes('GoOS 1'))
          ? 'GoOS 1™'
          : data.product;
        const body = JSON.stringify({ ok: true, source: upstream, ...data, product }, null, 2);
        return new Response(body, { headers: { ...cors, 'Content-Type': 'application/json; charset=utf-8', 'Cache-Control': 'no-store' } });
      } catch (e) {
        return new Response(JSON.stringify({ ok: false, error: 'Update lookup failed' }, null, 2), { status: 502, headers: { ...cors, 'Content-Type': 'application/json; charset=utf-8' } });
      }
    }

    // ===== GoOS / PlayForge public status =====
    if (url.pathname === '/status' && request.method === 'GET') {
      return Response.json({
        ok: true,
        service: 'goso-softweres-cloud',
        products: {
          goos: { name: 'GoOS 1 Trademark', status: 'online', updateApi: '/update' },
          playforge: { name: 'PlayForge', status: 'online', note: 'PlayForge public status endpoint' }
        },
        time: new Date().toISOString()
      }, { headers: cors });
    }

    // ===== Abstract Company Enrichment (server-side key only) =====
    if (url.pathname === '/company-enrich' && request.method === 'GET') {
      const domain = clean(url.searchParams.get('domain') || '', 200);
      if (!domain) return Response.json({ error: 'Missing domain query param' }, { status: 400, headers: cors });
      if (!env.ABSTRACT_COMPANY_ENRICHMENT_API_KEY) return Response.json({ error: 'ABSTRACT_COMPANY_ENRICHMENT_API_KEY not configured' }, { status: 503, headers: cors });
      try {
        const api = 'https://companyenrichment.abstractapi.com/v1/?api_key=' + encodeURIComponent(env.ABSTRACT_COMPANY_ENRICHMENT_API_KEY) + '&domain=' + encodeURIComponent(domain);
        const r = await fetch(api, { headers: { 'User-Agent': 'GoOS-Cloudflare-Worker' } });
        const data = await r.json();
        return Response.json({ ok: r.ok, domain, data }, { status: r.status, headers: cors });
      } catch (e) {
        return Response.json({ error: 'Company enrichment failed' }, { status: 502, headers: cors });
      }
    }

    // ===== GoSo Store community API =====
    if (url.pathname === '/store/list' && request.method === 'GET') {
      const items = await readItems(env);
      return Response.json({ ok: true, count: items.length, items }, { headers: cors });
    }

    if (url.pathname === '/store/submit' && request.method === 'POST') {
      if (!env.STORE_KV) return Response.json({ error: 'Store storage is not configured yet.' }, { status: 503, headers: cors });
      let body;
      try { body = await request.json(); } catch { return Response.json({ error: 'Invalid JSON body' }, { status: 400, headers: cors }); }
      const name = clean(body.name, 80);
      const description = clean(body.description, 600);
      const type = clean(body.type, 12).toLowerCase() === 'game' ? 'game' : 'app';
      const author = clean(body.author || body.developer, 60);
      const url = clean(body.url, 500);
      if (name.length < 2) return Response.json({ error: 'Name must be at least 2 characters.' }, { status: 400, headers: cors });
      if (description.length < 5) return Response.json({ error: 'Description must be at least 5 characters.' }, { status: 400, headers: cors });
      if (author.length < 2) return Response.json({ error: 'Developer/author name is required.' }, { status: 400, headers: cors });
      if (url && !/^https?:\/\//i.test(url)) return Response.json({ error: 'Link URL must start with http:// or https://' }, { status: 400, headers: cors });
      let price = Number(body.price);
      if (!isFinite(price) || price < 0) price = 0;
      price = Math.round(price * 100) / 100;
      const currency = clean(body.currency || 'aud', 6).toLowerCase();
      const email = clean(body.email, 120);
      const items = await readItems(env);
      if (items.length >= MAX_ITEMS) return Response.json({ error: 'Store submission limit reached.' }, { status: 507, headers: cors });
      const item = {
        id: 'sub-' + Date.now().toString(36) + '-' + Math.random().toString(36).slice(2, 8),
        name, description, type, author, url, price, currency, email,
        submittedAt: new Date().toISOString(),
      };
      items.unshift(item);
      await env.STORE_KV.put(STORE_KEY, JSON.stringify(items));
      return Response.json({ ok: true, item }, { status: 201, headers: cors });
    }

    if (url.pathname === '/create-checkout-session' && request.method === 'POST') {
      if (!env.STRIPE_SECRET_KEY) return Response.json({ error: 'Missing STRIPE_SECRET_KEY' }, { status: 500, headers: cors });
      const body = await request.json().catch(() => ({}));
      const name = String(body.name || 'GoOS item').slice(0, 120);
      const amount = Math.max(50, Math.min(999999, Math.round(Number(body.amountCents || 0))));
      const currency = String(body.currency || 'usd').toLowerCase();
      const quantity = Math.max(1, Math.min(99, Math.round(Number(body.quantity || 1))));
      const successUrl = String(body.successUrl || 'https://goso-softweres-real.github.io/goos-website/?payment=success');
      const cancelUrl = String(body.cancelUrl || 'https://goso-softweres-real.github.io/goos-website/?payment=cancel');

      const form = new URLSearchParams();
      form.set('ui_mode', 'hosted');
      form.set('billing_address_collection', 'auto');
      form.set('phone_number_collection[enabled]', 'false');
      form.set('automatic_tax[enabled]', 'false');
      form.set('allow_promotion_codes', 'false');
      form.set('submit_type', 'auto');
      form.set('custom_text[submit][message]', 'GoOS / GoSo Softwares purchase');
      form.set('metadata[integration_identifier]', 'hosted_mobile_app_0001');
      form.set('metadata[origin_context]', 'mobile_app');
      form.set('mode', 'payment');
      form.set('success_url', successUrl + '&session_id={CHECKOUT_SESSION_ID}');
      form.set('cancel_url', cancelUrl);
      form.set('line_items[0][quantity]', String(quantity));
      form.set('line_items[0][price_data][currency]', currency);
      form.set('line_items[0][price_data][unit_amount]', String(amount));
      form.set('line_items[0][price_data][product_data][name]', name);
      if (body.email) form.set('customer_email', String(body.email));
      form.set('metadata[goos_item_id]', String(body.itemId || ''));
      form.set('metadata[goos_account]', String(body.accountId || ''));

      const stripeRes = await fetch('https://api.stripe.com/v1/checkout/sessions', {
        method: 'POST',
        headers: { 'Authorization': 'Bearer ' + env.STRIPE_SECRET_KEY, 'Content-Type': 'application/x-www-form-urlencoded' },
        body: form.toString(),
      });
      const data = await stripeRes.json();
      if (!stripeRes.ok) return Response.json({ error: data?.error?.message || 'Stripe error', details: data }, { status: stripeRes.status, headers: cors });
      return Response.json({ id: data.id, url: data.url }, { headers: cors });
    }

    if (url.pathname === '/session' && request.method === 'GET') {
      if (!env.STRIPE_SECRET_KEY) return Response.json({ error: 'Missing STRIPE_SECRET_KEY' }, { status: 500, headers: cors });
      const id = url.searchParams.get('id');
      if (!id) return Response.json({ error: 'Missing id' }, { status: 400, headers: cors });
      const stripeRes = await fetch('https://api.stripe.com/v1/checkout/sessions/' + encodeURIComponent(id), {
        headers: { 'Authorization': 'Bearer ' + env.STRIPE_SECRET_KEY }
      });
      const data = await stripeRes.json();
      if (!stripeRes.ok) return Response.json({ error: data?.error?.message || 'Stripe error' }, { status: stripeRes.status, headers: cors });
      return Response.json({ id: data.id, status: data.status, payment_status: data.payment_status, amount_total: data.amount_total, currency: data.currency, customer_email: data.customer_details?.email || data.customer_email || null }, { headers: cors });
    }

    return Response.json({ error: 'Not found' }, { status: 404, headers: cors });
  }
};

const CORS = {
  'Access-Control-Allow-Origin': '*',
  'Access-Control-Allow-Methods': 'GET,POST,OPTIONS',
  'Access-Control-Allow-Headers': 'Content-Type,Stripe-Signature',
};
const STORE_KEY = 'goos-store-items';
const MAX_ITEMS = 500;
const EVENTS_KEY = 'goos-stripe-events';
const MAX_EVENTS = 50;
const OS_PRICE_CENTS = 560;
const OS_CURRENCY = 'aud';
const OS_CATALOG = [
  { id: 'goos-laptop', name: 'GoOS 1™ Laptop OS', exe: 'GoOS.exe', release: '26G02', desc: 'Laptop edition — desktop productivity, gaming dashboard, GoSo Store, files, apps, settings, updates and GoOS frame.' },
  { id: 'gowatchos', name: 'GoWatchOS 1 Trademark', exe: 'GoWatchOS.exe', release: 'GoWatchOS-1.0.0', desc: 'Smartwatch OS with Metro live-tile UI — GoCall, People, Chat, Mail, Store, Web, Weather, Map, Markets, Fitness, Heart, Battery, Voice and Water.' },
  { id: 'smart-clock', name: 'GoOS 1™ Smart Clock OS', exe: 'GoOS-SmartClock.exe', release: 'GoOS-Editions-1.0.0', desc: 'Clock, alarms, weather, calendar glance and smart-home style PC controls dashboard.' },
  { id: 'tv', name: 'GoOS 1™ TV OS', exe: 'GoOS-TV.exe', release: 'GoOS-Editions-1.0.0', desc: 'Big-screen launcher for games, streaming, media and remote-friendly navigation.' },
  { id: 'phone', name: 'GoOS 1™ Phone OS', exe: 'GoOS-Phone.exe', release: 'GoOS-Editions-1.0.0', desc: 'Phone-style launcher with apps, calls/messages links, camera/media and Link To GoOS.' },
  { id: 'pc', name: 'GoOS 1™ PC OS', exe: 'GoOS-PC.exe', release: 'GoOS-Editions-1.0.0', desc: 'Desktop productivity and gaming dashboard with files, apps, settings and updates.' },
  { id: 'console', name: 'GoOS 1™ Gaming Console OS', exe: 'GoOS-Console.exe', release: 'GoOS-Editions-1.0.0', desc: 'Controller-first gaming home with GoGaming, store, library and Game Bar.' },
  { id: 'tablet', name: 'GoOS 1™ Tablet OS', exe: 'GoOS-Tablet.exe', release: 'GoOS-Editions-1.0.0', desc: 'Touch-first layout with split apps, pen, keyboard, media and games.' }
];

function genLicenseCode() {
  const A = 'ABCDEFGHJKLMNPQRSTUVWXYZ23456789';
  const part = () => { let s = ''; const r = crypto.getRandomValues(new Uint8Array(4)); for (let i = 0; i < 4; i++) s += A[r[i] % A.length]; return s; };
  return 'GOOS-' + part() + '-' + part() + '-' + part();
}

async function issueLicense(env, osId, sessionId, email) {
  if (!env.STORE_KV || !osId || !sessionId) return null;
  try {
    const existing = await env.STORE_KV.get('goos-license-by-session:' + sessionId);
    if (existing) return existing;
    let code = genLicenseCode();
    for (let i = 0; i < 5; i++) {
      const clash = await env.STORE_KV.get('goos-license:' + code);
      if (!clash) break;
      code = genLicenseCode();
    }
    const rec = { code, osId, sessionId, email: email || '', createdAt: new Date().toISOString(), redeemedBy: null, redeemedAt: null, active: true };
    await env.STORE_KV.put('goos-license:' + code, JSON.stringify(rec));
    await env.STORE_KV.put('goos-license-by-session:' + sessionId, code, { expirationTtl: 60 * 60 * 24 * 365 });
    return code;
  } catch { return null; }
}


function json(data, status = 200, extraHeaders = {}) {
  return new Response(JSON.stringify(data, null, 2), {
    status,
    headers: { ...CORS, 'Content-Type': 'application/json; charset=utf-8', ...extraHeaders }
  });
}

async function readEvents(env) {
  if (!env.STORE_KV) return [];
  try { const raw = await env.STORE_KV.get(EVENTS_KEY); const list = raw ? JSON.parse(raw) : []; return Array.isArray(list) ? list : []; } catch { return []; }
}

async function pushEvent(env, evt) {
  if (!env.STORE_KV) return;
  const list = await readEvents(env);
  list.unshift(evt);
  await env.STORE_KV.put(EVENTS_KEY, JSON.stringify(list.slice(0, MAX_EVENTS)));
}

async function markFulfilled(env, sessionId, record) {
  if (!env.STORE_KV || !sessionId) return;
  await env.STORE_KV.put('goos-fulfill-' + sessionId, JSON.stringify(record), { expirationTtl: 60 * 60 * 24 * 90 });
}
async function getFulfilled(env, sessionId) {
  if (!env.STORE_KV || !sessionId) return null;
  try { const raw = await env.STORE_KV.get('goos-fulfill-' + sessionId); return raw ? JSON.parse(raw) : null; } catch { return null; }
}

async function verifyStripeSignature(rawBody, header, secret) {
  if (!header || !secret) return { ok: false, reason: 'missing' };
  const parts = Object.fromEntries(header.split(',').map(p => { const i = p.indexOf('='); return i > -1 ? [p.slice(0, i), p.slice(i + 1)] : [p, '']; }));
  const t = parts.t; const v1 = parts.v1;
  if (!t || !v1) return { ok: false, reason: 'malformed' };
  const signed = `${t}.${rawBody}`;
  const key = await crypto.subtle.importKey('raw', new TextEncoder().encode(secret), { name: 'HMAC', hash: 'SHA-256' }, false, ['sign']);
  const sig = await crypto.subtle.sign('HMAC', key, new TextEncoder().encode(signed));
  const hex = [...new Uint8Array(sig)].map(b => b.toString(16).padStart(2, '0')).join('');
  // constant-time-ish compare
  if (hex.length !== v1.length) return { ok: false, reason: 'mismatch' };
  let diff = 0; for (let i = 0; i < hex.length; i++) diff |= hex.charCodeAt(i) ^ v1.charCodeAt(i);
  // tolerate 5 min replay window
  const age = Math.abs(Date.now() / 1000 - Number(t));
  if (age > 300) return { ok: false, reason: 'timestamp' };
  return { ok: diff === 0, reason: diff === 0 ? 'ok' : 'mismatch' };
}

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
      return json({ ok: true, service: 'goos-payments', stripe: !!env.STRIPE_SECRET_KEY, webhook: !!env.STRIPE_WEBHOOK_SECRET, store: !!env.STORE_KV, abstractCompanyEnrichment: !!env.ABSTRACT_COMPANY_ENRICHMENT_API_KEY, os: true, osPriceCents: OS_PRICE_CENTS, osCurrency: OS_CURRENCY, endpoints: ['/create-checkout-session','/session','/webhook','/webhook/events','/fulfillment','/config','/store/list','/store/submit','/update','/status','/os/catalog','/os/checkout','/os/fulfill','/os/redeem'] });
    }

    if (url.pathname === '/config' && request.method === 'GET') {
      return json({
        ok: true,
        stripeEnabled: !!env.STRIPE_SECRET_KEY,
        publishableKey: env.STRIPE_PUBLISHABLE_KEY || null,
        mode: (env.STRIPE_SECRET_KEY || '').startsWith('sk_live_') ? 'live' : ((env.STRIPE_SECRET_KEY || '').startsWith('sk_test_') ? 'test' : 'unknown'),
        currency: env.DEFAULT_CURRENCY || 'usd',
        successUrl: 'https://goso-softweres-real.github.io/goos-website/?payment=success',
        cancelUrl: 'https://goso-softweres-real.github.io/goos-website/?payment=cancel'
      });
    }

    // ===== Stripe webhook (required for fulfillment / async payment methods) =====
    if (url.pathname === '/webhook' && request.method === 'POST') {
      const raw = await request.text();
      let event;
      if (env.STRIPE_WEBHOOK_SECRET) {
        const sig = await verifyStripeSignature(raw, request.headers.get('stripe-signature') || '', env.STRIPE_WEBHOOK_SECRET);
        if (!sig.ok) return json({ error: 'Invalid webhook signature', reason: sig.reason }, 400);
      }
      try { event = JSON.parse(raw); } catch { return json({ error: 'Invalid JSON' }, 400); }
      const type = event?.type || 'unknown';
      const obj = event?.data?.object || {};
      const record = {
        id: event?.id || null,
        type,
        created: event?.created || null,
        receivedAt: new Date().toISOString(),
        sessionId: obj.id || obj.checkout_session || null,
        paymentStatus: obj.payment_status || obj.status || null,
        amountTotal: obj.amount_total ?? null,
        currency: obj.currency || null,
        livemode: !!event?.livemode
      };
      // Fulfillment should be gated on payment_status != 'unpaid' for completed/async_succeeded.
      if (type === 'checkout.session.completed' || type === 'checkout.session.async_payment_succeeded') {
        record.fulfill = !!(obj.payment_status && obj.payment_status !== 'unpaid');
        if (record.fulfill) {
          await markFulfilled(env, obj.id || '', {
            fulfilled: true,
            sessionId: obj.id || '',
            paymentStatus: obj.payment_status || '',
            amountTotal: obj.amount_total ?? null,
            currency: obj.currency || null,
            itemId: obj.metadata?.goos_item_id || '',
            osId: obj.metadata?.goos_os_id || '',
            accountId: obj.metadata?.goos_account || '',
            source: obj.metadata?.source || '',
            fulfilledAt: new Date().toISOString(),
            eventType: type
          });
          if (obj.metadata?.goos_os_id) {
            await issueLicense(env, obj.metadata.goos_os_id, obj.id || '', obj.customer_details?.email || obj.customer_email || '');
          }
        }
      }
      if (type === 'checkout.session.async_payment_failed') {
        record.fulfill = false;
      }
      await pushEvent(env, record);
      return json({ received: true, type, id: record.id, fulfilled: !!record.fulfill });
    }

    if (url.pathname === '/webhook/events' && request.method === 'GET') {
      const events = await readEvents(env);
      return json({ ok: true, count: events.length, events: events.slice(0, 20) });
    }

    // Fulfillment check (used by GoOS app before granting digital goods)
    if (url.pathname === '/fulfillment' && request.method === 'GET') {
      const id = clean(url.searchParams.get('id') || url.searchParams.get('session_id') || '', 200);
      if (!id) return json({ error: 'Missing id' }, 400);
      const rec = await getFulfilled(env, id);
      if (rec && rec.fulfilled) return json({ ok: true, fulfilled: true, ...rec });
      // Fallback: verify session directly with Stripe when secret is configured
      if (env.STRIPE_SECRET_KEY) {
        try {
          const stripeRes = await fetch('https://api.stripe.com/v1/checkout/sessions/' + encodeURIComponent(id), { headers: { 'Authorization': 'Bearer ' + env.STRIPE_SECRET_KEY } });
          const data = await stripeRes.json().catch(() => ({}));
          const paid = stripeRes.ok && data.payment_status === 'paid';
          if (paid) {
            const record = { fulfilled: true, sessionId: data.id, paymentStatus: data.payment_status, amountTotal: data.amount_total ?? null, currency: data.currency || null, itemId: data.metadata?.goos_item_id || '', osId: data.metadata?.goos_os_id || '', accountId: data.metadata?.goos_account || '', source: data.metadata?.source || '', fulfilledAt: new Date().toISOString(), eventType: 'session_lookup' };
            await markFulfilled(env, data.id, record);
            return json({ ok: true, ...record });
          }
          return json({ ok: true, fulfilled: false, paymentStatus: data.payment_status || null, status: data.status || null }, stripeRes.ok ? 200 : stripeRes.status);
        } catch (e) { return json({ ok: false, fulfilled: false, error: 'Lookup failed' }, 502); }
      }
      return json({ ok: true, fulfilled: false, reason: 'No webhook fulfillment record found' });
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


    // ===== GoOS 1 OS catalog / Stripe checkout / redeem =====
    if (url.pathname === '/os/catalog' && request.method === 'GET') {
      const items = OS_CATALOG.map(o => ({ ...o, price: (OS_PRICE_CENTS / 100).toFixed(2), priceCents: OS_PRICE_CENTS, currency: OS_CURRENCY }));
      return json({ ok: true, currency: OS_CURRENCY, priceCents: OS_PRICE_CENTS, price: (OS_PRICE_CENTS / 100).toFixed(2), items });
    }

    if (url.pathname === '/os/checkout' && request.method === 'POST') {
      if (!env.STRIPE_SECRET_KEY) return json({ error: 'Missing STRIPE_SECRET_KEY' }, 500);
      let body; try { body = await request.json(); } catch { return json({ error: 'Invalid JSON body' }, 400); }
      const osId = clean(body.osId || body.id || '', 40);
      const item = OS_CATALOG.find(o => o.id === osId);
      if (!item) return json({ error: 'Unknown OS id' }, 400);
      const base = 'https://goso-softweres-real.github.io/goos-website/hub/';
      const successUrl = base + '?paid=' + encodeURIComponent(osId) + '&session_id={CHECKOUT_SESSION_ID}';
      const cancelUrl = base + '?payment=cancel';
      const form = new URLSearchParams();
      form.set('mode', 'payment');
      form.set('success_url', successUrl);
      form.set('cancel_url', cancelUrl);
      form.set('line_items[0][quantity]', '1');
      form.set('line_items[0][price_data][currency]', OS_CURRENCY);
      form.set('line_items[0][price_data][unit_amount]', String(OS_PRICE_CENTS));
      form.set('line_items[0][price_data][product_data][name]', item.name + ' — GoOS 1 Trademark License');
      form.set('line_items[0][price_data][product_data][description]', 'Perpetual license for ' + item.exe + ' (A$5.60 AUD). Redeem the code on the GoOS Hub or in the app.');
      form.set('billing_address_collection', 'auto');
      form.set('metadata[goos_item_id]', 'os:' + osId);
      form.set('metadata[goos_os_id]', osId);
      form.set('metadata[goos_account]', clean(body.clientId || '', 80));
      form.set('metadata[source]', 'goos-hub');
      if (body.email && /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(String(body.email))) form.set('customer_email', String(body.email).slice(0, 200));
      const stripeRes = await fetch('https://api.stripe.com/v1/checkout/sessions', {
        method: 'POST',
        headers: { 'Authorization': 'Bearer ' + env.STRIPE_SECRET_KEY, 'Content-Type': 'application/x-www-form-urlencoded' },
        body: form.toString(),
      });
      const data = await stripeRes.json().catch(() => ({}));
      if (!stripeRes.ok) return json({ error: data?.error?.message || 'Stripe error', type: data?.error?.type, code: data?.error?.code }, stripeRes.status);
      return json({ ok: true, id: data.id, url: data.url, osId, name: item.name, price: (OS_PRICE_CENTS / 100).toFixed(2), currency: OS_CURRENCY });
    }

    if (url.pathname === '/os/fulfill' && request.method === 'GET') {
      const id = clean(url.searchParams.get('session_id') || url.searchParams.get('id') || '', 200);
      if (!id) return json({ error: 'Missing session_id' }, 400);
      let rec = await getFulfilled(env, id);
      let osId = rec?.osId || ((rec?.itemId || '').startsWith('os:') ? (rec?.itemId || '').replace('os:', '') : '');
      let email = rec?.email || '';
      if ((!rec || !rec.fulfilled) && env.STRIPE_SECRET_KEY) {
        try {
          const stripeRes = await fetch('https://api.stripe.com/v1/checkout/sessions/' + encodeURIComponent(id), { headers: { 'Authorization': 'Bearer ' + env.STRIPE_SECRET_KEY } });
          const data = await stripeRes.json().catch(() => ({}));
          if (stripeRes.ok && data.payment_status === 'paid') {
            osId = data.metadata?.goos_os_id || '';
            email = data.customer_details?.email || data.customer_email || '';
            rec = { fulfilled: true, sessionId: data.id, paymentStatus: data.payment_status, amountTotal: data.amount_total ?? null, currency: data.currency || null, itemId: data.metadata?.goos_item_id || '', osId, accountId: data.metadata?.goos_account || '', source: data.metadata?.source || '', email, fulfilledAt: new Date().toISOString(), eventType: 'session_lookup' };
            await markFulfilled(env, data.id, rec);
          } else {
            return json({ ok: true, fulfilled: false, paymentStatus: data.payment_status || null, status: data.status || null });
          }
        } catch (e) { return json({ ok: false, fulfilled: false, error: 'Lookup failed' }, 502); }
      }
      if (!rec || !rec.fulfilled) return json({ ok: true, fulfilled: false });
      if (osId) {
        const code = await issueLicense(env, osId, id, email);
        const item = OS_CATALOG.find(o => o.id === osId);
        return json({ ok: true, fulfilled: true, osId, name: item ? item.name : osId, code: code || null });
      }
      return json({ ok: true, fulfilled: true, osId: null, code: null });
    }

    if (url.pathname === '/os/redeem' && request.method === 'POST') {
      if (!env.STORE_KV) return json({ error: 'Store storage is not configured yet.' }, 503);
      let body; try { body = await request.json(); } catch { return json({ error: 'Invalid JSON body' }, 400); }
      const code = clean(body.code || '', 40).toUpperCase().replace(/[^A-Z0-9-]/g, '');
      const clientId = clean(body.clientId || '', 80);
      const wantOs = clean(body.osId || '', 40);
      if (!code) return json({ error: 'Enter a redemption code' }, 400);
      const raw = await env.STORE_KV.get('goos-license:' + code);
      if (!raw) return json({ error: 'Invalid redemption code' }, 404);
      let rec; try { rec = JSON.parse(raw); } catch { return json({ error: 'Invalid redemption record' }, 500); }
      if (!rec.active) return json({ error: 'This code is no longer active' }, 403);
      if (rec.redeemedBy && clientId && rec.redeemedBy !== clientId) return json({ error: 'This code has already been redeemed on another device' }, 409);
      if (wantOs && wantOs !== rec.osId) {
        const wantItem = OS_CATALOG.find(o => o.id === wantOs);
        return json({ error: 'This code is for ' + (OS_CATALOG.find(o => o.id === rec.osId)?.name || rec.osId) + ', not ' + (wantItem?.name || wantOs), osId: rec.osId }, 400);
      }
      if (clientId) { rec.redeemedBy = rec.redeemedBy || clientId; }
      rec.redeemedAt = rec.redeemedAt || new Date().toISOString();
      await env.STORE_KV.put('goos-license:' + code, JSON.stringify(rec));
      const item = OS_CATALOG.find(o => o.id === rec.osId);
      return json({ ok: true, osId: rec.osId, name: item ? item.name : rec.osId, code, redeemedAt: rec.redeemedAt });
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
      if (!env.STRIPE_SECRET_KEY) return json({ error: 'Missing STRIPE_SECRET_KEY' }, 500);
      const body = await request.json().catch(() => ({}));
      const name = clean(body.name || 'GoOS item', 120) || 'GoOS item';
      const amountCents = Math.max(50, Math.min(99999999, Math.round(Number(body.amountCents ?? (Number(body.amount || 0) * 100)) || 0)));
      const currency = clean(body.currency || env.DEFAULT_CURRENCY || 'usd', 10).toLowerCase() || 'usd';
      const quantity = Math.max(1, Math.min(99, Math.round(Number(body.quantity || 1))));
      const successUrl = String(body.successUrl || 'https://goso-softweres-real.github.io/goos-website/?payment=success');
      const cancelUrl = String(body.cancelUrl || 'https://goso-softweres-real.github.io/goos-website/?payment=cancel');
      if (!/^https?:\/\//i.test(successUrl) || !/^https?:\/\//i.test(cancelUrl)) return json({ error: 'Invalid success/cancel URL' }, 400);

      const form = new URLSearchParams();
      form.set('mode', 'payment');
      form.set('ui_mode', 'hosted_page');
      form.set('success_url', successUrl + (successUrl.includes('?') ? '&' : '?') + 'session_id={CHECKOUT_SESSION_ID}');
      form.set('cancel_url', cancelUrl);
      form.set('line_items[0][quantity]', String(quantity));
      form.set('line_items[0][price_data][currency]', currency);
      form.set('line_items[0][price_data][unit_amount]', String(amountCents));
      form.set('line_items[0][price_data][product_data][name]', name);
      form.set('billing_address_collection', 'auto');
      // Do not set payment_method_types (Stripe best practice: dynamic payment methods).
      if (body.email && /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(String(body.email))) form.set('customer_email', String(body.email).slice(0, 200));
      form.set('metadata[goos_item_id]', clean(body.itemId || '', 120));
      form.set('metadata[goos_account]', clean(body.accountId || '', 120));
      form.set('metadata[source]', clean(body.source || 'goos', 40));

      const stripeRes = await fetch('https://api.stripe.com/v1/checkout/sessions', {
        method: 'POST',
        headers: { 'Authorization': 'Bearer ' + env.STRIPE_SECRET_KEY, 'Content-Type': 'application/x-www-form-urlencoded' },
        body: form.toString(),
      });
      const data = await stripeRes.json().catch(() => ({}));
      if (!stripeRes.ok) return json({ error: data?.error?.message || 'Stripe error', type: data?.error?.type, code: data?.error?.code }, stripeRes.status);
      return json({ ok: true, id: data.id, url: data.url });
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

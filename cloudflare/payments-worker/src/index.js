export default {
  async fetch(request, env) {
    const url = new URL(request.url);
    const cors = {
      'Access-Control-Allow-Origin': '*',
      'Access-Control-Allow-Methods': 'GET,POST,OPTIONS',
      'Access-Control-Allow-Headers': 'Content-Type',
    };
    if (request.method === 'OPTIONS') return new Response(null, { headers: cors });

    if (url.pathname === '/health') {
      return Response.json({ ok: true, service: 'goos-payments', stripe: !!env.STRIPE_SECRET_KEY }, { headers: cors });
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
      // fixed_by_ui (Checkout Studio)
      form.set('ui_mode', 'hosted'); // hosted_page for Stripe SDK >= 21.0.0; direct REST uses hosted
      form.set('billing_address_collection', 'auto');
      form.set('phone_number_collection[enabled]', 'false');
      form.set('automatic_tax[enabled]', 'false');
      form.set('allow_promotion_codes', 'false');
      form.set('submit_type', 'auto');
      // custom params (kept; not Studio-controlled): integration/origin metadata
      form.set('custom_text[submit][message]', 'GoOS / GoSo Softwares purchase');
      // fixed_by_ui identifiers
      form.set('metadata[integration_identifier]', 'hosted_mobile_app_0001');
      form.set('metadata[origin_context]', 'mobile_app');
      // sample_only / app-configured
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
      // payment_method_collection is only included for subscription mode (rule 8)
      // if (mode === 'subscription') form.set('payment_method_collection', 'always');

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

# GoOS Payments Worker (Stripe Checkout)

Creates Stripe Checkout sessions for GoOS / GoSo Store.

## Setup
1. Configure Cloudflare/Wrangler auth.
2. Set the secret (never commit it): `wrangler secret put STRIPE_SECRET_KEY`
3. Deploy: `wrangler deploy`

## Endpoints
- `POST /create-checkout-session` JSON: {name, amountCents, currency, quantity, itemId, accountId, email, successUrl, cancelUrl}
- `GET /session?id=cs_...`
- `GET /health`

Use publishable key on client side only if needed. Secret key must stay in Worker secret.


## Additional endpoints
- `GET /update` (also /software-update, /api/update) - proxies latest GoOS software update manifest
- `GET /status` - public GoOS / PlayForge status
- `GET /company-enrich?domain=example.com` - Abstract Company Enrichment proxy (requires secret `ABSTRACT_COMPANY_ENRICHMENT_API_KEY`)

## Secrets
- `wrangler secret put STRIPE_SECRET_KEY`
- `wrangler secret put ABSTRACT_COMPANY_ENRICHMENT_API_KEY` (for company enrichment)

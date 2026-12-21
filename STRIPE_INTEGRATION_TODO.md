# Stripe Integration TODO (GoOS / GoSo Store)

## Scenario
Scenario A — Existing Checkout Session creation found/used.

**File containing Checkout Session creation:**
- [cloudflare/payments-worker/src/index.js](cloudflare/payments-worker/src/index.js)

## Values to Replace

The following values are placeholders/sample-configured and must be reviewed before going live.

| Field | Current Value | What to Set |
|-------|--------------|-------------|
| `mode` | `payment` | Keep `payment` for one-time game/app purchases, or set to `subscription` for recurring billing. |
| `success_url` | `https://goso-softweres-real.github.io/goos-website/?payment=success&session_id={CHECKOUT_SESSION_ID}` | Your real post-payment success page URL. Keep the `{CHECKOUT_SESSION_ID}` template. |
| `cancel_url` | `https://goso-softweres-real.github.io/goos-website/?payment=cancel` | Your real cancel/return page URL. |
| `line_items` | Dynamic `price_data` from GoOS app request (`name`, `amountCents`, `currency`, `quantity`) | For production, prefer real Stripe Price IDs from Dashboard/API (`price_...`) and validate amounts server-side. |

## Configured Parameters

These parameters were set to the Checkout Studio / integration field-intent values.

| Parameter | Value |
|-----------|-------|
| `ui_mode` | `hosted` (use `hosted_page` for Stripe SDK >= 21.0.0; this Worker uses direct REST API) |
| `billing_address_collection` | `auto` |
| `phone_number_collection[enabled]` | `false` |
| `automatic_tax[enabled]` | `false` |
| `allow_promotion_codes` | `false` |
| `submit_type` | `auto` |
| `metadata[integration_identifier]` | `hosted_mobile_app_0001` |
| `metadata[origin_context]` | `mobile_app` |
| `payment_method_collection` | **Not included** because mode is `payment` (rule: include only for `subscription`). If you switch to subscription mode, set `payment_method_collection=always`. |

## Setup and next steps

1. **Rotate the exposed secret key** (it was shared in chat). Create a new Stripe secret key in Dashboard.
2. Set Worker secret (never commit):
   - `cd cloudflare/payments-worker`
   - `wrangler secret put STRIPE_SECRET_KEY`
3. Deploy worker:
   - `wrangler deploy`
4. Put the deployed Worker URL in GoOS > GoSo Pay > Stripe Checkout settings.
5. **Webhook/fulfillment (required for real ownership):** add a Stripe webhook for `checkout.session.completed`, verify signature (`STRIPE_WEBHOOK_SECRET`), and fulfill purchase server-side (mark item owned / issue license). Current GoOS flow opens Checkout and records "started".
6. Use Stripe test mode first, then live keys.
7. Do not store card data. Do not put `sk_...` in app/repo.

## Test
- Stripe test card: `4242 4242 4242 4242`, any future expiry, any CVC.
- Verify session: `GET /session?id=cs_...` on the Worker.

## Resources
- https://support.stripe.com
- https://docs.stripe.com/mcp
- https://docs.stripe.com/checkout

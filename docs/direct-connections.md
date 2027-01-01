# Direct health and financial connections

Reviewed December 31, 2026. LifeHub's current integrations remain Apple Health via iPhone Shortcuts and the budget Google Sheet. This change does not link bank accounts or send health information to a new provider. ChatGPT's connections do not automatically become credentials or integrations that a self-hosted app can use.

## Apple Health

HealthKit access requires a native Apple app, the HealthKit entitlement and permission for each reading type. The current Blazor web app cannot read the on-device HealthKit store. Keep the existing Shortcut for daily sleep, exercise minutes, resting heart rate and HRV; setup is in [apple-health.md](apple-health.md). The Health trends page uses these existing readings without a new database or a second source of truth.

For a later native iPhone companion, use HealthKit's observer/anchored queries to send changed daily totals to the existing authenticated LifeHub endpoint. Add explicit read permissions, device-side sample deduplication, import timestamps, deletion handling and a visible disconnect control. Background delivery is opportunistic; do not promise a fixed delivery time. Add steps and weight only together with their API validation, units, storage, export and deletion coverage. A native app is a separate deliverable and has not been built in this change.

Primary references:
- https://developer.apple.com/documentation/xcode/configuring-healthkit-access
- https://developer.apple.com/documentation/healthkit/authorizing-access-to-health-data

## Banks, credit cards and investments

Plaid is a candidate for read-only bank balances and transaction sync; investments use a separate product. Production access and institution support need checking before choosing it. Plaid documents a free Trial plan for eligible new US/Canada teams with a cap of 10 Production Items; availability and products depend on approval. Paid plans can incur recurring fees. LifeHub must never silently enable a paid integration.

Institution coverage for the owner's accounts is **not verified**. Check each institution and account type with the provider; some investment institutions have additional access requirements. Do not show a working Connect button until coverage has been verified and credentials are configured.

A production connector should:

1. Start an owner-authorized Plaid Link session; keep client secrets and access tokens on the server, protected by the existing data-protection key ring. Use sandbox fixtures in tests and never real accounts in the demo.
2. Request only read products. Add a visible disconnect action that removes the provider Item and local token, with a clear policy for already imported rows.
3. Consume `/transactions/sync` using a saved cursor, including modifications, removals and pending-to-posted replacements. Store provider transaction/account IDs; matching descriptions and amounts alone will duplicate transactions.
4. Stage imported rows for review before writing to Sheets. Keep Sheets authoritative until the owner explicitly chooses a different source. Never count balances twice if they already appear in the account table.
5. Verify webhook authenticity with established provider/library mechanisms and make retries idempotent. Refresh balances with their institution timestamp and surface connection errors or stale readings.
6. Reconcile with mail imports so a receipt, pending transaction and posted transaction are one purchase. Investment transfers, credit card repayments and reimbursements must retain their distinct accounting treatments.

Primary references:
- https://plaid.com/docs/transactions/
- https://plaid.com/docs/api/products/transactions/
- https://plaid.com/docs/investments/
- https://support.plaid.com/hc/en-us/articles/16110502116887-What-are-Plaid-s-prices-and-pricing-plans-and-how-do-they-differ
- https://plaid.com/docs/account/billing/

## Implemented now

- `/lifeos/health`: recorded health trends, coverage and daily readings, linked to the existing weekly summary and Shortcut setup.
- `/finance/review`: categorized review actions and contribution-only savings-goal timelines, with explicit Add task actions.
- `/finance/cashflow`: 30/60/90-day horizons, with exclusions and uncertainty visible.

Direct native HealthKit and bank connectivity remain follow-up integrations, not active connections.

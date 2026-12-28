# ADR-0009: Shared platform wiring and dev-only defaults

**Status:** accepted

## Context
The gateway, web app and migrator all need the same data stack: Bedrock (tenant-scoped data), Mesh, Cipher, Passport, Passport.Server, Tally and Marten. Kiln pulls in Silo for templates.

## Decision
- `AddTollgatePlatform` registers that stack once; billing (Kiln, Settle) and key management are opt-in extras used only by the web app, so the gateway stays small.
- The migrator creates the database roles, applies each package's schema script once (tracked in `tollgate_bootstrap`) and the Marten schema.
- Kiln renders only the built-in invoice, so Silo uses its in-memory blob store.
- Development defaults: Cipher's in-memory key store and fixed role passwords. They are configurable and **must be replaced for any real deployment**.
- Without a Stripe key, an in-memory card provider is used so the demo runs offline.

## Rejected
- **Each host wiring its own subset:** drift and missing-registration bugs; a DI validation test now guards the shared wiring.

## Consequences
- Two data stacks in one Postgres: Bedrock tables with row-level security, and Marten's schema. This is the cost of using these packages together.
- With the in-memory Cipher store, restarting loses keys that encrypted data depended on; fine for a demo, not for production.

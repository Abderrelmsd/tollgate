# Tollgate

An open-source (MIT) template for selling an API: API keys, plans with rate limits and monthly quotas, usage metering, a customer dashboard and a monthly PDF invoice paid in the payment provider's test mode. It is a portfolio template to read, run and edit, not a `dotnet new` template.

## Quick start

Needs the .NET 10 SDK and Docker.

```bash
dotnet run --project src/Tollgate.AppHost
```

This starts Postgres, creates the schema and a demo customer, then the sample API, the gateway and the web app.

- Web app: http://localhost:5100. Sign in with company `demo`, email `demo@tollgate.local`, password `demo-password-1234` (dev only).
- Gateway: http://localhost:5200. The migrator logs one demo API key at startup.

```bash
curl -X POST http://localhost:5200/v2/text/stats \
  -H "X-Api-Key: YOUR_KEY" -H "Content-Type: application/json" \
  -d '{"text":"Hello there. How are you?"}'
```

The demo plan allows 10 included calls and a hard limit of 25, with 30 calls a minute. Call past the limit and you get HTTP 429. Then open **Invoices**, press *Issue now* (demo mode), and use *Explain this invoice* to see it rebuilt from raw usage.

## Architecture

```
 client ──X-Api-Key──▶ Gateway ──YARP──▶ Sample API (v1, v2)
                          │
          auth (Passport) │ limits (Gate + Tally)
                          ▼
              MartenUsageRecorder ──▶ Marten event streams (billing truth)
                          └────────▶ Tally (enforcement counter)

 browser ──▶ Web (Blazor + Canvas) ──▶ keys · usage · plans · invoices (Kiln PDF, Settle payments)
                                          └─ reads Marten; InvoiceRunner issues invoices monthly
```

### Why event sourcing and CQRS

An invoice has to be explainable: "why do I owe 6.25 EUR?" is answered by replaying the calls. Usage is therefore stored as append-only events per tenant and month, and the invoice is a pure function of those events and the plan (`InvoiceCalculator`). Reads (dashboard, invoice list) use inline snapshots; writes only append. Issued invoices are events too and never change.

### Rejected

- **Counters only (Tally alone):** buffered in memory, 40-day event limit, no per-call detail. Used only for enforcement (ADR-0001).
- **Plain tables with `UPDATE ... SET calls = calls + 1`:** cheaper, but you cannot rebuild or audit an invoice.
- **Mid-month plan changes and prepaid credits:** out of scope (ADR-0006).

### Trade-offs

- Limits are approximate across gateway instances (about 5 s); billing is exact.
- Gate fails open by default: if the counter store is down, calls are allowed and still recorded in Marten.
- Two writes per billable call (Marten, then Tally).
- Only calls with status below 400 are billed (ADR-0003).
- Late events are billed on the next invoice, never by editing an issued one (ADR-0004).

Decisions are in [docs/adr](docs/adr).

## Layout

| Path | What |
|---|---|
| `src/Tollgate.Core` | plans, usage store, invoices, keys, platform wiring |
| `src/Tollgate.Gateway` | auth, limits, usage recording, reverse proxy |
| `src/Tollgate.SampleApi` | the product being sold (versioned, documented) |
| `src/Tollgate.Web` | customer dashboard |
| `src/Tollgate.Migrator` | schema and demo data |
| `src/Tollgate.AppHost` | Aspire local orchestration |
| `tests/Tollgate.Tests` | unit, in-process and Testcontainers tests |

## Tests

```bash
dotnet run --project tests/Tollgate.Tests
```

The Postgres integration tests need Docker and are skipped without it.

## Notes

- **Dev-only credentials:** the demo password, database role passwords and the in-memory encryption key store are for local use. Configure real ones before deploying (ADR-0009).
- **Payments:** with no `Stripe:SecretKey` an in-memory test double is used. Set a Stripe **test** key to use hosted checkout; point the provider's webhook at `/webhooks/payments`.
- **PDF licence:** invoices use QuestPDF under its Community licence (`KilnOptions.PdfLicense`). Check that it fits your use.
- **Demo mode** (`Demo__Enabled`) shows buttons to issue an invoice early and mark it paid. Leave it off in production.
- The `NuGet.config` uses nuget.org only.

## Status

Built without Docker or local networking available, so the database-backed paths, the UI and the Aspire run have been compiled but not exercised end to end. Run the integration tests and the quick start above on your machine first.

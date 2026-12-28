# ADR-0006: Plans live in code; changes apply next period

**Status:** accepted

## Context
The brief puts mid-month plan changes and prepaid credits out of scope, and wants plans with rate limits and monthly quotas.

## Decision
Plans (`free`, `pro`, `demo`) are constants in `Plans`, each with fee, requests per minute, burst, included calls, hard cap and overage price. A tenant's plan change is stored as `ScheduledPlanId` with a start date at the first day of next month, and `PlanFor(period)` picks the right plan. The same plans configure the Gate policies at the gateway.

## Rejected
- **Plans in the database with an admin UI:** more surface than a portfolio template needs.
- **Prorated mid-month changes:** the brief excludes them and they complicate rebuilding an invoice.

## Consequences
- Adding a plan is a code change plus a deploy; the code is the single source for limits and prices.
- The gateway caches a tenant's plan for 30 seconds, so a scheduled change takes effect within that time of the new month starting.

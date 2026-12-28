# ADR-0003: Only successful calls are billed

**Status:** accepted

## Context
Gate counts only responses with status below 400 against quotas. Billing needs a rule customers can predict and that matches what they were limited on.

## Decision
A call is billable when the upstream answered with a status below 400. These are **not** billed: 401/403 (no valid key), 429 (rejected by a limit), 4xx caused by the caller's input, and 5xx failures. A retry with the same `Idempotency-Key` is billed once (ADR-0002).

## Rejected
- **Bill every request:** customers would pay for our errors and for being rate limited.
- **Bill 4xx caused by the caller (e.g. validation errors):** arguable, since they cost compute, but it disagrees with quota counting and surprises people.

## Consequences
- Billing and quota agree, which keeps the "explain this invoice" story simple.
- A client hammering the API with invalid requests is not billed for them; abuse of that kind is the rate limit's job, not the invoice's.
- Changing the rule later changes future invoices only; stored events carry their status, so history can be recomputed under a new rule if needed.

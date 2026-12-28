# ADR-0001: Marten is the billing record, Tally is the enforcement counter

**Status:** accepted

## Context
Gate enforces limits using Tally's counters. Tally buffers in memory, rejects events older than 40 days and counts approximately across instances. An invoice must be exact, explainable and rebuildable from raw usage.

## Decision
Every billable call is appended to an event stream in Marten (`usage-{tenant}-{period}`) first: awaited, retried 3 times, critical log on failure. It is then passed to Tally. The same request id is the idempotency key in both. Marten wins for invoices; Tally can be repaired by replaying events.

## Rejected
- **Tally only:** buffer loss on crash, 40-day limit, no per-call detail to explain an invoice.
- **Marten only:** Gate needs Tally for its quota policy.

## Consequences
Two writes per call. A Marten outage fails the write path (visible), while a Tally outage only weakens enforcement.

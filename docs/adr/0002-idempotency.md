# ADR-0002: Idempotency by request id

**Status:** accepted

## Context
Clients retry. Networks duplicate. The gateway may also retry its own write to Marten (ADR-0001). A call counted twice means a customer is overbilled, so recording must be safe to repeat.

## Decision
- Every call has a request id: the client's `Idempotency-Key` header if present, otherwise one the gateway generates.
- Recording inserts a `UsageReceipt` document keyed by that id **in the same transaction** that appends the usage event. A second insert with the same key fails with a duplicate-key error, the whole transaction rolls back, and the store returns `RecordOutcome.Duplicate`.
- The same id is passed to Tally as its idempotency key, so both stores agree.

## Rejected
- **Query-then-insert:** races between two writers; both see "not recorded" and both append.
- **Deduplicating when building the invoice:** the stream would hold duplicates and counters would be wrong until then.
- **A database-wide unique index on events:** Marten events are not designed for custom unique constraints; a receipt document is simple and explicit.

## Consequences
- A client that wants a retry billed once must send a stable `Idempotency-Key`. Without one, each attempt is a separate call.
- Receipts grow with usage and are small; they can be pruned once a period's invoice is issued and the late window has passed.
- The key is client-supplied, so it is scoped by tenant in the stream and the receipt id, to stop one customer's key colliding with another's.

# ADR-0005: Invoices are a pure function of recorded usage

**Status:** accepted

## Context
The brief requires invoices that are explainable and rebuildable from raw usage.

## Decision
`InvoiceCalculator.Build(plan, calls, late)` has no I/O and no clock. `IssueAsync` reads the month's events, counts non-late calls, adds unbilled late adjustments, and stores the result as an `InvoiceIssued` event. `ExplainAsync` repeats the calculation from the raw events and compares totals. Money is whole euro cents; rounding is half away from zero and happens once per line.

## Rejected
- **Storing only a total, or mutable invoice rows:** cannot prove the number.
- **Floating-point money:** rounding drift.

## Consequences
- Pricing rules live in one small tested class.
- The plan used is the one in force for that period (ADR-0006), recorded on the invoice, so later plan edits do not rewrite history. Editing a plan's numbers in code does change how an old period would *rebuild*; if prices change, version the plan id instead.
- Issuing twice returns the existing invoice; two workers racing are resolved by the stream id collision.

# ADR-0011: Answers to the brief's open questions

1. **Exact limits?** Approximate at the gateway (Gate, ~5 s cache across instances); exact accounting in Marten (ADR-0001).
2. **Idempotency?** ADR-0002.
3. **What is billable?** ADR-0003.
4. **Late events?** ADR-0004.
5. **Plan changes?** ADR-0006: next period only.
6. **Template vs library code?** Everything under `src/Tollgate.*` is template code meant to be edited: plans, invoice lines, pages. The packages (Gate, Tally, Settle, Kiln, Passport, Portal, Canvas) are libraries and are not copied in.

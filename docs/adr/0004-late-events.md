# ADR-0004: Late events never change an issued invoice

**Status:** accepted

## Context
A call made on the 31st can reach the store after the month's invoice was issued (outage, retry buffer, replay). An issued invoice is a document the customer may already have paid.

## Decision
- A late event keeps its original period, so usage reports stay truthful about when the call happened.
- When the store sees an event for a period that already has an invoice, it flags the event `Late` and files a `LateAdjustment`.
- The next invoice that is issued includes every unbilled adjustment as its own line(s). Late calls **use the included calls their own period had left first** (free, shown as "Late usage from {period}, within included calls"); only the rest is priced at the overage rate ("Late usage from {period} at ... per 1,000"). Calls left = that period's plan allowance minus the calls on its invoice minus late calls earlier invoices already absorbed. The adjustment is then marked as billed on that invoice.
- Rebuilding the issued invoice ignores `Late` events, so it still matches to the cent.

## Rejected
- **Re-issuing or amending the old invoice:** breaks "issued invoices never change" and any payment already taken.
- **Dropping late events:** under-bills, and loses data.
- **Absorbing them at no charge:** simple, but it makes outages cost the provider money and hides data problems.

## Consequences
- Customers see a clearly labelled line on a later invoice, not a surprise change.
- A late call is free while its own month still had included calls unused, so an outage does not cost customers who were under their allowance.
- The overage rate for the excess is the rate of the plan on the invoice being issued, not the old month's plan.

# ADR-0007: The billing period is the UTC calendar month

**Status:** accepted

## Context
Periods must be unambiguous across servers and time zones, and usable in stream keys.

## Decision
A period runs from the first instant of a month in UTC to the first instant of the next (end exclusive). Its id is `yyyy-MM`; streams are `usage-{tenant}-{yyyy-MM}` and `invoice-{tenant}-{yyyy-MM}`. Events are assigned to a period by their `OccurredAt` time in UTC.

## Rejected
- **Anniversary billing (from sign-up date):** needs per-tenant period maths and proration.
- **Customer-local months:** the same call lands in different periods depending on who asks.

## Consequences
- Everyone is invoiced on the same schedule; the hourly runner invoices the previous month once it has ended.
- A customer in a far-off time zone sees their "month" end at a UTC boundary, which the UI states with UTC dates.

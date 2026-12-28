namespace Tollgate.Core.Billing;

/// <summary>One line on an invoice. <see cref="Quantity"/> is calls; amounts are cents.</summary>
public sealed record InvoiceLine(string Description, decimal Quantity, long AmountCents);

/// <summary>Late usage: calls that arrived after the invoice of the period they happened in was issued.</summary>
/// <param name="Period">The period the calls happened in.</param>
/// <param name="Calls">How many late calls.</param>
/// <param name="IncludedRemaining">Included calls that period's plan still had unused when its invoice was issued
/// (after any earlier late calls). Late calls use these first and are free; only the rest is billed (ADR-0004).</param>
public sealed record LateUsageGroup(string Period, decimal Calls, decimal IncludedRemaining = 0);

/// <summary>The result of pricing a period. <see cref="TotalCents"/> is always the sum of the lines.</summary>
public sealed record InvoiceDraft(IReadOnlyList<InvoiceLine> Lines, long TotalCents, long Calls, long LateCalls);

/// <summary>
/// Prices a month of usage. A pure function of its inputs: the same events always give the same
/// invoice, which is what makes an invoice explainable and rebuildable (ADR-0001, ADR-0004).
/// </summary>
public static class InvoiceCalculator
{
    public const string LatePrefix = "Late usage from ";

    public static InvoiceDraft Build(Plan plan, decimal calls, IReadOnlyCollection<LateUsageGroup> late)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(late);
        if (calls < 0) throw new ArgumentOutOfRangeException(nameof(calls), "Calls cannot be negative.");

        var lines = new List<InvoiceLine>
        {
            new($"{plan.Name} plan, monthly fee", 1, plan.MonthlyFeeCents),
        };

        var included = Math.Min(calls, plan.IncludedCalls);
        lines.Add(new($"Included calls (up to {plan.IncludedCalls:N0})", included, 0));

        var over = Math.Max(0, calls - plan.IncludedCalls);
        if (over > 0)
            lines.Add(new($"Extra calls at {Money(plan.OverageCentsPerThousand)} per 1,000", over, Overage(plan, over)));

        // Late calls use the included calls their own period had left, then are billed at the overage rate (ADR-0004).
        foreach (var group in late.OrderBy(g => g.Period, StringComparer.Ordinal))
        {
            var free = Math.Min(group.Calls, Math.Max(0, group.IncludedRemaining));
            var billable = group.Calls - free;
            if (free > 0)
                lines.Add(new($"{LatePrefix}{group.Period}, within included calls", free, 0));
            if (billable > 0)
                lines.Add(new($"{LatePrefix}{group.Period} at {Money(plan.OverageCentsPerThousand)} per 1,000",
                    billable, Overage(plan, billable)));
        }

        var total = lines.Sum(l => l.AmountCents);
        return new(lines, total, (long)calls, (long)late.Sum(g => g.Calls));
    }

    /// <summary>Cents for <paramref name="calls"/> extra calls, rounded half away from zero.</summary>
    public static long Overage(Plan plan, decimal calls) =>
        (long)Math.Round(calls * plan.OverageCentsPerThousand / 1000m, MidpointRounding.AwayFromZero);

    private static string Money(decimal centsPerThousand) =>
        (centsPerThousand / 100m).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " EUR";
}

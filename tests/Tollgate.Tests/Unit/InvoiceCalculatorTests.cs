using Tollgate.Core;
using Tollgate.Core.Billing;

namespace Tollgate.Tests.Unit;

public class InvoiceCalculatorTests
{
    private static readonly IReadOnlyCollection<LateUsageGroup> NoLate = [];

    [Fact]
    public void Free_plan_with_usage_costs_nothing()
    {
        var draft = InvoiceCalculator.Build(Plans.Free, 800, NoLate);
        Assert.Equal(0, draft.TotalCents);
        Assert.Equal(800, draft.Calls);
    }

    [Fact]
    public void Calls_within_the_allowance_cost_only_the_monthly_fee()
    {
        var draft = InvoiceCalculator.Build(Plans.Pro, 100_000, NoLate);
        Assert.Equal(2_900, draft.TotalCents);
        Assert.DoesNotContain(draft.Lines, l => l.Description.StartsWith("Extra calls"));
    }

    [Fact]
    public void Calls_beyond_the_allowance_are_charged_at_the_overage_rate()
    {
        // 25 calls on Demo: 10 included, 15 extra at 25 cents each, plus the 500 cent fee.
        var draft = InvoiceCalculator.Build(Plans.Demo, 25, NoLate);
        Assert.Equal(500 + 15 * 25, draft.TotalCents);
        var extra = Assert.Single(draft.Lines, l => l.Description.StartsWith("Extra calls"));
        Assert.Equal(15, extra.Quantity);
        Assert.Equal(375, extra.AmountCents);
    }

    [Theory]
    [InlineData(100_001, 2_900)]   // 0.04 cents rounds down to nothing
    [InlineData(100_012, 2_900)]   // 0.48 cents rounds down
    [InlineData(100_013, 2_901)]   // 0.52 cents rounds up
    [InlineData(1_100_000, 2_900 + 40_000)] // 1,000,000 extra calls at 40 cents per 1,000
    public void Overage_is_rounded_to_whole_cents(long calls, long expectedTotal) =>
        Assert.Equal(expectedTotal, InvoiceCalculator.Build(Plans.Pro, calls, NoLate).TotalCents);

    [Fact]
    public void Late_usage_is_billed_at_the_overage_rate_with_its_own_line()
    {
        var late = new[] { new LateUsageGroup("2026-11", 4) };
        var draft = InvoiceCalculator.Build(Plans.Demo, 10, late);

        var line = Assert.Single(draft.Lines, l => l.Description.StartsWith("Late usage from 2026-11"));
        Assert.Equal(4, line.Quantity);
        Assert.Equal(100, line.AmountCents);
        Assert.Equal(500 + 100, draft.TotalCents);
        Assert.Equal(4, draft.LateCalls);
    }

    [Fact]
    public void Late_calls_use_the_included_calls_their_period_had_left_before_being_billed()
    {
        // 4 late calls, 3 included calls were left: 3 are free, 1 is billed at 0.25 EUR.
        var draft = InvoiceCalculator.Build(Plans.Demo, 0, [new LateUsageGroup("2026-11", 4, IncludedRemaining: 3)]);

        var free = Assert.Single(draft.Lines, l => l.Description == "Late usage from 2026-11, within included calls");
        Assert.Equal((3m, 0L), (free.Quantity, free.AmountCents));
        var paid = Assert.Single(draft.Lines, l => l.Description.StartsWith("Late usage from 2026-11 at"));
        Assert.Equal((1m, 25L), (paid.Quantity, paid.AmountCents));
        Assert.Equal(500 + 25, draft.TotalCents);
        Assert.Equal(4, draft.LateCalls);
    }

    [Fact]
    public void Late_calls_that_fit_in_the_remaining_included_calls_cost_nothing_and_have_no_billed_line()
    {
        var draft = InvoiceCalculator.Build(Plans.Demo, 0, [new LateUsageGroup("2026-11", 2, IncludedRemaining: 10)]);
        Assert.Equal(500, draft.TotalCents);
        Assert.DoesNotContain(draft.Lines, l => l.Description.Contains(" at "));
    }

    [Fact]
    public void Late_usage_on_the_free_plan_is_free_because_the_overage_rate_is_zero()
    {
        var draft = InvoiceCalculator.Build(Plans.Free, 0, [new LateUsageGroup("2026-11", 50)]);
        Assert.Equal(0, draft.TotalCents);
    }

    [Fact]
    public void Late_groups_are_listed_oldest_first_whatever_order_they_arrive_in()
    {
        var draft = InvoiceCalculator.Build(Plans.Demo, 0,
            [new LateUsageGroup("2026-10", 1), new LateUsageGroup("2026-08", 1), new LateUsageGroup("2026-09", 1)]);
        var order = draft.Lines.Where(l => l.Description.StartsWith("Late")).Select(l => l.Description[16..23]);
        Assert.Equal(["2026-08", "2026-09", "2026-10"], order);
    }

    [Fact]
    public void The_total_is_always_the_sum_of_its_lines()
    {
        foreach (var plan in Plans.All)
        foreach (var calls in new decimal[] { 0, 1, 9, 10, 11, 25, 999, 1_000, 1_001, 100_000, 100_013, 999_999 })
        {
            var draft = InvoiceCalculator.Build(plan, calls, [new LateUsageGroup("2026-01", 7), new LateUsageGroup("2026-02", 13)]);
            Assert.Equal(draft.Lines.Sum(l => l.AmountCents), draft.TotalCents);
        }
    }

    [Fact]
    public void The_same_inputs_always_give_the_same_invoice()
    {
        var a = InvoiceCalculator.Build(Plans.Pro, 123_456, [new LateUsageGroup("2026-01", 3)]);
        var b = InvoiceCalculator.Build(Plans.Pro, 123_456, [new LateUsageGroup("2026-01", 3)]);
        Assert.Equal(a.TotalCents, b.TotalCents);
        Assert.Equal(a.Lines, b.Lines);
    }

    [Fact]
    public void Negative_calls_are_rejected() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => InvoiceCalculator.Build(Plans.Pro, -1, NoLate));
}

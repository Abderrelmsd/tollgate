using Tollgate.Core;

namespace Tollgate.Tests.Unit;

public class BillingPeriodTests
{
    [Fact]
    public void Id_is_zero_padded()
    {
        Assert.Equal("2026-03", new BillingPeriod(2026, 3).Id);
        Assert.Equal("2026-12", new BillingPeriod(2026, 12).Id);
    }

    [Fact]
    public void Containing_uses_utc_not_the_callers_offset()
    {
        // 00:30 on 1 Jan in UTC+2 is still 31 Dec in UTC.
        var instant = new DateTimeOffset(2027, 1, 1, 0, 30, 0, TimeSpan.FromHours(2));
        Assert.Equal(new BillingPeriod(2026, 12), BillingPeriod.Containing(instant));
    }

    [Fact]
    public void Start_is_inclusive_and_end_is_exclusive()
    {
        var p = new BillingPeriod(2026, 2);
        Assert.Equal(new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero), p.Start);
        Assert.Equal(new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero), p.End);
        Assert.Equal(p, BillingPeriod.Containing(p.Start));
        Assert.Equal(p.Next, BillingPeriod.Containing(p.End));
    }

    [Theory]
    [InlineData(2026, 1, 2025, 12)]
    [InlineData(2026, 7, 2026, 6)]
    public void Previous_rolls_over_the_year(int y, int m, int py, int pm) =>
        Assert.Equal(new BillingPeriod(py, pm), new BillingPeriod(y, m).Previous);

    [Fact]
    public void Next_rolls_over_the_year() =>
        Assert.Equal(new BillingPeriod(2027, 1), new BillingPeriod(2026, 12).Next);

    [Theory]
    [InlineData("2026-12", true)]
    [InlineData("2026-1", false)]
    [InlineData("2026-13", false)]
    [InlineData("2026-00", false)]
    [InlineData("26-12-1", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void TryParse_accepts_only_yyyy_MM(string? text, bool ok)
    {
        Assert.Equal(ok, BillingPeriod.TryParse(text, out var p));
        if (ok) Assert.Equal(text, p.Id);
    }

    [Fact]
    public void Periods_sort_chronologically()
    {
        var list = new[] { new BillingPeriod(2026, 12), new BillingPeriod(2026, 2), new BillingPeriod(2025, 12) };
        Assert.Equal(["2025-12", "2026-02", "2026-12"], list.Order().Select(p => p.Id));
    }
}

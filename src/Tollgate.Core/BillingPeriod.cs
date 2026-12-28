using System.Globalization;

namespace Tollgate.Core;

/// <summary>A calendar month in UTC. Every billing period in Tollgate is one of these (ADR-0007).</summary>
public readonly record struct BillingPeriod(int Year, int Month) : IComparable<BillingPeriod>
{
    /// <summary>Stable text form, for example <c>2026-12</c>. Used in stream keys and invoice numbers.</summary>
    public string Id => string.Create(CultureInfo.InvariantCulture, $"{Year:0000}-{Month:00}");

    public DateTimeOffset Start => new(Year, Month, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Exclusive end: the first instant of the next month.</summary>
    public DateTimeOffset End => Start.AddMonths(1);

    public BillingPeriod Previous => Month == 1 ? new(Year - 1, 12) : new(Year, Month - 1);

    public BillingPeriod Next => Month == 12 ? new(Year + 1, 1) : new(Year, Month + 1);

    public static BillingPeriod Containing(DateTimeOffset instant)
    {
        var utc = instant.ToUniversalTime();
        return new(utc.Year, utc.Month);
    }

    public static BillingPeriod Parse(string id)
    {
        if (!TryParse(id, out var period))
            throw new FormatException($"'{id}' is not a billing period; expected yyyy-MM.");
        return period;
    }

    public static bool TryParse(string? id, out BillingPeriod period)
    {
        period = default;
        if (id is not { Length: 7 } || id[4] != '-') return false;
        if (!int.TryParse(id.AsSpan(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out var y)) return false;
        if (!int.TryParse(id.AsSpan(5, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var m)) return false;
        if (m is < 1 or > 12 || y < 2000) return false;
        period = new(y, m);
        return true;
    }

    public int CompareTo(BillingPeriod other) => (Year * 12 + Month).CompareTo(other.Year * 12 + other.Month);

    public override string ToString() => Id;
}

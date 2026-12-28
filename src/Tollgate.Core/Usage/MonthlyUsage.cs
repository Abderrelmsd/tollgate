namespace Tollgate.Core.Usage;

/// <summary>
/// Dashboard projection: one document per tenant and month, folded inline from the usage stream.
/// It can be dropped and rebuilt from events at any time (ADR-0001).
/// </summary>
public sealed class MonthlyUsage
{
    /// <summary>The stream key, <c>usage-{tenant}-{yyyy-MM}</c>.</summary>
    public string Id { get; set; } = "";

    public string TenantId { get; set; } = "";

    public string Period { get; set; } = "";

    public decimal Calls { get; set; }

    public decimal LateCalls { get; set; }

    /// <summary>Calls per UTC day, keyed <c>yyyy-MM-dd</c>.</summary>
    public Dictionary<string, decimal> ByDay { get; set; } = [];

    /// <summary>Calls per API key id.</summary>
    public Dictionary<string, decimal> ByKey { get; set; } = [];

    /// <summary>Calls per route template.</summary>
    public Dictionary<string, decimal> ByRoute { get; set; } = [];

    public static MonthlyUsage Create(UsageRecorded e)
    {
        var usage = new MonthlyUsage
        {
            Id = StreamKeys.Usage(e.TenantId, BillingPeriod.Containing(e.OccurredAt)),
            TenantId = e.TenantId,
            Period = BillingPeriod.Containing(e.OccurredAt).Id,
        };
        usage.Apply(e);
        return usage;
    }

    public void Apply(UsageRecorded e)
    {
        if (e.Metric != Plan.CallsMetric) return;
        Calls += e.Quantity;
        if (e.Late) LateCalls += e.Quantity;
        Add(ByDay, e.OccurredAt.ToUniversalTime().ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), e.Quantity);
        Add(ByKey, e.KeyId, e.Quantity);
        Add(ByRoute, e.Route, e.Quantity);
    }

    private static void Add(Dictionary<string, decimal> map, string key, decimal quantity) =>
        map[key] = map.GetValueOrDefault(key) + quantity;
}

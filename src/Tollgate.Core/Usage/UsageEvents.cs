namespace Tollgate.Core.Usage;

/// <summary>
/// One billable call. Appended to the stream of the period the call happened in (not the period it
/// was recorded in), so a late event lands where it belongs.
/// </summary>
/// <param name="RequestId">Idempotency key: the client's Idempotency-Key, else one the gateway generated.</param>
/// <param name="Late">True when the invoice of this event's period was already issued at record time.</param>
public sealed record UsageRecorded(
    string RequestId,
    string TenantId,
    string KeyId,
    string Metric,
    decimal Quantity,
    DateTimeOffset OccurredAt,
    string Method,
    string Route,
    int Status,
    string PlanId,
    bool Late = false);

/// <summary>Stream keys, in one place so writers and readers cannot disagree.</summary>
public static class StreamKeys
{
    public static string Usage(string tenantId, BillingPeriod period) => $"usage-{tenantId}-{period.Id}";

    public static string Invoice(string tenantId, BillingPeriod period) => $"invoice-{tenantId}-{period.Id}";
}

/// <summary>
/// Written in the same transaction as the event it guards. The primary key is the dedupe: a second
/// insert for the same call fails, so a retry or a replay can never count a call twice (ADR-0002).
/// </summary>
public sealed class UsageReceipt
{
    public string Id { get; set; } = "";

    public DateTimeOffset RecordedAt { get; set; }

    public static string IdFor(string tenantId, string requestId, string metric) => $"{tenantId}:{requestId}:{metric}";
}

/// <summary>
/// A late call waiting to be billed on the next invoice. Derived from <see cref="UsageRecorded"/> events
/// flagged late; kept as a document so issuing an invoice does not scan history.
/// </summary>
public sealed class LateAdjustment
{
    public string Id { get; set; } = "";

    public string TenantId { get; set; } = "";

    public string Period { get; set; } = "";

    public string Metric { get; set; } = "";

    public decimal Quantity { get; set; }

    public DateTimeOffset RecordedAt { get; set; }

    /// <summary>Set, with <see cref="BilledOn"/>, when an invoice absorbs this adjustment.</summary>
    public string? BilledOn { get; set; }
}

public enum RecordOutcome
{
    Recorded,
    RecordedLate,
    Duplicate,
}

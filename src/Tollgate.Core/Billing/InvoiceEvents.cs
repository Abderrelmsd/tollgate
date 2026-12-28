namespace Tollgate.Core.Billing;

/// <summary>
/// The invoice is issued once and never edited (ADR-0004). Everything needed to explain it is
/// recorded here: the plan as it was, the calls counted, and the late usage absorbed.
/// </summary>
public sealed record InvoiceIssued(
    string InvoiceId,
    string TenantId,
    string Period,
    string PlanId,
    string Currency,
    DateTimeOffset IssuedAt,
    IReadOnlyList<InvoiceLine> Lines,
    long TotalCents,
    long Calls,
    long LateCalls);

public sealed record InvoicePaymentRequested(string InvoiceId, string CheckoutRef, string Url, DateTimeOffset At);

public sealed record InvoicePaid(string InvoiceId, string PaymentRef, DateTimeOffset At);

public enum InvoiceStatus
{
    Issued,
    PaymentRequested,
    Paid,
}

/// <summary>The invoice as the dashboard shows it. Folded inline from the invoice stream.</summary>
public sealed class InvoiceView
{
    /// <summary>The stream key, <c>invoice-{tenant}-{yyyy-MM}</c>.</summary>
    public string Id { get; set; } = "";

    public string InvoiceId { get; set; } = "";

    public string TenantId { get; set; } = "";

    public string Period { get; set; } = "";

    public string PlanId { get; set; } = "";

    public string Currency { get; set; } = Plan.Currency;

    public DateTimeOffset IssuedAt { get; set; }

    public List<InvoiceLine> Lines { get; set; } = [];

    public long TotalCents { get; set; }

    public long Calls { get; set; }

    public long LateCalls { get; set; }

    public InvoiceStatus Status { get; set; }

    public string? CheckoutRef { get; set; }

    public string? CheckoutUrl { get; set; }

    public string? PaymentRef { get; set; }

    public DateTimeOffset? PaidAt { get; set; }

    public static InvoiceView Create(InvoiceIssued e) => new()
    {
        Id = Usage.StreamKeys.Invoice(e.TenantId, BillingPeriod.Parse(e.Period)),
        InvoiceId = e.InvoiceId,
        TenantId = e.TenantId,
        Period = e.Period,
        PlanId = e.PlanId,
        Currency = e.Currency,
        IssuedAt = e.IssuedAt,
        Lines = [.. e.Lines],
        TotalCents = e.TotalCents,
        Calls = e.Calls,
        LateCalls = e.LateCalls,
        // Nothing to collect on a zero invoice, so it is born settled.
        Status = e.TotalCents == 0 ? InvoiceStatus.Paid : InvoiceStatus.Issued,
        PaidAt = e.TotalCents == 0 ? e.IssuedAt : null,
    };

    public void Apply(InvoicePaymentRequested e)
    {
        if (Status == InvoiceStatus.Paid) return;
        Status = InvoiceStatus.PaymentRequested;
        CheckoutRef = e.CheckoutRef;
        CheckoutUrl = e.Url;
    }

    public void Apply(InvoicePaid e)
    {
        Status = InvoiceStatus.Paid;
        PaymentRef = e.PaymentRef;
        PaidAt = e.At;
    }
}

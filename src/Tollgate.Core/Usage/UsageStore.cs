using Marten;
using JasperFx;

namespace Tollgate.Core.Usage;

public interface IUsageStore
{
    /// <summary>Appends one billable call. Safe to call again with the same request id: it returns <see cref="RecordOutcome.Duplicate"/>.</summary>
    Task<RecordOutcome> RecordAsync(UsageRecorded usage, CancellationToken ct = default);

    Task<MonthlyUsage?> GetMonthAsync(string tenantId, BillingPeriod period, CancellationToken ct = default);

    /// <summary>Raw events of a month, oldest first. The source of truth an invoice is explained from.</summary>
    Task<IReadOnlyList<UsageRecorded>> GetEventsAsync(string tenantId, BillingPeriod period, CancellationToken ct = default);
}

/// <summary>
/// The Marten side of the usage record (ADR-0001). One transaction does three things: it claims the
/// receipt (dedupe), appends the event, and, when the period was already invoiced, files a late adjustment.
/// </summary>
public sealed class UsageStore(IDocumentStore store, TimeProvider clock) : IUsageStore
{
    public async Task<RecordOutcome> RecordAsync(UsageRecorded usage, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(usage);
        if (string.IsNullOrWhiteSpace(usage.RequestId)) throw new ArgumentException("A request id is required.", nameof(usage));
        if (string.IsNullOrWhiteSpace(usage.TenantId)) throw new ArgumentException("A tenant id is required.", nameof(usage));

        var period = BillingPeriod.Containing(usage.OccurredAt);
        await using var session = store.LightweightSession();

        var invoiced = await session.Events.FetchStreamStateAsync(StreamKeys.Invoice(usage.TenantId, period), ct) is not null;
        var evt = usage with { Late = invoiced };
        var now = clock.GetUtcNow();

        session.Insert(new UsageReceipt { Id = UsageReceipt.IdFor(usage.TenantId, usage.RequestId, usage.Metric), RecordedAt = now });
        session.Events.Append(StreamKeys.Usage(usage.TenantId, period), evt);
        if (invoiced)
        {
            session.Insert(new LateAdjustment
            {
                Id = UsageReceipt.IdFor(usage.TenantId, usage.RequestId, usage.Metric),
                TenantId = usage.TenantId,
                Period = period.Id,
                Metric = usage.Metric,
                Quantity = usage.Quantity,
                RecordedAt = now,
            });
        }

        try
        {
            await session.SaveChangesAsync(ct);
        }
        catch (DocumentAlreadyExistsException)
        {
            return RecordOutcome.Duplicate;
        }

        return invoiced ? RecordOutcome.RecordedLate : RecordOutcome.Recorded;
    }

    public async Task<MonthlyUsage?> GetMonthAsync(string tenantId, BillingPeriod period, CancellationToken ct = default)
    {
        await using var session = store.QuerySession();
        return await session.LoadAsync<MonthlyUsage>(StreamKeys.Usage(tenantId, period), ct);
    }

    public async Task<IReadOnlyList<UsageRecorded>> GetEventsAsync(string tenantId, BillingPeriod period, CancellationToken ct = default)
    {
        await using var session = store.QuerySession();
        var events = await session.Events.FetchStreamAsync(StreamKeys.Usage(tenantId, period), token: ct);
        return events.Select(e => e.Data).OfType<UsageRecorded>().ToList();
    }
}

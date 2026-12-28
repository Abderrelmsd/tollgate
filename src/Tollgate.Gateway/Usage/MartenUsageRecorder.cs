using System.Diagnostics.Metrics;
using Tally;
using Tollgate.Core.Usage;
using Tollgate.Gateway.Auth;

namespace Tollgate.Gateway.Usage;

/// <summary>
/// Wraps Tally's recorder, which Gate calls after every admitted call. It writes the billing record first, to
/// Marten, then passes the call on to Tally for enforcement. Both writes carry the same request id, so replaying
/// either one cannot count a call twice (ADR-0001, ADR-0002).
/// </summary>
public sealed class MartenUsageRecorder(
    IUsageRecorder inner,
    IUsageStore store,
    IHttpContextAccessor accessor,
    Gate.IGatePlanResolver plans,
    TimeProvider clock,
    ILogger<MartenUsageRecorder> log) : IUsageRecorder
{
    private static readonly Meter Meter = new("Tollgate.Gateway");
    private static readonly Counter<long> Recorded = Meter.CreateCounter<long>("tollgate.usage.recorded");
    private static readonly Counter<long> Duplicates = Meter.CreateCounter<long>("tollgate.usage.duplicates");
    private static readonly Counter<long> Failures = Meter.CreateCounter<long>("tollgate.usage.record_failures");

    private const int Attempts = 3;

    public async ValueTask RecordUsageAsync(string tenantId, string metric, decimal quantity,
        DateTimeOffset? timestamp = null, string? idempotencyKey = null, CancellationToken cancellationToken = default)
    {
        var http = accessor.HttpContext;
        var caller = http is null ? null : CallerContext.From(http);
        var requestId = caller?.RequestId ?? idempotencyKey ?? Guid.CreateVersion7().ToString("N");
        var planId = await plans.GetPlanAsync(tenantId, cancellationToken);

        var evt = new UsageRecorded(
            RequestId: requestId,
            TenantId: tenantId,
            KeyId: caller?.KeyId ?? "unknown",
            Metric: metric,
            Quantity: quantity,
            OccurredAt: timestamp ?? clock.GetUtcNow(),
            Method: http?.Request.Method ?? "",
            Route: RouteKey(http?.Request.Path.Value),
            Status: http?.Response.StatusCode ?? 0,
            PlanId: planId);

        await AppendWithRetry(evt, cancellationToken);

        // Tally is the enforcement counter. It is fed even if Marten failed, so limits stay right; the
        // reconciliation check then shows Tally ahead of the billing record (ADR-0001).
        await inner.RecordUsageAsync(tenantId, metric, quantity, timestamp, requestId, cancellationToken);
    }

    public Task FlushAsync(CancellationToken cancellationToken = default) => inner.FlushAsync(cancellationToken);

    private async Task AppendWithRetry(UsageRecorded evt, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                var outcome = await store.RecordAsync(evt, ct);
                if (outcome == RecordOutcome.Duplicate) Duplicates.Add(1);
                else Recorded.Add(1);
                return;
            }
            catch (Exception ex) when (ex is not OperationCanceledException && attempt < Attempts)
            {
                log.LogWarning(ex, "Recording usage {RequestId} failed (attempt {Attempt}); retrying", evt.RequestId, attempt);
                await Task.Delay(TimeSpan.FromMilliseconds(50 * attempt), ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Never fail the caller's request over bookkeeping, and never lose the fact silently: the whole
                // event is in the log so it can be replayed into the store by request id.
                Failures.Add(1);
                log.LogCritical(ex, "BILLING RECORD NOT WRITTEN. Replay this event: {@Event}", evt);
                return;
            }
        }
    }

    /// <summary>Groups calls for the dashboard: version plus first segment, so ids in the path do not explode the cardinality.</summary>
    public static string RouteKey(string? path)
    {
        if (string.IsNullOrEmpty(path)) return "/";
        var parts = path.Split('/', 4, StringSplitOptions.RemoveEmptyEntries);
        return parts.Length switch
        {
            0 => "/",
            1 => "/" + parts[0],
            _ => $"/{parts[0]}/{parts[1]}",
        };
    }
}

public static class UsageRecorderDecoration
{
    /// <summary>Puts <see cref="MartenUsageRecorder"/> in front of whatever Tally registered as <see cref="IUsageRecorder"/>.</summary>
    public static IServiceCollection DecorateUsageRecorder(this IServiceCollection services)
    {
        var original = services.LastOrDefault(d => d.ServiceType == typeof(IUsageRecorder))
            ?? throw new InvalidOperationException("Call AddTally() before DecorateUsageRecorder().");
        services.Remove(original);

        services.Add(new ServiceDescriptor(typeof(IUsageRecorder), sp =>
        {
            IUsageRecorder inner = original switch
            {
                { ImplementationInstance: IUsageRecorder instance } => instance,
                { ImplementationFactory: { } factory } => (IUsageRecorder)factory(sp),
                { ImplementationType: { } type } => (IUsageRecorder)ActivatorUtilities.CreateInstance(sp, type),
                _ => throw new InvalidOperationException("Unsupported IUsageRecorder registration."),
            };
            return ActivatorUtilities.CreateInstance<MartenUsageRecorder>(sp, inner);
        }, original.Lifetime));
        return services;
    }
}

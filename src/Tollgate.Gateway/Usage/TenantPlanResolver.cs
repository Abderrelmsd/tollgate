using Gate;
using Marten;
using Microsoft.Extensions.Caching.Memory;
using Tollgate.Core;
using Tollgate.Core.Accounts;

namespace Tollgate.Gateway.Usage;

/// <summary>
/// Which plan is this tenant on? Read from the account document, cached for half a minute. Gate caches the
/// policy again on top, so a plan change takes effect within about a minute (ADR-0006).
/// </summary>
public sealed class TenantPlanResolver(IDocumentStore store, IMemoryCache cache, TimeProvider clock) : IGatePlanResolver
{
    private static readonly TimeSpan Ttl = TimeSpan.FromSeconds(30);

    public async Task<string> GetPlanAsync(string tenantId, CancellationToken cancellationToken = default)
    {
        var plan = await cache.GetOrCreateAsync($"plan:{tenantId}", async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = Ttl;
            await using var session = store.QuerySession();
            var account = await session.LoadAsync<TenantAccount>(tenantId, cancellationToken);
            return account?.PlanFor(BillingPeriod.Containing(clock.GetUtcNow())).Id ?? Plans.Free.Id;
        });
        return plan ?? Plans.Free.Id;
    }
}

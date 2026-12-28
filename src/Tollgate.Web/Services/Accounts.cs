using Marten;
using Tollgate.Core;
using Tollgate.Core.Accounts;

namespace Tollgate.Web.Services;

/// <summary>Reads and changes the signed-in customer's account document.</summary>
public sealed class Accounts(IDocumentStore store, TimeProvider clock)
{
    public async Task<TenantAccount> GetAsync(string tenantId, CancellationToken ct = default)
    {
        await using var session = store.QuerySession();
        return await session.LoadAsync<TenantAccount>(tenantId, ct)
            ?? throw new InvalidOperationException($"No account for tenant '{tenantId}'.");
    }

    /// <summary>Schedules a plan for the first day of next month. Mid-month changes are out of scope (ADR-0006).</summary>
    public async Task<TenantAccount> ChangePlanAsync(string tenantId, string planId, CancellationToken ct = default)
    {
        await using var session = store.LightweightSession();
        var account = await session.LoadAsync<TenantAccount>(tenantId, ct)
            ?? throw new InvalidOperationException($"No account for tenant '{tenantId}'.");
        account.ScheduleChange(planId, clock.GetUtcNow());
        session.Store(account);
        await session.SaveChangesAsync(ct);
        return account;
    }

    public BillingPeriod CurrentPeriod => BillingPeriod.Containing(clock.GetUtcNow());
}

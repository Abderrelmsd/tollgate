using Marten;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Tollgate.Core.Accounts;
using Tollgate.Core.Usage;

namespace Tollgate.Core.Billing;

/// <summary>
/// Issues last month's invoice for every account that owes one: it has a monthly fee, or it used the API.
/// Runs hourly and is safe to repeat, because issuing is idempotent (ADR-0004).
/// </summary>
public sealed class InvoiceRunner(
    IDocumentStore store,
    IInvoiceService invoices,
    TimeProvider clock,
    ILogger<InvoiceRunner> log) : BackgroundService
{
    public async Task<int> RunOnceAsync(CancellationToken ct = default)
    {
        var period = BillingPeriod.Containing(clock.GetUtcNow()).Previous;
        await using var session = store.QuerySession();
        var accounts = await session.Query<TenantAccount>().ToListAsync(ct);

        var issued = 0;
        foreach (var account in accounts)
        {
            if (await invoices.GetAsync(account.Id, period, ct) is not null) continue;

            var hasFee = account.PlanFor(period).MonthlyFeeCents > 0;
            var hasUsage = await session.Events.FetchStreamStateAsync(StreamKeys.Usage(account.Id, period), ct) is not null;
            if (!hasFee && !hasUsage) continue;

            await invoices.IssueAsync(account.Id, period, ct);
            issued++;
            log.LogInformation("Issued invoice for {Tenant} {Period}", account.Id, period);
        }
        return issued;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        do
        {
            try { await RunOnceAsync(stoppingToken); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogError(ex, "Invoice run failed; it will retry next hour");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}

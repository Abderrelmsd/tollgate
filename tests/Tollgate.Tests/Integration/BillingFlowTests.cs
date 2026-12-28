using Marten;
using Microsoft.Extensions.DependencyInjection;
using Tollgate.Core;
using Tollgate.Core.Accounts;
using Tollgate.Core.Billing;
using Tollgate.Core.Usage;

namespace Tollgate.Tests.Integration;

/// <summary>
/// The promise of the project: usage recorded at the gateway becomes an invoice that can be explained and rebuilt.
/// These run against a real Postgres, so they need Docker.
/// </summary>
[Collection(PostgresCollection.Name)]
public class BillingFlowTests(PostgresFixture pg)
{
    private static readonly BillingPeriod March = new(2027, 3);
    private IUsageStore Usage => pg.Services.GetRequiredService<IUsageStore>();
    private IDocumentStore Store => pg.Services.GetRequiredService<IDocumentStore>();

    private InvoiceService Invoices() =>
        // Kiln (PDF) and card payments are not used by issuing or explaining, so they are left out here.
        new(Store, Usage, kiln: null!, cards: null!, pg.Clock);

    private async Task<string> NewTenantAsync(Plan plan)
    {
        var id = "t" + Guid.NewGuid().ToString("N")[..10];
        await using var s = Store.LightweightSession();
        s.Store(new TenantAccount { Id = id, Name = id, Email = $"{id}@example.test", PlanId = plan.Id, CreatedAt = pg.Clock.GetUtcNow() });
        await s.SaveChangesAsync();
        return id;
    }

    private static UsageRecorded Call(string tenant, string request, DateTimeOffset at, int status = 200) =>
        new(request, tenant, "key-1", Plan.CallsMetric, 1, at, "POST", "/v2/text/stats", status, Plans.Demo.Id);

    [Fact]
    public async Task The_same_request_id_is_recorded_once()
    {
        pg.Require();
        var t = await NewTenantAsync(Plans.Demo);
        var call = Call(t, "req-1", new(2027, 3, 15, 10, 0, 0, TimeSpan.Zero));

        Assert.Equal(RecordOutcome.Recorded, await Usage.RecordAsync(call));
        Assert.Equal(RecordOutcome.Duplicate, await Usage.RecordAsync(call));

        Assert.Equal(1, (await Usage.GetMonthAsync(t, March))!.Calls);
    }

    [Fact]
    public async Task A_demo_customer_over_the_included_calls_gets_the_exact_invoice()
    {
        pg.Require();
        var t = await NewTenantAsync(Plans.Demo);
        for (var i = 0; i < 15; i++) await Usage.RecordAsync(Call(t, $"r{i}", new(2027, 3, 10, 9, i, 0, TimeSpan.Zero)));

        pg.Clock.Set(new(2027, 4, 1, 0, 5, 0, TimeSpan.Zero));
        var invoice = await Invoices().IssueAsync(t, March);

        // Demo: 5.00 EUR fee, 10 calls included, 5 extra at 0.25 EUR = 1.25. Total 6.25.
        Assert.Equal(625, invoice.TotalCents);
        Assert.Equal(15, invoice.Calls);
        Assert.Equal(InvoiceStatus.Issued, invoice.Status);
    }

    [Fact]
    public async Task Issuing_twice_returns_the_same_invoice_and_explaining_it_matches()
    {
        pg.Require();
        var t = await NewTenantAsync(Plans.Demo);
        for (var i = 0; i < 12; i++) await Usage.RecordAsync(Call(t, $"r{i}", new(2027, 3, 3, 9, i, 0, TimeSpan.Zero)));
        pg.Clock.Set(new(2027, 4, 1, 0, 5, 0, TimeSpan.Zero));

        var svc = Invoices();
        var first = await svc.IssueAsync(t, March);
        var second = await svc.IssueAsync(t, March);
        var explanation = await svc.ExplainAsync(t, March);

        Assert.Equal(first.InvoiceId, second.InvoiceId);
        Assert.Equal(first.IssuedAt, second.IssuedAt);
        Assert.True(explanation.Matches);
        Assert.Equal(12, explanation.Events.Count);
    }

    [Fact]
    public async Task A_period_that_has_not_ended_cannot_be_invoiced()
    {
        pg.Require();
        var t = await NewTenantAsync(Plans.Demo);
        pg.Clock.Set(new(2027, 3, 20, 0, 0, 0, TimeSpan.Zero));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Invoices().IssueAsync(t, March));
    }

    [Fact]
    public async Task A_late_call_does_not_change_the_issued_invoice_and_is_billed_on_the_next_one()
    {
        pg.Require();
        var t = await NewTenantAsync(Plans.Demo);
        for (var i = 0; i < 10; i++) await Usage.RecordAsync(Call(t, $"r{i}", new(2027, 3, 5, 9, i, 0, TimeSpan.Zero)));
        pg.Clock.Set(new(2027, 4, 1, 0, 5, 0, TimeSpan.Zero));
        var svc = Invoices();
        var march = await svc.IssueAsync(t, March);

        // A call from March reaches us after March's invoice was issued.
        var outcome = await Usage.RecordAsync(Call(t, "late-1", new(2027, 3, 31, 23, 59, 0, TimeSpan.Zero)));
        Assert.Equal(RecordOutcome.RecordedLate, outcome);

        Assert.Equal(march.TotalCents, (await svc.GetAsync(t, March))!.TotalCents); // issued invoices never change
        Assert.True((await svc.ExplainAsync(t, March)).Matches);                   // and still rebuild exactly

        pg.Clock.Set(new(2027, 5, 1, 0, 5, 0, TimeSpan.Zero));
        var april = await svc.IssueAsync(t, new BillingPeriod(2027, 4));
        Assert.Equal(1, april.LateCalls);
        Assert.Contains(april.Lines, l => l.Description.Contains("2027-03") && l.AmountCents > 0); // March had no included calls left
        Assert.True((await svc.ExplainAsync(t, new BillingPeriod(2027, 4))).Matches);
    }

    [Fact]
    public async Task Marking_an_invoice_paid_twice_is_harmless()
    {
        pg.Require();
        var t = await NewTenantAsync(Plans.Demo);
        await Usage.RecordAsync(Call(t, "r1", new(2027, 3, 5, 9, 0, 0, TimeSpan.Zero)));
        pg.Clock.Set(new(2027, 4, 1, 0, 5, 0, TimeSpan.Zero));
        var svc = Invoices();
        await svc.IssueAsync(t, March);

        var paid = await svc.MarkPaidAsync(t, March, "pay-1");
        var again = await svc.MarkPaidAsync(t, March, "pay-2");

        Assert.Equal(InvoiceStatus.Paid, paid.Status);
        Assert.Equal(InvoiceStatus.Paid, again.Status);
        Assert.Equal(paid.PaymentRef, again.PaymentRef);
    }
}

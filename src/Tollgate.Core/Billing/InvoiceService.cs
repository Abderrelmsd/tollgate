using System.Text.Json.Nodes;
using Coin;
using Kiln;
using Marten;
using Settle.Cards;
using Tollgate.Core.Accounts;
using Tollgate.Core.Usage;
using JasperFx.Events;

namespace Tollgate.Core.Billing;

public interface IInvoiceService
{
    /// <summary>
    /// Issues the invoice of a closed period. Safe to call twice: the second call returns the first invoice.
    /// <paramref name="allowOpenPeriod"/> is for the demo: it issues the running month early, and calls that
    /// arrive afterwards become late usage on the next invoice (ADR-0004).
    /// </summary>
    Task<InvoiceView> IssueAsync(string tenantId, BillingPeriod period, CancellationToken ct = default, bool allowOpenPeriod = false);

    Task<IReadOnlyList<InvoiceView>> ListAsync(string tenantId, CancellationToken ct = default);

    Task<InvoiceView?> GetAsync(string tenantId, BillingPeriod period, CancellationToken ct = default);

    /// <summary>Recomputes the invoice from raw usage and compares it with what was issued.</summary>
    Task<InvoiceExplanation> ExplainAsync(string tenantId, BillingPeriod period, CancellationToken ct = default);

    Task<byte[]> RenderPdfAsync(string tenantId, BillingPeriod period, CancellationToken ct = default);

    /// <summary>Opens a hosted checkout for the invoice and returns its URL.</summary>
    Task<Uri> RequestPaymentAsync(string tenantId, BillingPeriod period, Uri successUrl, Uri cancelUrl, CancellationToken ct = default);

    /// <summary>Records that the invoice was paid. Idempotent. Used by the webhook and by the demo's "mark paid".</summary>
    Task<InvoiceView> MarkPaidAsync(string tenantId, BillingPeriod period, string paymentRef, CancellationToken ct = default);

    /// <summary>Applies a signed provider webhook. Returns the invoice it settled, or null if it settled none.</summary>
    Task<InvoiceView?> HandleWebhookAsync(string payload, string signature, CancellationToken ct = default);
}

/// <summary>The outcome of rebuilding an invoice from usage events.</summary>
/// <param name="Matches">True when the rebuilt invoice equals the issued one.</param>
public sealed record InvoiceExplanation(
    bool Matches,
    InvoiceDraft Rebuilt,
    long IssuedTotalCents,
    IReadOnlyList<UsageRecorded> Events);

public sealed class InvoiceService(
    IDocumentStore store,
    IUsageStore usage,
    IKiln kiln,
    ICardPayments cards,
    TimeProvider clock) : IInvoiceService
{
    public async Task<InvoiceView> IssueAsync(string tenantId, BillingPeriod period, CancellationToken ct = default, bool allowOpenPeriod = false)
    {
        if (!allowOpenPeriod && period.End > clock.GetUtcNow())
            throw new InvalidOperationException($"Period {period} has not ended yet; its invoice cannot be issued.");

        if (await GetAsync(tenantId, period, ct) is { } existing) return existing;

        await using var session = store.LightweightSession();
        var account = await session.LoadAsync<TenantAccount>(tenantId, ct)
            ?? throw new InvalidOperationException($"Unknown tenant '{tenantId}'.");

        var calls = (await usage.GetEventsAsync(tenantId, period, ct))
            .Where(e => !e.Late && e.Metric == Plan.CallsMetric)
            .Sum(e => e.Quantity);

        var pending = await session.Query<LateAdjustment>()
            .Where(a => a.TenantId == tenantId && a.BilledOn == null && a.Metric == Plan.CallsMetric)
            .ToListAsync(ct);
        var late = new List<LateUsageGroup>();
        foreach (var g in pending.GroupBy(a => a.Period))
        {
            // Included calls the old period had left when it was invoiced, minus late calls earlier invoices already absorbed.
            var old = await session.LoadAsync<InvoiceView>(StreamKeys.Invoice(tenantId, BillingPeriod.Parse(g.Key)), ct);
            var absorbed = (await session.Query<LateAdjustment>()
                .Where(a => a.TenantId == tenantId && a.Period == g.Key && a.BilledOn != null && a.Metric == Plan.CallsMetric)
                .ToListAsync(ct)).Sum(a => a.Quantity);
            var remaining = old is null ? 0 : Math.Max(0, Plans.Require(old.PlanId).IncludedCalls - old.Calls - absorbed);
            late.Add(new LateUsageGroup(g.Key, g.Sum(a => a.Quantity), remaining));
        }

        var plan = account.PlanFor(period);
        var draft = InvoiceCalculator.Build(plan, calls, late);
        var invoiceId = InvoiceIds.For(tenantId, period);
        var issued = new InvoiceIssued(invoiceId, tenantId, period.Id, plan.Id, Plan.Currency,
            clock.GetUtcNow(), draft.Lines, draft.TotalCents, draft.Calls, draft.LateCalls);

        session.Events.StartStream(StreamKeys.Invoice(tenantId, period), issued);
        foreach (var adjustment in pending)
        {
            adjustment.BilledOn = invoiceId;
            session.Store(adjustment);
        }

        try
        {
            await session.SaveChangesAsync(ct);
        }
        catch (ExistingStreamIdCollisionException)
        {
            // Another worker issued it between our check and our write. Theirs stands.
            return (await GetAsync(tenantId, period, ct))!;
        }

        return (await GetAsync(tenantId, period, ct))!;
    }

    public async Task<IReadOnlyList<InvoiceView>> ListAsync(string tenantId, CancellationToken ct = default)
    {
        await using var session = store.QuerySession();
        var invoices = await session.Query<InvoiceView>().Where(i => i.TenantId == tenantId).ToListAsync(ct);
        return invoices.OrderByDescending(i => i.Period, StringComparer.Ordinal).ToList();
    }

    public async Task<InvoiceView?> GetAsync(string tenantId, BillingPeriod period, CancellationToken ct = default)
    {
        await using var session = store.QuerySession();
        return await session.LoadAsync<InvoiceView>(StreamKeys.Invoice(tenantId, period), ct);
    }

    public async Task<InvoiceExplanation> ExplainAsync(string tenantId, BillingPeriod period, CancellationToken ct = default)
    {
        var issued = await GetAsync(tenantId, period, ct)
            ?? throw new InvalidOperationException($"No invoice for {tenantId} in {period}.");

        var events = await usage.GetEventsAsync(tenantId, period, ct);
        var calls = events.Where(e => !e.Late && e.Metric == Plan.CallsMetric).Sum(e => e.Quantity);

        // Late usage absorbed by this invoice is read back from the invoice itself: those lines are the
        // record of what was billed, and the events they came from sit in earlier periods' streams.
        var late = issued.Lines
            .Where(l => l.Description.StartsWith(InvoiceCalculator.LatePrefix, StringComparison.Ordinal))
            .GroupBy(l => l.Description[InvoiceCalculator.LatePrefix.Length..][..7])
            .Select(g =>
            {
                var free = g.Where(l => l.Description.EndsWith("within included calls", StringComparison.Ordinal)).Sum(l => l.Quantity);
                return new LateUsageGroup(g.Key, g.Sum(l => l.Quantity), free);
            })
            .ToList();

        var rebuilt = InvoiceCalculator.Build(Plans.Require(issued.PlanId), calls, late);
        return new(rebuilt.TotalCents == issued.TotalCents && rebuilt.Lines.SequenceEqual(issued.Lines), rebuilt, issued.TotalCents, events);
    }

    public async Task<byte[]> RenderPdfAsync(string tenantId, BillingPeriod period, CancellationToken ct = default)
    {
        var invoice = await GetAsync(tenantId, period, ct)
            ?? throw new InvalidOperationException($"No invoice for {tenantId} in {period}.");
        await using var session = store.QuerySession();
        var account = await session.LoadAsync<TenantAccount>(tenantId, ct);

        var items = new JsonArray();
        foreach (var line in invoice.Lines)
        {
            items.Add(new JsonObject
            {
                ["name"] = line.Description,
                ["quantity"] = line.Quantity,
                ["amount"] = line.AmountCents / 100m,
            });
        }

        var data = new JsonObject
        {
            ["number"] = invoice.InvoiceId,
            ["period"] = invoice.Period,
            ["issued"] = invoice.IssuedAt.ToString("yyyy-MM-dd"),
            ["customer"] = new JsonObject { ["name"] = account?.Name ?? tenantId, ["email"] = account?.Email ?? "" },
            ["items"] = items,
            ["total"] = $"{invoice.TotalCents / 100m:0.00} {invoice.Currency}",
            ["status"] = invoice.Status.ToString(),
        };

        var file = await kiln.RenderAsync(new RenderRequest
        {
            Format = OutputFormat.Pdf,
            TemplateKey = InvoiceTemplate.Key,
            Data = data,
            Locale = "en-GB",
            FileName = $"{invoice.InvoiceId}.pdf",
        }, ct);
        return file.Content;
    }

    public async Task<Uri> RequestPaymentAsync(string tenantId, BillingPeriod period, Uri successUrl, Uri cancelUrl, CancellationToken ct = default)
    {
        var invoice = await GetAsync(tenantId, period, ct)
            ?? throw new InvalidOperationException($"No invoice for {tenantId} in {period}.");
        if (invoice.Status == InvoiceStatus.Paid) throw new InvalidOperationException("The invoice is already paid.");
        if (invoice.CheckoutUrl is { } open && invoice.Status == InvoiceStatus.PaymentRequested) return new Uri(open);

        // The invoice id is the provider reference, and Settle is idempotent by reference.
        var checkout = await cards.CreateCheckoutAsync(new CheckoutRequest(
            Reference: invoice.InvoiceId,
            Amount: new Money(invoice.TotalCents / 100m, invoice.Currency),
            Description: $"Tollgate invoice {invoice.InvoiceId}",
            SuccessUrl: successUrl,
            CancelUrl: cancelUrl), ct);

        await using var session = store.LightweightSession();
        session.Events.Append(StreamKeys.Invoice(tenantId, period),
            new InvoicePaymentRequested(invoice.InvoiceId, checkout.CheckoutRef, checkout.Url.ToString(), clock.GetUtcNow()));
        await session.SaveChangesAsync(ct);
        return checkout.Url;
    }

    public async Task<InvoiceView> MarkPaidAsync(string tenantId, BillingPeriod period, string paymentRef, CancellationToken ct = default)
    {
        var invoice = await GetAsync(tenantId, period, ct)
            ?? throw new InvalidOperationException($"No invoice for {tenantId} in {period}.");
        if (invoice.Status == InvoiceStatus.Paid) return invoice;

        await using var session = store.LightweightSession();
        session.Events.Append(StreamKeys.Invoice(tenantId, period), new InvoicePaid(invoice.InvoiceId, paymentRef, clock.GetUtcNow()));
        await session.SaveChangesAsync(ct);
        return (await GetAsync(tenantId, period, ct))!;
    }

    public async Task<InvoiceView?> HandleWebhookAsync(string payload, string signature, CancellationToken ct = default)
    {
        var evt = cards.ParseWebhook(payload, signature); // throws CardWebhookException on a bad signature
        if (evt.Kind is not (CardEventKind.PaymentSucceeded or CardEventKind.CheckoutCompleted)) return null;
        if (!InvoiceIds.TryParse(evt.Reference, out var tenantId, out var period)) return null;

        var invoice = await GetAsync(tenantId, period, ct);
        if (invoice is null) return null;
        return await MarkPaidAsync(tenantId, period, evt.PaymentRef ?? evt.CheckoutRef ?? "", ct);
    }
}

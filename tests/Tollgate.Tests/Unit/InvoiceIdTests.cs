using Tollgate.Core;
using Tollgate.Core.Billing;

namespace Tollgate.Tests.Unit;

public class InvoiceIdTests
{
    [Fact]
    public void An_id_round_trips()
    {
        var id = InvoiceIds.For("acme", new BillingPeriod(2026, 11));
        Assert.Equal("INV-2026-11-acme", id);
        Assert.True(InvoiceIds.TryParse(id, out var tenant, out var period));
        Assert.Equal("acme", tenant);
        Assert.Equal(new BillingPeriod(2026, 11), period);
    }

    [Fact]
    public void Tenant_ids_may_contain_dashes()
    {
        var id = InvoiceIds.For("acme-labs-eu", new BillingPeriod(2026, 1));
        Assert.True(InvoiceIds.TryParse(id, out var tenant, out _));
        Assert.Equal("acme-labs-eu", tenant);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("INV-")]
    [InlineData("INV-2026-11-")]
    [InlineData("INV-2026-13-acme")]
    [InlineData("INV-2026-11acme")]
    [InlineData("order-123")]
    public void Anything_else_is_rejected(string? reference) =>
        Assert.False(InvoiceIds.TryParse(reference, out _, out _));
}

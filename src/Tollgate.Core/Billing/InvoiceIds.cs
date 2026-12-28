namespace Tollgate.Core.Billing;

/// <summary>
/// Invoice ids are <c>INV-{yyyy-MM}-{tenant}</c>. The id is also the payment provider's reference, so a
/// webhook leads straight back to the invoice stream without a lookup table.
/// </summary>
public static class InvoiceIds
{
    private const string Prefix = "INV-";

    public static string For(string tenantId, BillingPeriod period) => $"{Prefix}{period.Id}-{tenantId}";

    public static bool TryParse(string? reference, out string tenantId, out BillingPeriod period)
    {
        tenantId = "";
        period = default;
        if (reference is null || reference.Length < Prefix.Length + 9 || !reference.StartsWith(Prefix, StringComparison.Ordinal))
            return false;
        if (!BillingPeriod.TryParse(reference.Substring(Prefix.Length, 7), out period)) return false;
        if (reference[Prefix.Length + 7] != '-') return false;
        tenantId = reference[(Prefix.Length + 8)..];
        return tenantId.Length > 0;
    }
}

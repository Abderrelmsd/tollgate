namespace Tollgate.Core.Billing;

/// <summary>The built-in invoice layout, a Kiln PDF definition whose text fields are Scriban.</summary>
public static class InvoiceTemplate
{
    public const string Key = "tollgate-invoice";

    public const string Definition = """
    {
      "pageSize": "A4",
      "footer": "Tollgate invoice {{ number }} - {{ customer.name }}",
      "blocks": [
        { "type": "heading", "text": "Invoice {{ number }}" },
        { "type": "paragraph", "text": "Billing period {{ period }}. Issued {{ issued }}." },
        { "type": "paragraph", "text": "Billed to {{ customer.name }} {{ customer.email }}" },
        { "type": "spacer" },
        { "type": "table", "rows": "items", "columns": [
            { "header": "Description", "path": "name", "width": 5 },
            { "header": "Calls", "path": "quantity", "type": "number", "format": "N0", "width": 1 },
            { "header": "Amount (EUR)", "path": "amount", "type": "number", "format": "N2", "width": 2 } ] },
        { "type": "spacer" },
        { "type": "paragraph", "text": "Total {{ total }}", "align": "right", "bold": true },
        { "type": "paragraph", "text": "Status: {{ status }}", "align": "right" }
      ]
    }
    """;
}

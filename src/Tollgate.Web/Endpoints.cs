using Microsoft.AspNetCore.Authentication;
using Settle.Cards;
using Tollgate.Core;
using Tollgate.Core.Billing;
using Tollgate.Web.Services;

namespace Tollgate.Web;

public static class Endpoints
{
    public static IEndpointRouteBuilder MapTollgateEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/auth/logout", async (HttpContext http) =>
        {
            await http.SignOutAsync(WebComposition.CookieScheme);
            return Results.Redirect("/login");
        });

        // The PDF is rendered on demand from the issued invoice, so it can never disagree with it.
        app.MapGet("/invoices/{period}/pdf", async (string period, HttpContext http, IInvoiceService invoices, CancellationToken ct) =>
        {
            var tenant = http.User.FindFirst(Caller.TenantClaim)?.Value;
            if (tenant is null) return Results.Unauthorized();
            if (!BillingPeriod.TryParse(period, out var p)) return Results.NotFound();
            if (await invoices.GetAsync(tenant, p, ct) is null) return Results.NotFound();
            var pdf = await invoices.RenderPdfAsync(tenant, p, ct);
            return Results.File(pdf, "application/pdf", $"{InvoiceIds.For(tenant, p)}.pdf");
        }).RequireAuthorization();

        // The payment provider calls this. There is no cookie; the signature is the credential.
        app.MapPost("/webhooks/payments", async (HttpRequest request, IInvoiceService invoices, CancellationToken ct) =>
        {
            using var reader = new StreamReader(request.Body);
            var payload = await reader.ReadToEndAsync(ct);
            var signature = request.Headers["Stripe-Signature"].ToString();
            try
            {
                await invoices.HandleWebhookAsync(payload, signature, ct);
                return Results.Ok();
            }
            catch (CardWebhookException)
            {
                return Results.BadRequest();
            }
        }).AllowAnonymous().DisableAntiforgery();

        return app;
    }
}

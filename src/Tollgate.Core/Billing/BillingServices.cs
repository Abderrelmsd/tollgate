using Kiln;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Settle;
using Silo;
using Settle.Cards;
using Settle.Cards.Stripe;
using Tollgate.Core.Keys;

namespace Tollgate.Core.Billing;

public static class BillingServices
{
    /// <summary>
    /// Invoicing for the control plane: Kiln renders the PDF, Settle takes the card payment. With a Stripe secret
    /// key in configuration it talks to Stripe (use a <c>sk_test_</c> key); without one it uses Settle's in-memory
    /// double, which moves no money, so the demo runs offline.
    /// </summary>
    public static IServiceCollection AddTollgateBilling(this IServiceCollection services, IConfiguration config)
    {
        // Kiln keeps tenant-uploaded templates in Silo. Tollgate renders only its own built-in invoice, so Silo's
        // in-memory store is enough and holds nothing (ADR-0009). Custom invoice templates would swap in a real one.
        services.AddSilo(_ => { });
        services.AddSiloInMemory();
        services.AddSiloBedrockData();
        services.AddKiln(o => o.PdfLicense = QuestPdfLicense.Community);
        services.AddKilnBedrockData();
        services.AddKilnTemplate(InvoiceTemplate.Key, OutputFormat.Pdf, InvoiceTemplate.Definition, "Tollgate monthly invoice");

        var stripeKey = config["Stripe:SecretKey"];
        if (string.IsNullOrWhiteSpace(stripeKey))
        {
            services.AddSettleInMemoryCards();
        }
        else
        {
            services.AddSettleStripeCards(o =>
            {
                o.SecretKey = stripeKey;
                var webhook = config["Stripe:WebhookSecret"];
                if (!string.IsNullOrWhiteSpace(webhook)) o.WebhookSecrets.Add(webhook);
            });
        }

        services.AddSingleton<IInvoiceService, InvoiceService>();
        services.AddHostedService<InvoiceRunner>();
        return services;
    }

    /// <summary>API key management with rotation, and the sweeper that ends grace periods.</summary>
    public static IServiceCollection AddTollgateKeys(this IServiceCollection services)
    {
        services.AddSingleton<IApiKeyService, ApiKeyService>();
        services.AddHostedService<KeyRevocationSweeper>();
        return services;
    }
}

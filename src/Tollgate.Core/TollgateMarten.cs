using JasperFx;
using JasperFx.Events;
using JasperFx.Events.Projections;
using Marten;
using Microsoft.Extensions.DependencyInjection;
using Tollgate.Core.Billing;
using Tollgate.Core.Keys;
using Tollgate.Core.Usage;

namespace Tollgate.Core;

/// <summary>Marten configuration shared by the services and by the tests, so they cannot diverge.</summary>
public static class TollgateMarten
{
    public const string Schema = "tollgate";

    public static void Configure(StoreOptions options, string connectionString)
    {
        options.Connection(connectionString);
        options.DatabaseSchemaName = Schema;
        options.AutoCreateSchemaObjects = AutoCreate.CreateOrUpdate;

        // Streams are named by tenant and month, so the key is text, not a Guid (ADR-0001).
        options.Events.StreamIdentity = StreamIdentity.AsString;

        // Read models folded in the same transaction as the event: a dashboard never lags the record.
        options.Projections.Snapshot<MonthlyUsage>(SnapshotLifecycle.Inline);
        options.Projections.Snapshot<InvoiceView>(SnapshotLifecycle.Inline);

        options.Schema.For<UsageReceipt>();
        options.Schema.For<LateAdjustment>().Index(a => a.TenantId);
        options.Schema.For<PendingRevocation>();
    }
}

public static class TollgateCoreExtensions
{
    /// <summary>Registers Marten and the usage store: the part every host shares. Billing and key management are opt-in.</summary>
    public static IServiceCollection AddTollgateCore(this IServiceCollection services, string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        services.AddMarten(o => TollgateMarten.Configure(o, connectionString))
            .UseLightweightSessions();

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IUsageStore, UsageStore>();
        return services;
    }
}

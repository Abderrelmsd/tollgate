using Bedrock;
using Cipher;
using Mesh;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Passport;
using Passport.Server;
using Tally;

namespace Tollgate.Core.Platform;

public static class TollgatePlatform
{
    /// <summary>The Aspire connection-string name of the database.</summary>
    public const string ConnectionName = "tollgate";

    /// <summary>
    /// Everything the three hosts (gateway, web, migrator) share: Marten, Bedrock, Mesh, Cipher, Passport and Tally.
    /// One method, so the hosts cannot drift apart (ADR-0009).
    /// </summary>
    public static IServiceCollection AddTollgatePlatform(this IServiceCollection services, IConfiguration config)
    {
        var owner = config.GetConnectionString(ConnectionName)
            ?? throw new InvalidOperationException($"Connection string '{ConnectionName}' is missing. Run through the AppHost, or set ConnectionStrings__{ConnectionName}.");
        var roles = DatabaseRoles.From(owner, config);

        services.AddTollgateCore(owner);

        services.AddBedrock(o =>
        {
            o.ConnectionString = roles.App;
            o.SystemConnectionString = roles.System;
            o.TenantKeyType = TenantKeyType.Text;
            // SET LOCAL per transaction: the tenant can never outlive its transaction on a pooled connection.
            o.TenantScope = TenantScope.Transaction;
        });
        services.AddMesh();

        // The in-memory key store is for development: sessions do not survive a restart. Production
        // plugs a durable Cipher key store in here (ADR-0009).
        services.AddCipher(o => o.AllowInMemoryKeyStore = config.GetValue("Cipher:AllowInMemoryKeyStore", true));

        services.AddPassport(PermissionCatalog.FromTypes([typeof(Permissions)]));
        services.AddPassportBedrockData();
        services.AddPassportServer(
            db => db.UseNpgsql(owner),
            o =>
            {
                o.Issuer = new Uri(config["Passport:Issuer"] ?? "https://tollgate.localhost");
                o.Development = config.GetValue("Passport:Development", true);
                o.Schema = BootstrapSchemas.PassportServer;
            });

        services.AddTally(_ => { });
        services.AddTallyBedrockData();

        return services;
    }
}

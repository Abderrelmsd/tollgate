using Bedrock;
using Marten;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Passport;
using Passport.Server;
using Tollgate.Core;
using Tollgate.Core.Accounts;
using Tollgate.Core.Platform;

// Runs once before the gateway and the web app start (the AppHost waits for it to finish):
// roles, schemas, Marten tables, and a demo tenant so a fresh checkout has something to sign in to.
var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddTollgatePlatform(builder.Configuration);
builder.Services.AddSingleton<DatabaseBootstrapper>();
builder.Services.AddSingleton<DemoSeeder>();

using var host = builder.Build();
var log = host.Services.GetRequiredService<ILogger<Program>>();
var ct = host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping;

var owner = builder.Configuration.GetConnectionString(TollgatePlatform.ConnectionName)!;
await host.Services.GetRequiredService<DatabaseBootstrapper>()
    .RunAsync(DatabaseRoles.From(owner, builder.Configuration), ct);

await host.Services.GetRequiredService<IDocumentStore>().Storage.ApplyAllConfiguredChangesToDatabaseAsync();
log.LogInformation("Marten schema is up to date");

if (builder.Configuration.GetValue("Demo:Seed", true))
    await host.Services.GetRequiredService<DemoSeeder>().SeedAsync(ct);

log.LogInformation("Migration finished");

public sealed partial class Program;

/// <summary>Creates the demo tenant, its login, its plan and one API key. Safe to run again.</summary>
public sealed class DemoSeeder(
    ITenantAdmin tenants,
    ITenantContextAccessor accessor,
    IAccountService accounts,
    IPrincipalService principals,
    IApiKeys keys,
    IDocumentStore store,
    TimeProvider clock,
    ILogger<DemoSeeder> log)
{
    public const string TenantId = "demo";
    public const string Email = "demo@tollgate.local";

    // Development only. The README says so, and the demo plan has tiny limits anyway.
    public const string Password = "demo-password-1234";

    public async Task SeedAsync(CancellationToken ct)
    {
        using (accessor.UseSystem())
        {
            if ((await tenants.ListAsync(ct)).All(t => t.Id != TenantId))
                await tenants.CreateAsync(TenantId, "Demo Co", ct: ct);
        }

        using (accessor.Use(TenantId))
        {
            var existing = await principals.FindByIdentifierAsync(Email, ct);
            if (existing is null)
            {
                var registration = await accounts.RegisterAsync(Email, Password, "Demo User", ct);
                await accounts.MarkEmailConfirmedAsync(registration.Principal.Id, ct);
            }
        }

        await using (var session = store.LightweightSession())
        {
            if (await session.LoadAsync<TenantAccount>(TenantId, ct) is null)
            {
                session.Store(new TenantAccount
                {
                    Id = TenantId,
                    Name = "Demo Co",
                    Email = Email,
                    PlanId = Plans.Demo.Id,
                    CreatedAt = clock.GetUtcNow(),
                });
                await session.SaveChangesAsync(ct);
            }
        }

        if ((await keys.ListAsync(TenantId, ct)).Count == 0)
        {
            var (view, plaintext) = await keys.CreateAsync(TenantId, "Demo key", ["api"], cancellationToken: ct);
            log.LogWarning("DEMO API KEY (development only, shown once): {Key}   id={Id}", plaintext, view.Id);
        }

        log.LogInformation("Demo tenant ready: sign in at the web app as {Email} (tenant '{Tenant}')", Email, TenantId);
    }
}

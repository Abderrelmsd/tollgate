// `dotnet run --project src/Tollgate.AppHost` starts everything: Postgres, the migrator (schema + demo data),
// the sample API, the gateway and the customer web app. See docs/adr/0010-aspire.md.
var builder = DistributedApplication.CreateBuilder(args);
var src = Path.GetFullPath(Path.Combine(builder.AppHostDirectory, ".."));

var postgres = builder.AddPostgres("postgres")
    .WithDataVolume("tollgate-pg")     // keeps data between runs; `docker volume rm tollgate-pg` resets it
    .WithLifetime(ContainerLifetime.Persistent);
var db = postgres.AddDatabase("tollgate");

// Creates roles and tables, then seeds the demo customer. Runs to completion before anything else starts.
var migrator = builder.AddDotnetProject("migrator", Path.Combine(src, "Tollgate.Migrator", "Tollgate.Migrator.csproj"))
    .WithReference(db).WaitFor(db);

// The product being sold. It trusts the gateway and has no auth of its own.
var sampleApi = builder.AddDotnetProject("sampleapi", Path.Combine(src, "Tollgate.SampleApi", "Tollgate.SampleApi.csproj"));

var gateway = builder.AddDotnetProject("gateway", Path.Combine(src, "Tollgate.Gateway", "Tollgate.Gateway.csproj"))
    .WithHttpEndpoint(port: 5200, name: "http")
    .WithReference(db).WithReference(sampleApi)
    .WaitFor(sampleApi).WaitForCompletion(migrator);

builder.AddDotnetProject("web", Path.Combine(src, "Tollgate.Web", "Tollgate.Web.csproj"))
    .WithHttpEndpoint(port: 5100, name: "http")
    .WithReference(db)
    .WithEnvironment("Demo__Enabled", "true")               // shows "issue now" / "mark paid" so one person can walk the flow
    .WithEnvironment("Gateway__PublicUrl", "http://localhost:5200")
    .WithExternalHttpEndpoints()
    .WaitFor(gateway).WaitForCompletion(migrator);

builder.Build().Run();

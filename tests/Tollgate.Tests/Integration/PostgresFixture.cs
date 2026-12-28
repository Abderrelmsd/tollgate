using Marten;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;
using Tollgate.Core;

namespace Tollgate.Tests.Integration;

/// <summary>A throwaway Postgres shared by the integration tests in one collection. Each test uses its own tenant id, so tests do not interfere.</summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private PostgreSqlContainer? _pg;

    public ServiceProvider Services { get; private set; } = null!;
    public FakeClock Clock { get; } = new(new DateTimeOffset(2027, 3, 15, 12, 0, 0, TimeSpan.Zero));

    private string? _unavailable;

    /// <summary>Skips the calling test, with the reason shown in the results, when no database could be started (no Docker).</summary>
    public void Require()
    {
        if (_unavailable is not null) Assert.Skip(_unavailable);
    }

    public async ValueTask InitializeAsync()
    {
        try { _pg = new PostgreSqlBuilder("postgres:17-alpine").Build(); await _pg.StartAsync(); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _unavailable = "Docker is not available, so the Postgres container could not start: " + ex.Message.Split('\n')[0];
            return;
        }
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddTollgateCore(_pg!.GetConnectionString());
        services.AddSingleton<TimeProvider>(Clock); // replaces System: the last registration wins
        Services = services.BuildServiceProvider();
        await Services.GetRequiredService<IDocumentStore>().Storage.ApplyAllConfiguredChangesToDatabaseAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (Services is not null) await Services.DisposeAsync();
        if (_pg is not null) await _pg.DisposeAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class PostgresCollection : ICollectionFixture<PostgresFixture>
{
    public const string Name = "postgres";
}

/// <summary>A clock tests can move, so "the month ended" does not mean waiting for a month.</summary>
public sealed class FakeClock(DateTimeOffset now) : TimeProvider
{
    private DateTimeOffset _now = now;
    public override DateTimeOffset GetUtcNow() => _now;
    public void Set(DateTimeOffset now) => _now = now;
}

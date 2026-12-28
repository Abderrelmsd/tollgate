using Marten;
using Microsoft.Extensions.Logging;
using Passport.Server;

namespace Tollgate.Core.Keys;

/// <summary>An old key waiting out its grace period after a rotation.</summary>
public sealed class PendingRevocation
{
    public string Id { get; set; } = "";

    public string TenantId { get; set; } = "";

    public Guid KeyId { get; set; }

    public DateTimeOffset RevokeAt { get; set; }
}

/// <param name="Plaintext">The secret, shown once. Passport keeps only its hash.</param>
public sealed record IssuedKey(ApiKeyView Key, string Plaintext);

public interface IApiKeyService
{
    Task<IssuedKey> CreateAsync(string tenantId, string name, CancellationToken ct = default);

    Task<IReadOnlyList<ApiKeyView>> ListAsync(string tenantId, CancellationToken ct = default);

    Task RevokeAsync(string tenantId, Guid keyId, CancellationToken ct = default);

    /// <summary>
    /// Issues a replacement and schedules the old key to be revoked after <paramref name="grace"/>, so a client
    /// can switch over without downtime. Passport has no rotate of its own (ADR-0008).
    /// </summary>
    Task<IssuedKey> RotateAsync(string tenantId, Guid keyId, TimeSpan grace, CancellationToken ct = default);

    /// <summary>Revokes every key whose grace period has ended. Returns how many it revoked.</summary>
    Task<int> RevokeDueAsync(CancellationToken ct = default);
}

/// <summary>Key management on top of Passport's <see cref="IApiKeys"/>: it adds rotation with a grace period.</summary>
public sealed class ApiKeyService(IApiKeys keys, IDocumentStore store, TimeProvider clock) : IApiKeyService
{
    /// <summary>The one scope customer keys carry. Gate reads the tenant; the scope names what the key may call.</summary>
    public const string ApiScope = "api";

    public async Task<IssuedKey> CreateAsync(string tenantId, string name, CancellationToken ct = default)
    {
        var (view, plaintext) = await keys.CreateAsync(tenantId, name, [ApiScope], cancellationToken: ct);
        return new(view, plaintext);
    }

    public Task<IReadOnlyList<ApiKeyView>> ListAsync(string tenantId, CancellationToken ct = default) =>
        keys.ListAsync(tenantId, ct);

    public Task RevokeAsync(string tenantId, Guid keyId, CancellationToken ct = default) =>
        keys.RevokeAsync(tenantId, keyId, ct);

    public async Task<IssuedKey> RotateAsync(string tenantId, Guid keyId, TimeSpan grace, CancellationToken ct = default)
    {
        if (grace < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(grace));

        var old = (await keys.ListAsync(tenantId, ct)).FirstOrDefault(k => k.Id == keyId && !k.Revoked)
            ?? throw new InvalidOperationException("That key does not exist or is already revoked.");

        var (view, plaintext) = await keys.CreateAsync(tenantId, $"{BaseName(old.Name)} (rotated {clock.GetUtcNow():yyyy-MM-dd})",
            old.Scopes, old.ExpiresAt, ct);

        if (grace == TimeSpan.Zero)
        {
            await keys.RevokeAsync(tenantId, keyId, ct);
        }
        else
        {
            await using var session = store.LightweightSession();
            session.Store(new PendingRevocation
            {
                Id = keyId.ToString("N"),
                TenantId = tenantId,
                KeyId = keyId,
                RevokeAt = clock.GetUtcNow() + grace,
            });
            await session.SaveChangesAsync(ct);
        }

        return new(view, plaintext);
    }

    public async Task<int> RevokeDueAsync(CancellationToken ct = default)
    {
        await using var session = store.LightweightSession();
        var now = clock.GetUtcNow();
        var due = await session.Query<PendingRevocation>().Where(p => p.RevokeAt <= now).ToListAsync(ct);
        foreach (var pending in due)
        {
            await keys.RevokeAsync(pending.TenantId, pending.KeyId, ct);
            session.Delete(pending);
        }
        if (due.Count > 0) await session.SaveChangesAsync(ct);
        return due.Count;
    }

    private static string BaseName(string name)
    {
        var i = name.IndexOf(" (rotated ", StringComparison.Ordinal);
        return i < 0 ? name : name[..i];
    }
}

/// <summary>Runs <see cref="IApiKeyService.RevokeDueAsync"/> every minute so grace periods end on time.</summary>
public sealed class KeyRevocationSweeper(IApiKeyService keys, ILogger<KeyRevocationSweeper> log)
    : Microsoft.Extensions.Hosting.BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            try
            {
                var n = await keys.RevokeDueAsync(stoppingToken);
                if (n > 0) log.LogInformation("Revoked {Count} rotated key(s) after their grace period", n);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogError(ex, "Key revocation sweep failed; it will retry");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}

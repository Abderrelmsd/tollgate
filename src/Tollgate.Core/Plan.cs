namespace Tollgate.Core;

/// <summary>
/// What a customer buys. One record drives both enforcement (Gate: rate limit, monthly quota) and
/// billing (monthly fee, included calls, overage), so the two cannot drift apart.
/// All money is integer cents.
/// </summary>
/// <param name="Id">Stable identifier stored on accounts and usage events.</param>
/// <param name="Name">Display name.</param>
/// <param name="MonthlyFeeCents">Flat fee billed every month.</param>
/// <param name="RequestsPerMinute">Sustained rate limit.</param>
/// <param name="Burst">Extra requests allowed in a burst.</param>
/// <param name="IncludedCalls">Calls covered by the monthly fee.</param>
/// <param name="HardCapCalls">Calls per month after which the gateway rejects with 429.</param>
/// <param name="OverageCentsPerThousand">Price of each 1,000 calls beyond <paramref name="IncludedCalls"/>.</param>
public sealed record Plan(
    string Id,
    string Name,
    long MonthlyFeeCents,
    int RequestsPerMinute,
    int Burst,
    long IncludedCalls,
    long HardCapCalls,
    decimal OverageCentsPerThousand)
{
    public const string Currency = "EUR";

    /// <summary>The Tally metric every billable call is recorded against.</summary>
    public const string CallsMetric = "api.calls";
}

/// <summary>The built-in plan catalogue. A deliberately small, in-code list (ADR-0006).</summary>
public static class Plans
{
    public static readonly Plan Free = new("free", "Free", 0, 60, 20, 1_000, 1_000, 0m);

    public static readonly Plan Pro = new("pro", "Pro", 2_900, 1_000, 200, 100_000, 1_000_000, 40m);

    /// <summary>
    /// Tiny limits so the local demo reaches the cap, overage and an invoice in a handful of calls:
    /// 10 calls included, cap at 25, 25 cents per extra call.
    /// </summary>
    public static readonly Plan Demo = new("demo", "Demo", 500, 30, 10, 10, 25, 25_000m);

    public static IReadOnlyList<Plan> All { get; } = [Free, Pro, Demo];

    public static Plan? Find(string? id) =>
        All.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));

    public static Plan Require(string? id) =>
        Find(id) ?? throw new ArgumentException($"Unknown plan '{id}'.", nameof(id));
}

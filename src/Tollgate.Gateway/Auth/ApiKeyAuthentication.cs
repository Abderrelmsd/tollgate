using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using Passport.Server;

namespace Tollgate.Gateway.Auth;

/// <summary>What the gateway knows about the caller once the key is checked. Stored on the request.</summary>
public sealed record CallerContext(string TenantId, string KeyId, string RequestId)
{
    public const string ItemKey = "tollgate.caller";

    public static CallerContext? From(HttpContext http) =>
        http.Items.TryGetValue(ItemKey, out var v) ? v as CallerContext : null;
}

public static class ApiKeyDefaults
{
    public const string Scheme = "ApiKey";
    public const string Header = "X-Api-Key";
    public const string TenantClaim = "tenant_id";
    public const string KeyClaim = "key_id";
}

/// <summary>
/// Reads <c>X-Api-Key</c> (or <c>Authorization: ApiKey …</c>) and asks Passport whether it is valid. Passport
/// stores only a hash of the secret, so a leaked database does not leak keys.
/// </summary>
public sealed class ApiKeyAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IApiKeys keys) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var plaintext = ReadKey(Request);
        if (plaintext is null) return AuthenticateResult.NoResult();

        ApiKeyIdentity? identity;
        try
        {
            identity = await keys.ValidateAsync(plaintext, Context.RequestAborted);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Failing closed: if Passport cannot say the key is good, the request is not admitted.
            Logger.LogError(ex, "API key validation failed");
            return AuthenticateResult.Fail("The key could not be validated.");
        }

        if (identity is null) return AuthenticateResult.Fail("Invalid, expired or revoked API key.");

        var claims = new List<Claim>
        {
            new(ApiKeyDefaults.TenantClaim, identity.Tenant),
            new(ApiKeyDefaults.KeyClaim, identity.Id.ToString()),
            new(ClaimTypes.NameIdentifier, identity.Id.ToString()),
        };
        claims.AddRange(identity.Permissions.Select(p => new Claim("perm", p)));

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, ApiKeyDefaults.Scheme));
        Context.Items[CallerContext.ItemKey] = new CallerContext(
            identity.Tenant, identity.Id.ToString(), RequestIds.For(Context));
        return AuthenticateResult.Success(new AuthenticationTicket(principal, ApiKeyDefaults.Scheme));
    }

    protected override async Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        Response.Headers.WWWAuthenticate = "ApiKey";
        await Response.WriteAsJsonAsync(new
        {
            type = "invalid-api-key",
            title = "A valid API key is required.",
            status = 401,
            detail = $"Send your key in the {ApiKeyDefaults.Header} header.",
        }, options: null, contentType: "application/problem+json", Context.RequestAborted);
    }

    internal static string? ReadKey(HttpRequest request)
    {
        if (request.Headers.TryGetValue(ApiKeyDefaults.Header, out var header) && !string.IsNullOrWhiteSpace(header))
            return header.ToString().Trim();

        var auth = request.Headers.Authorization.ToString();
        const string prefix = "ApiKey ";
        return auth.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? auth[prefix.Length..].Trim() : null;
    }
}

/// <summary>
/// The request id is the idempotency key of a billable call (ADR-0002, ADR-0003). A client that retries a
/// request with the same <c>Idempotency-Key</c> is billed once; otherwise the gateway makes one up.
/// </summary>
public static class RequestIds
{
    public const string IdempotencyHeader = "Idempotency-Key";
    public const string ResponseHeader = "X-Request-Id";
    private const string ItemKey = "tollgate.request-id";
    private const int MaxLength = 128;

    public static string For(HttpContext http)
    {
        if (http.Items.TryGetValue(ItemKey, out var existing) && existing is string s) return s;

        var supplied = http.Request.Headers[IdempotencyHeader].ToString().Trim();
        var id = IsAcceptable(supplied) ? supplied : Guid.CreateVersion7().ToString("N");
        http.Items[ItemKey] = id;
        return id;
    }

    /// <summary>Short, printable and free of the ':' that separates the parts of a receipt id.</summary>
    internal static bool IsAcceptable(string value) =>
        value.Length is > 0 and <= MaxLength && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');
}

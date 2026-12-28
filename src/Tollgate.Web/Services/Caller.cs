using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;

namespace Tollgate.Web.Services;

/// <summary>The signed-in customer, read from the auth cookie. Every page scopes its queries by <see cref="TenantAsync"/>.</summary>
public sealed class Caller(AuthenticationStateProvider auth)
{
    public const string TenantClaim = "tenant_id";
    public const string PrincipalClaim = "principal_id";

    public async Task<string> TenantAsync()
    {
        var user = (await auth.GetAuthenticationStateAsync()).User;
        return user.FindFirstValue(TenantClaim)
            ?? throw new InvalidOperationException("Not signed in.");
    }

    public async Task<string> NameAsync() =>
        (await auth.GetAuthenticationStateAsync()).User.Identity?.Name ?? "";
}

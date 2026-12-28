using Bedrock;
using Tollgate.Gateway.Auth;

namespace Tollgate.Gateway.Usage;

/// <summary>
/// Makes the authenticated tenant the ambient Bedrock tenant for the rest of the request, so Tally and
/// Gate read and write that tenant's rows only (row-level security does the enforcing).
/// </summary>
public sealed class TenantScopeMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext http, ITenantContextAccessor tenants)
    {
        if (CallerContext.From(http) is { } caller)
        {
            using (tenants.Use(caller.TenantId)) await next(http);
            return;
        }
        await next(http);
    }
}

public sealed class RequestIdMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext http)
    {
        var id = RequestIds.For(http);
        http.Response.OnStarting(() =>
        {
            http.Response.Headers[RequestIds.ResponseHeader] = id;
            return Task.CompletedTask;
        });
        return next(http);
    }
}

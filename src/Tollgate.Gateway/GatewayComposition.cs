using Gate;
using Microsoft.AspNetCore.Authentication;
using Tally;
using Tollgate.Core;
using Tollgate.Core.Platform;
using Tollgate.Gateway.Auth;
using Tollgate.Gateway.Usage;
using Yarp.ReverseProxy.Configuration;

namespace Tollgate.Gateway;

/// <summary>Marker so tests can host the gateway in-process with <c>WebApplicationFactory</c>.</summary>
public sealed class GatewayMarker;

public static class GatewayComposition
{
    public const string UpstreamCluster = "sample-api";

    public static IServiceCollection AddTollgateGateway(this IServiceCollection services, IConfiguration config)
    {
        services.AddTollgatePlatform(config);
        services.AddHttpContextAccessor();
        services.AddMemoryCache();

        services.AddAuthentication(ApiKeyDefaults.Scheme)
            .AddScheme<AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(ApiKeyDefaults.Scheme, _ => { });
        services.AddAuthorization();

        // Gate: one policy per plan, built from the same Plan record that prices the invoice.
        services.AddGate(o =>
        {
            o.DefaultPlan = Plans.Free.Id;
            foreach (var plan in Plans.All) o.Plans[plan.Id] = PolicyFor(plan);
        });
        services.AddSingleton<IGatePlanResolver, TenantPlanResolver>();

        // Marten gets every billable call before Tally does (ADR-0001).
        services.DecorateUsageRecorder();

        services.AddReverseProxy().LoadFromMemory(
            [new RouteConfig
            {
                RouteId = "versioned-api",
                ClusterId = UpstreamCluster,
                Match = new RouteMatch { Path = "/v{version:int}/{**rest}" },
            }],
            [new ClusterConfig
            {
                ClusterId = UpstreamCluster,
                Destinations = new Dictionary<string, DestinationConfig>
                {
                    ["primary"] = new() { Address = UpstreamAddress(config) },
                },
            }]);
        return services;
    }

    public static GatePolicy PolicyFor(Plan plan) => new(
        plan.Id,
        new RateLimitRule(plan.RequestsPerMinute, TimeSpan.FromMinutes(1), plan.Burst),
        [new QuotaRule(Plan.CallsMetric, plan.HardCapCalls, PeriodKind.Monthly, AnchorDay: 1, Soft: false, WarnFraction: 0.8m)]);

    /// <summary>The sample API's address: explicit config first, then the Aspire service-discovery variable.</summary>
    public static string UpstreamAddress(IConfiguration config)
    {
        var address = config["SampleApi:Url"] ?? config["services:sampleapi:http:0"];
        if (string.IsNullOrWhiteSpace(address))
            throw new InvalidOperationException("The upstream API address is not set. Configure SampleApi:Url, or run through the AppHost.");
        return address.TrimEnd('/') + "/";
    }

    public static WebApplication UseTollgateGateway(this WebApplication app)
    {
        app.UseMiddleware<RequestIdMiddleware>();
        app.UseAuthentication();
        app.UseMiddleware<TenantScopeMiddleware>();
        app.UseRouting();
        app.UseGate();          // policy, then rate limiter, then quota metering
        app.UseAuthorization();

        app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous().DisableGate();
        app.MapReverseProxy()
            .RequireAuthorization()
            .WithQuota(Plan.CallsMetric);
        return app;
    }
}

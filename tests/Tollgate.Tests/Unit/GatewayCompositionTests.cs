using Gate;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Tally;
using Tollgate.Core;
using Tollgate.Gateway;
using Tollgate.Gateway.Usage;

namespace Tollgate.Tests.Unit;

/// <summary>
/// Builds the gateway's service graph with validation on. No database is touched, but every constructor
/// dependency of every registered service must resolve, which is where stitching packages together breaks.
/// </summary>
public class GatewayCompositionTests
{
    private static WebApplication Build()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:tollgate"] = "Host=localhost;Database=tollgate;Username=owner;Password=pw",
            ["SampleApi:Url"] = "http://localhost:5301",
        });
        builder.Host.UseDefaultServiceProvider(o => { o.ValidateOnBuild = true; o.ValidateScopes = true; });
        builder.Services.AddTollgateGateway(builder.Configuration);
        return builder.Build();
    }

    [Fact]
    public void The_service_graph_is_complete_and_valid()
    {
        using var app = Build();
        Assert.NotNull(app.Services.GetService<IGatePlanResolver>());
    }

    [Fact]
    public void Gate_receives_the_marten_decorated_recorder_not_tallys_own()
    {
        using var app = Build();
        using var scope = app.Services.CreateScope();
        Assert.IsType<MartenUsageRecorder>(scope.ServiceProvider.GetRequiredService<IUsageRecorder>());
    }

    [Fact]
    public void Every_plan_becomes_a_gate_policy_with_a_hard_monthly_quota_matching_the_plan()
    {
        foreach (var plan in Plans.All)
        {
            var policy = GatewayComposition.PolicyFor(plan);
            var quota = Assert.Single(policy.Quotas);
            Assert.Equal(plan.HardCapCalls, quota.Limit);
            Assert.Equal(PeriodKind.Monthly, quota.Period);
            Assert.False(quota.Soft);
            Assert.Equal(plan.RequestsPerMinute, policy.Rate.Permits);
        }
    }

    [Theory]
    [InlineData("/v2/text/stats", "/v2/text")]
    [InlineData("/v2/words/hello/length", "/v2/words")]
    [InlineData("/v1", "/v1")]
    [InlineData("/", "/")]
    [InlineData(null, "/")]
    public void Routes_are_grouped_so_ids_in_the_path_do_not_explode_the_dashboard(string? path, string expected) =>
        Assert.Equal(expected, MartenUsageRecorder.RouteKey(path));

    [Fact]
    public void The_upstream_address_is_required()
    {
        var empty = new ConfigurationBuilder().Build();
        Assert.Throws<InvalidOperationException>(() => GatewayComposition.UpstreamAddress(empty));
    }

    [Fact]
    public void The_upstream_address_falls_back_to_aspire_service_discovery()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["services:sampleapi:http:0"] = "http://sample:8080" }).Build();
        Assert.Equal("http://sample:8080/", GatewayComposition.UpstreamAddress(config));
    }
}

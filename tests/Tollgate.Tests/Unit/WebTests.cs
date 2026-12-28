using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Tollgate.Core.Billing;
using Tollgate.Core.Keys;
using Tollgate.Web;
using Tollgate.Web.Components.Pages;
using Tollgate.Web.Components.Shared;
using Tollgate.Web.Services;

namespace Tollgate.Tests.Unit;

public class WebTests
{
    private static WebApplication BuildWeb()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:tollgate"] = "Host=localhost;Database=tollgate;Username=owner;Password=pw",
        });
        builder.Host.UseDefaultServiceProvider(o => { o.ValidateOnBuild = true; o.ValidateScopes = true; });
        builder.Services.AddTollgateWeb(builder.Configuration);
        return builder.Build();
    }

    [Fact]
    public void The_web_service_graph_is_complete_and_valid()
    {
        using var app = BuildWeb();
        using var scope = app.Services.CreateScope();
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IInvoiceService>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IApiKeyService>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<AccountOnboarding>());
    }

    [Fact]
    public void Without_a_stripe_key_the_app_uses_the_in_memory_card_double_so_the_demo_runs_offline()
    {
        using var app = BuildWeb();
        var cards = app.Services.GetRequiredService<Settle.Cards.ICardPayments>();
        Assert.IsType<Settle.Cards.InMemoryCardPayments>(cards);
    }

    [Theory]
    [InlineData("Acme Labs", "acme-labs")]
    [InlineData("  Acme   Labs  ", "acme-labs")]
    [InlineData("Dev & Co.", "dev-co")]
    [InlineData("Café Müller", "cafe-muller")]
    [InlineData("--x--y--", "x-y")]
    [InlineData("!!", "")]
    public void Company_names_become_safe_tenant_ids(string company, string slug) =>
        Assert.Equal(slug, AccountOnboarding.Slug(company));

    [Fact]
    public void A_tenant_id_is_never_longer_than_forty_characters() =>
        Assert.True(AccountOnboarding.Slug(new string('a', 200)).Length <= 40);

    [Theory]
    [InlineData("/invoices", "/invoices")]
    [InlineData("/keys?x=1", "/keys?x=1")]
    [InlineData(null, "/")]
    [InlineData("", "/")]
    [InlineData("https://evil.example/", "/")]
    [InlineData("//evil.example/", "/")]
    [InlineData("/\\evil.example", "/")]
    [InlineData("javascript:alert(1)", "/")]
    public void After_signing_in_you_can_only_be_sent_to_a_local_path(string? returnUrl, string expected) =>
        Assert.Equal(expected, Login.SafeReturn(returnUrl));

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(3, 5)]
    [InlineData(7, 10)]
    [InlineData(130, 200)]
    [InlineData(1000, 1000)]
    [InlineData(1001, 2000)]
    public void Chart_axes_round_up_to_a_tidy_maximum(decimal max, decimal axis) =>
        Assert.Equal(axis, BarChart.Nice(max));

    [Fact]
    public async Task The_chart_writes_dot_decimals_even_when_the_server_culture_uses_commas()
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("fr-FR");
        try
        {
            var html = await RenderAsync<BarChart>(new Dictionary<string, object?>
            {
                ["Bars"] = new List<BarChart.Bar> { new("1", 3), new("2", 7), new("3", 0) },
                ["Title"] = "Calls per day",
                ["Description"] = "A test chart.",
            });

            Assert.Contains("<svg", html);
            Assert.DoesNotMatch(@"(x|y|width|height)=""\d+,\d+""", html);
            Assert.Contains("<title", html);   // the chart is labelled for screen readers
            Assert.Equal(3, System.Text.RegularExpressions.Regex.Matches(html, "class=\"tg-bar").Count);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public async Task An_empty_chart_renders_without_dividing_by_zero()
    {
        var html = await RenderAsync<BarChart>(new Dictionary<string, object?>
        {
            ["Bars"] = new List<BarChart.Bar>(),
            ["Title"] = "Nothing",
        });
        Assert.Contains("<svg", html);
    }

    private static async Task<string> RenderAsync<T>(IDictionary<string, object?> parameters) where T : IComponent
    {
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var output = await renderer.RenderComponentAsync<T>(ParameterView.FromDictionary(parameters));
            return output.ToHtmlString();
        });
    }
}

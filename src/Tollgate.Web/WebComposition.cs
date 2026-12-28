using Canvas;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Components.Authorization;
using Tollgate.Core.Billing;
using Tollgate.Core.Platform;
using Tollgate.Web.Components;
using Tollgate.Web.Services;

namespace Tollgate.Web;

/// <summary>Marker so tests can host the web app in-process.</summary>
public sealed class WebMarker;

public static class WebComposition
{
    public const string CookieScheme = CookieAuthenticationDefaults.AuthenticationScheme;

    public static IServiceCollection AddTollgateWeb(this IServiceCollection services, IConfiguration config)
    {
        services.AddTollgatePlatform(config);
        services.AddTollgateBilling(config);
        services.AddTollgateKeys();

        services.AddRazorComponents().AddInteractiveServerComponents();
        services.AddCascadingAuthenticationState();
        services.AddHttpContextAccessor();

        services.AddAuthentication(CookieScheme).AddCookie(CookieScheme, o =>
        {
            o.LoginPath = "/login";
            o.Cookie.Name = "tollgate.session";
            o.Cookie.HttpOnly = true;
            o.Cookie.SameSite = SameSiteMode.Lax;
            o.ExpireTimeSpan = TimeSpan.FromHours(8);
            o.SlidingExpiration = true;
        });
        services.AddAuthorization();

        services.AddScoped<Caller>();
        services.AddScoped<AccountOnboarding>();
        services.AddScoped<Accounts>();
        services.Configure<DemoOptions>(config.GetSection("Demo"));

        RegisterIcons();
        return services;
    }

    public static WebApplication UseTollgateWeb(this WebApplication app)
    {
        if (!app.Environment.IsDevelopment()) app.UseExceptionHandler("/Error", createScopeForErrors: true);
        app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseAntiforgery();

        app.MapStaticAssets();
        app.MapTollgateEndpoints();
        app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
        return app;
    }

    /// <summary>Canvas ships a small icon set; these are the few extra ones this app needs (24px, stroked).</summary>
    private static void RegisterIcons()
    {
        IconSet.Register("key", ["M15 7a4 4 0 1 1-3.9 4.9L4 19v2h3v-2h2v-2h2l1.9-1.9", "M16 9h.01"]);
        IconSet.Register("chart", ["M4 20V10", "M10 20V4", "M16 20v-8", "M22 20H2"]);
        IconSet.Register("receipt", ["M6 3h12v18l-3-2-3 2-3-2-3 2z", "M9 8h6", "M9 12h6"]);
        IconSet.Register("refresh", ["M20 11a8 8 0 0 0-14.9-3M4 5v4h4", "M4 13a8 8 0 0 0 14.9 3M20 19v-4h-4"]);
        IconSet.Register("download", ["M12 3v12", "M7 11l5 5 5-5", "M4 20h16"]);
        IconSet.Register("logout", ["M10 4H5v16h5", "M15 8l4 4-4 4", "M19 12H9"]);
    }
}

/// <summary>Switches for the local demo. Off in production configuration.</summary>
public sealed class DemoOptions
{
    /// <summary>Shows the buttons that let one person walk the whole flow in minutes (issue early, mark paid).</summary>
    public bool Enabled { get; set; }
}

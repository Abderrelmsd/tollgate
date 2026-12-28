using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Tollgate.Core.Platform;

/// <summary>
/// Bedrock needs three logins: the application role (row-level security applies, owns nothing), a system role
/// (BYPASSRLS, for background work with no tenant), and the owner that creates tables. The owner's connection
/// string comes from the host (Aspire); the other two are derived from it so there is one thing to configure.
/// </summary>
public sealed record DatabaseRoles(string Owner, string App, string System, string AppPassword, string SystemPassword)
{
    public const string AppRole = "tollgate_app";
    public const string SystemRole = "tollgate_system";

    // Development defaults only. Real deployments set Database:AppPassword and Database:SystemPassword.
    private const string DevAppPassword = "tollgate-app-dev-only";
    private const string DevSystemPassword = "tollgate-system-dev-only";

    public static DatabaseRoles From(string ownerConnectionString, IConfiguration config)
    {
        var appPassword = config["Database:AppPassword"] ?? DevAppPassword;
        var systemPassword = config["Database:SystemPassword"] ?? DevSystemPassword;
        return new(
            ownerConnectionString,
            As(ownerConnectionString, AppRole, appPassword),
            As(ownerConnectionString, SystemRole, systemPassword),
            appPassword,
            systemPassword);
    }

    private static string As(string connectionString, string user, string password)
    {
        var b = new NpgsqlConnectionStringBuilder(connectionString) { Username = user, Password = password };
        return b.ConnectionString;
    }
}

using Bedrock;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using Kiln.Data;
using Passport.Data;
using Silo.Data;
using Passport.Server;
using Tally.Data;

namespace Tollgate.Core.Platform;

public static class BootstrapSchemas
{
    public const string PassportServer = "passport_server";
}

/// <summary>
/// Prepares an empty Postgres database for Bedrock: creates the two login roles, applies each package's own
/// schema script (tables, row-level security, immutability triggers) and grants the roles what they need.
/// Safe to run on every start: a script runs once, recorded in <c>tollgate_bootstrap</c>.
/// </summary>
public sealed class DatabaseBootstrapper(ILogger<DatabaseBootstrapper> log)
{
    public async Task RunAsync(DatabaseRoles roles, CancellationToken ct = default)
    {
        await using var source = NpgsqlDataSource.Create(roles.Owner);
        await using var conn = await source.OpenConnectionAsync(ct);

        await Exec(conn, "CREATE TABLE IF NOT EXISTS tollgate_bootstrap (name text PRIMARY KEY, applied_at timestamptz NOT NULL DEFAULT now())", ct);
        await EnsureRole(conn, DatabaseRoles.AppRole, roles.AppPassword, bypassRls: false, ct);
        await EnsureRole(conn, DatabaseRoles.SystemRole, roles.SystemPassword, bypassRls: true, ct);

        await ApplyOnce(conn, "tally", TallyScript(roles.Owner), ct);
        await ApplyOnce(conn, "passport", PassportScript(roles.Owner), ct);
        await ApplyOnce(conn, "passport-server", PassportServerScript(roles.Owner), ct);
        await ApplyOnce(conn, "silo", Script<SiloDb>(roles.Owner, (o, t) => new SiloDb(o, t), db => db.GenerateSchemaScript()), ct);
        await ApplyOnce(conn, "kiln", Script<KilnDb>(roles.Owner, (o, t) => new KilnDb(o, t), db => db.GenerateSchemaScript()), ct);

        await Grant(conn, ct);
        log.LogInformation("Database is ready");
    }

    private static string TallyScript(string owner) => Script<TallyDb>(owner, (o, t) => new TallyDb(o, t), db => db.GenerateSchemaScript());

    private static string PassportScript(string owner) => Script<PassportDb>(owner, (o, t) => new PassportDb(o, t), db => db.GenerateSchemaScript());

    /// <summary>Asks a package's own Bedrock context for its DDL. Nothing connects: the script is generated from the model.</summary>
    private static string Script<T>(string owner, Func<DbContextOptions<T>, ITenantContext, T> create, Func<T, string> script)
        where T : BedrockDbContext
    {
        using var db = create(Options<T>(owner), new FixedTenantContext("bootstrap", isSystem: true));
        return script(db);
    }

    private static string PassportServerScript(string owner)
    {
        using var db = new PassportServerDb(Options<PassportServerDb>(owner), new PassportServerSchema(BootstrapSchemas.PassportServer));
        return $"CREATE SCHEMA IF NOT EXISTS {BootstrapSchemas.PassportServer};\n{db.Database.GenerateCreateScript()}";
    }

    private static DbContextOptions<T> Options<T>(string connectionString) where T : DbContext =>
        new DbContextOptionsBuilder<T>().UseNpgsql(connectionString).Options;

    private async Task ApplyOnce(NpgsqlConnection conn, string name, string script, CancellationToken ct)
    {
        await using var tx = await conn.BeginTransactionAsync(ct);
        await using (var check = new NpgsqlCommand("SELECT 1 FROM tollgate_bootstrap WHERE name = $1", conn, tx))
        {
            check.Parameters.AddWithValue(name);
            if (await check.ExecuteScalarAsync(ct) is not null)
            {
                log.LogDebug("Schema '{Name}' already applied", name);
                return;
            }
        }

        await using (var run = new NpgsqlCommand(script, conn, tx)) await run.ExecuteNonQueryAsync(ct);
        await using (var mark = new NpgsqlCommand("INSERT INTO tollgate_bootstrap (name) VALUES ($1)", conn, tx))
        {
            mark.Parameters.AddWithValue(name);
            await mark.ExecuteNonQueryAsync(ct);
        }
        await tx.CommitAsync(ct);
        log.LogInformation("Applied schema '{Name}'", name);
    }

    private static async Task EnsureRole(NpgsqlConnection conn, string role, string password, bool bypassRls, CancellationToken ct)
    {
        // DO blocks take no parameters, so the password is escaped as a literal. It comes from configuration, not from users.
        var literal = "'" + password.Replace("'", "''") + "'";
        var attrs = bypassRls ? "BYPASSRLS" : "NOBYPASSRLS";
        await Exec(conn, $"""
            DO $$
            BEGIN
              IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = '{role}') THEN
                CREATE ROLE {role} LOGIN PASSWORD {literal} NOSUPERUSER NOCREATEDB NOCREATEROLE {attrs};
              ELSE
                ALTER ROLE {role} LOGIN PASSWORD {literal} NOSUPERUSER {attrs};
              END IF;
            END $$;
            """, ct);
    }

    private static async Task Grant(NpgsqlConnection conn, CancellationToken ct)
    {
        foreach (var schema in new[] { "public", BootstrapSchemas.PassportServer })
        {
            foreach (var role in new[] { DatabaseRoles.AppRole, DatabaseRoles.SystemRole })
            {
                await Exec(conn, $"""
                    GRANT USAGE ON SCHEMA {schema} TO {role};
                    GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA {schema} TO {role};
                    GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA {schema} TO {role};
                    """, ct);
            }
        }
    }

    private static async Task Exec(NpgsqlConnection conn, string sql, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}

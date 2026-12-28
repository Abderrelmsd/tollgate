using System.Text;
using System.Text.RegularExpressions;
using System.Security.Claims;
using Bedrock;
using Marten;
using Passport;
using Tollgate.Core;
using Tollgate.Core.Accounts;

namespace Tollgate.Web.Services;

public sealed record SignedUp(string TenantId, Guid PrincipalId, string Name);

/// <summary>Creates a customer: a Passport tenant, its first user, and a free-plan account (ADR-0006).</summary>
public sealed partial class AccountOnboarding(
    ITenantAdmin tenants,
    ITenantContextAccessor accessor,
    IAccountService accounts,
    IDocumentStore store,
    TimeProvider clock)
{
    public async Task<SignedUp> SignUpAsync(string company, string name, string email, string password, CancellationToken ct = default)
    {
        var tenantId = Slug(company);
        if (tenantId.Length < 3) throw new ArgumentException("The company name needs at least 3 letters or digits.", nameof(company));

        using (accessor.UseSystem())
        {
            if ((await tenants.ListAsync(ct)).Any(t => t.Id == tenantId))
                throw new InvalidOperationException("That company name is taken. Try another.");
            await tenants.CreateAsync(tenantId, company.Trim(), ct: ct);
        }

        Registration registration;
        using (accessor.Use(tenantId))
        {
            registration = await accounts.RegisterAsync(email.Trim(), password, name.Trim(), ct);
            // No email service in this template (ADR-0009), so the address is trusted as typed.
            await accounts.MarkEmailConfirmedAsync(registration.Principal.Id, ct);
        }

        await using var session = store.LightweightSession();
        session.Store(new TenantAccount
        {
            Id = tenantId,
            Name = company.Trim(),
            Email = email.Trim(),
            PlanId = Plans.Free.Id,
            CreatedAt = clock.GetUtcNow(),
        });
        await session.SaveChangesAsync(ct);
        return new(tenantId, registration.Principal.Id, name.Trim());
    }

    public static ClaimsPrincipal PrincipalFor(string tenantId, Guid principalId, string name) =>
        new(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, name),
            new Claim(Caller.TenantClaim, tenantId),
            new Claim(Caller.PrincipalClaim, principalId.ToString()),
        ], WebComposition.CookieScheme));

    /// <summary>Lowercase letters, digits and single dashes, at most 40 characters: safe in ids, keys and URLs.</summary>
    public static string Slug(string company)
    {
        var sb = new StringBuilder();
        foreach (var c in company.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD))
        {
            if (char.IsAsciiLetterOrDigit(c)) sb.Append(c);
            else if (char.IsWhiteSpace(c) || c is '-' or '_' or '.') sb.Append('-');
        }
        var slug = Dashes().Replace(sb.ToString(), "-").Trim('-');
        return slug.Length > 40 ? slug[..40].TrimEnd('-') : slug;
    }

    [GeneratedRegex("-{2,}")]
    private static partial Regex Dashes();
}

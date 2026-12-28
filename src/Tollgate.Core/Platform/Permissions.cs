using Passport;

namespace Tollgate.Core.Platform;

/// <summary>The permission catalogue Passport checks against (a fixed list defined in code).</summary>
public static class Permissions
{
    [Permission("Call the metered API with an API key")]
    public const string ApiCall = "api.call";

    [Permission("Manage keys, plan and invoices for the account")]
    public const string Manage = "account.manage";
}

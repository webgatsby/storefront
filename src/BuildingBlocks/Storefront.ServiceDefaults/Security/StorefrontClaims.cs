using System.Security.Claims;

namespace Storefront.ServiceDefaults.Security;

public static class StorefrontClaims
{
    public const string Subject = "sub";
    public const string Email = "email";
    public const string PreferredUsername = "preferred_username";

    /// <summary>Flat realm-roles claim, produced by a protocol mapper configured in the realm.</summary>
    public const string Roles = "roles";

    public static Guid GetUserId(this ClaimsPrincipal principal)
    {
        var subject = principal.FindFirstValue(Subject);
        return Guid.TryParse(subject, out var id)
            ? id
            : throw new InvalidOperationException("The access token has no valid 'sub' claim.");
    }

    public static string GetEmail(this ClaimsPrincipal principal) =>
        principal.FindFirstValue(Email)
        ?? throw new InvalidOperationException("The access token has no 'email' claim.");
}

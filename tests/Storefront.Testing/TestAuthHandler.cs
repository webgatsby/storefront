using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Storefront.ServiceDefaults.Security;

namespace Storefront.Testing;

/// <summary>
/// Replaces JWT validation in tests. The caller is described by the Authorization header:
/// <c>Test {userId};{email};{role1,role2}</c>. No header means anonymous.
/// </summary>
public sealed class TestAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "Test";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers.Authorization.ToString();
        if (!header.StartsWith(SchemeName + " ", StringComparison.Ordinal))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var parts = header[(SchemeName.Length + 1)..].Split(';');
        var claims = new List<Claim>
        {
            new(StorefrontClaims.Subject, parts[0]),
            new(StorefrontClaims.Email, parts.ElementAtOrDefault(1) ?? $"{parts[0]}@test.local"),
        };
        claims.AddRange((parts.ElementAtOrDefault(2) ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(role => new Claim(StorefrontClaims.Roles, role)));

        var identity = new ClaimsIdentity(claims, SchemeName, StorefrontClaims.PreferredUsername, StorefrontClaims.Roles);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
    }
}

public static class TestAuthExtensions
{
    public static IServiceCollection AddTestAuthentication(this IServiceCollection services)
    {
        services.AddAuthentication(TestAuthHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(TestAuthHandler.SchemeName, _ => { });

        services.PostConfigure<AuthenticationOptions>(options =>
        {
            options.DefaultScheme = TestAuthHandler.SchemeName;
            options.DefaultAuthenticateScheme = TestAuthHandler.SchemeName;
            options.DefaultChallengeScheme = TestAuthHandler.SchemeName;
        });

        return services;
    }

    public static HttpClient As(this HttpClient client, TestUser user)
    {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            TestAuthHandler.SchemeName, $"{user.Id};{user.Email};{string.Join(',', user.Roles)}");
        return client;
    }
}

public sealed record TestUser(Guid Id, string Email, params string[] Roles)
{
    public static TestUser Customer() => new(Guid.NewGuid(), $"buyer-{Guid.NewGuid():N}@test.local", "customer");

    public static TestUser Admin() => new(Guid.NewGuid(), "admin@test.local", "customer", "admin");
}

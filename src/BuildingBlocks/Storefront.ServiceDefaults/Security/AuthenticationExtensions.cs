using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Storefront.ServiceDefaults.Security;

public static class AuthenticationExtensions
{
    /// <summary>Aspire resource name of the identity provider.</summary>
    public const string IdentityResource = "keycloak";
    public const string Realm = "storefront";
    public const string Audience = "storefront-api";

    /// <summary>
    /// Every service validates tokens itself (zero trust between services); the gateway's check is
    /// only an early rejection, not the security boundary.
    /// </summary>
    public static TBuilder AddStorefrontAuthentication<TBuilder>(this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        builder.Services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddKeycloakJwtBearer(IdentityResource, Realm, options =>
            {
                options.Audience = Audience;
                options.MapInboundClaims = false;
                options.TokenValidationParameters.NameClaimType = StorefrontClaims.PreferredUsername;
                options.TokenValidationParameters.RoleClaimType = StorefrontClaims.Roles;

                if (builder.Environment.IsDevelopment())
                {
                    options.RequireHttpsMetadata = false;
                }
            });

        builder.Services.AddAuthorizationBuilder()
            .AddPolicy(Policies.Customer, policy => policy.RequireAuthenticatedUser())
            .AddPolicy(Policies.Admin, policy => policy.RequireRole(Roles.Admin));

        return builder;
    }
}

public static class Policies
{
    public const string Customer = "customer";
    public const string Admin = "admin";
}

public static class Roles
{
    public const string Admin = "admin";
}

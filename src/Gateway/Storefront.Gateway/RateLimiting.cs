using System.Threading.RateLimiting;
using Storefront.ServiceDefaults.Security;

namespace Storefront.Gateway;

internal static class RateLimiting
{
    public const string PerClientPolicy = "per-client";

    /// <summary>
    /// Token bucket per caller: the user id for authenticated requests, the remote address otherwise.
    /// Limits come from configuration so they can differ between environments.
    /// </summary>
    public static WebApplicationBuilder AddGatewayRateLimiting(this WebApplicationBuilder builder)
    {
        var settings = builder.Configuration.GetSection("RateLimiting").Get<RateLimitSettings>() ?? new RateLimitSettings();

        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = (context, _) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    context.HttpContext.Response.Headers.RetryAfter = ((int)retryAfter.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture);
                }

                return ValueTask.CompletedTask;
            };

            options.AddPolicy(PerClientPolicy, context =>
            {
                var partitionKey = context.User.Identity?.IsAuthenticated == true
                    ? $"user:{context.User.FindFirst(StorefrontClaims.Subject)?.Value}"
                    : $"ip:{context.Connection.RemoteIpAddress}";

                return RateLimitPartition.GetTokenBucketLimiter(partitionKey, _ => new TokenBucketRateLimiterOptions
                {
                    TokenLimit = settings.TokenLimit,
                    TokensPerPeriod = settings.TokensPerPeriod,
                    ReplenishmentPeriod = TimeSpan.FromSeconds(settings.ReplenishmentPeriodSeconds),
                    QueueLimit = 0,
                    AutoReplenishment = true,
                });
            });
        });

        return builder;
    }

    private sealed class RateLimitSettings
    {
        public int TokenLimit { get; init; } = 100;

        public int TokensPerPeriod { get; init; } = 50;

        public int ReplenishmentPeriodSeconds { get; init; } = 1;
    }
}

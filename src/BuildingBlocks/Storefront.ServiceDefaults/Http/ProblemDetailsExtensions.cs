using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Storefront.ServiceDefaults.Http;

internal static class ProblemDetailsExtensions
{
    public static IServiceCollection AddStorefrontProblemDetails(this IServiceCollection services)
    {
        services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
        {
            context.ProblemDetails.Instance ??= $"{context.HttpContext.Request.Method} {context.HttpContext.Request.Path}";

            var traceId = Activity.Current?.TraceId.ToString() ?? context.HttpContext.TraceIdentifier;
            context.ProblemDetails.Extensions.TryAdd("traceId", traceId);
        });

        services.AddExceptionHandler<UnhandledExceptionHandler>();
        return services;
    }
}

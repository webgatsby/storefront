using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Storefront.ServiceDefaults.Data;

/// <summary>Optional seed step that runs right after migrations, inside the same scope.</summary>
public interface IDataSeeder<in TContext>
    where TContext : DbContext
{
    Task SeedAsync(TContext context, CancellationToken cancellationToken);
}

public static class DatabaseMigrationExtensions
{
    /// <summary>
    /// Applies pending migrations before the host starts serving traffic when
    /// <c>Database:MigrateOnStartup</c> is true. Intended for local runs and tests; in a real
    /// deployment migrations are a separate pipeline step (see docs/adr/0007-database-migrations.md).
    /// </summary>
    public static IServiceCollection AddMigrationOnStartup<TContext>(this IServiceCollection services, IConfiguration configuration)
        where TContext : DbContext
    {
        if (configuration.GetValue("Database:MigrateOnStartup", defaultValue: false))
        {
            services.AddHostedService<DatabaseMigrator<TContext>>();
        }

        return services;
    }

    public static IServiceCollection AddDataSeeder<TContext, TSeeder>(this IServiceCollection services)
        where TContext : DbContext
        where TSeeder : class, IDataSeeder<TContext> =>
        services.AddScoped<IDataSeeder<TContext>, TSeeder>();
}

internal sealed partial class DatabaseMigrator<TContext>(
    IServiceScopeFactory scopeFactory,
    IHostEnvironment environment,
    ILogger<DatabaseMigrator<TContext>> logger) : IHostedService
    where TContext : DbContext
{
    private static readonly ActivitySource ActivitySource = new("Storefront.Migrations");

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        using var activity = ActivitySource.StartActivity($"Migrate {typeof(TContext).Name}");
        await using var scope = scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<TContext>();

        var strategy = context.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async ct => await context.Database.MigrateAsync(ct), cancellationToken);
        LogMigrated(logger, typeof(TContext).Name, environment.ApplicationName);

        foreach (var seeder in scope.ServiceProvider.GetServices<IDataSeeder<TContext>>())
        {
            await seeder.SeedAsync(context, cancellationToken);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Information, Message = "Database for {Context} is up to date ({Application})")]
    private static partial void LogMigrated(ILogger logger, string context, string application);
}

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Wolverine;
using Xunit;

namespace Storefront.Testing;

/// <summary>
/// Hosts one service in memory against a real PostgreSQL database. The broker is replaced by
/// Wolverine's in-process stubs, so tests observe outgoing messages with tracked sessions instead
/// of needing RabbitMQ.
/// </summary>
public class ServiceFactory<TProgram>(PostgresFixture postgres, string connectionName) : WebApplicationFactory<TProgram>, IAsyncLifetime
    where TProgram : class
{
    private readonly string _database = $"test_{Guid.NewGuid():N}";

    protected virtual IDictionary<string, string?> Settings => new Dictionary<string, string?>();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting($"ConnectionStrings:{connectionName}", postgres.ConnectionStringFor(_database));
        builder.UseSetting("ConnectionStrings:rabbitmq", "amqp://guest:guest@localhost:5672");
        builder.UseSetting("ConnectionStrings:redis", "localhost:6379");
        builder.UseSetting("Database:MigrateOnStartup", "true");
        foreach (var (key, value) in Settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureServices(services =>
        {
            services.DisableAllExternalWolverineTransports();
            services.AddTestAuthentication();
            ConfigureTestServices(services);
        });
    }

    protected virtual void ConfigureTestServices(IServiceCollection services)
    {
    }

    public IHost Host => Services.GetRequiredService<IHost>();

    public async ValueTask InitializeAsync()
    {
        await postgres.CreateDatabaseAsync(_database);

        // Forces the host to start (migrations, Wolverine) before the first test.
        _ = Server;
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        GC.SuppressFinalize(this);
    }
}

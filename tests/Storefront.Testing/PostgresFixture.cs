using Testcontainers.PostgreSql;
using Xunit;

namespace Storefront.Testing;

/// <summary>One PostgreSQL container per test assembly; each test class gets its own database.</summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17-alpine").Build();

    public string ConnectionStringFor(string database) =>
        _container.GetConnectionString().Replace("Database=postgres", $"Database={database}", StringComparison.Ordinal);

    /// <summary>Databases are created up front: Wolverine sets up its tables before EF Core migrations run.</summary>
    public async Task<string> CreateDatabaseAsync(string database)
    {
        var result = await _container.ExecScriptAsync($"CREATE DATABASE \"{database}\";");
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"Could not create database {database}: {result.Stderr}");
        }

        return ConnectionStringFor(database);
    }

    public ValueTask InitializeAsync() => new(_container.StartAsync());

    public ValueTask DisposeAsync() => _container.DisposeAsync();
}

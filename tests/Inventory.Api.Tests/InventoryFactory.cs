using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Storefront.Testing;

[assembly: AssemblyFixture(typeof(PostgresFixture))]

namespace Inventory.Api.Tests;

public sealed class InventoryFactory(PostgresFixture postgres) : ServiceFactory<Program>(postgres, "inventory-db")
{
    public FakeTimeProvider Clock { get; } = new(DateTimeOffset.UtcNow);

    protected override IDictionary<string, string?> Settings => new Dictionary<string, string?>
    {
        ["Inventory:InitialStockForNewProducts"] = "10",
        ["Inventory:ReservationTtl"] = "00:15:00",
    };

    protected override void ConfigureTestServices(IServiceCollection services)
    {
        services.RemoveAll<TimeProvider>();
        services.AddSingleton<TimeProvider>(Clock);

        // Tests drive expiry explicitly; the background sweep would race them whenever the clock moves.
        var worker = services.Single(d => d.ImplementationType == typeof(Domain.ReservationExpiryWorker));
        services.Remove(worker);
    }
}

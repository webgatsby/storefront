using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Storefront.Testing;

[assembly: AssemblyFixture(typeof(PostgresFixture))]

namespace Catalog.Api.Tests;

public sealed class CatalogFactory(PostgresFixture postgres) : ServiceFactory<Program>(postgres, "catalog-db")
{
    protected override void ConfigureTestServices(IServiceCollection services)
    {
        // Redis is an optimisation layer; an in-memory L2 keeps these tests about the catalog.
        services.RemoveAll<IDistributedCache>();
        services.AddDistributedMemoryCache();
    }
}

using Storefront.Testing;

[assembly: AssemblyFixture(typeof(PostgresFixture))]

namespace Ordering.Api.Tests;

public sealed class OrderingFactory(PostgresFixture postgres) : ServiceFactory<Program>(postgres, "ordering-db");

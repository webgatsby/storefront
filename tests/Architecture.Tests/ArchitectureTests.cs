using System.Reflection;
using NetArchTest.Rules;

namespace Architecture.Tests;

public sealed class ArchitectureTests
{
    private static readonly Assembly OrderingDomain = typeof(Ordering.Domain.Orders.Order).Assembly;
    private static readonly Assembly OrderingApplication = typeof(Ordering.Application.Orders.OrderCommandHandler).Assembly;
    private static readonly Assembly OrderingInfrastructure = typeof(Ordering.Infrastructure.DependencyInjection).Assembly;
    private static readonly Assembly Contracts = typeof(Storefront.Contracts.Events.OrderSubmitted).Assembly;

    /// <summary>Deployable services. None may reference another: they talk over HTTP, gRPC and the broker only.</summary>
    private static readonly string[] ServiceAssemblies =
    [
        "Catalog.Api",
        "Basket.Api",
        "Ordering.Api",
        "Inventory.Api",
        "Payment.Api",
        "Notification.Api",
        "Storefront.Gateway",
    ];

    public static TheoryData<string> Services => [.. ServiceAssemblies];

    [Fact]
    public void Ordering_domain_depends_on_nothing_but_the_common_primitives() =>
        AssertNoDependency(
            Types.InAssembly(OrderingDomain),
            "Ordering.Application",
            "Ordering.Infrastructure",
            "Storefront.Contracts",
            "Microsoft.EntityFrameworkCore",
            "Wolverine",
            "Npgsql",
            "Microsoft.AspNetCore");

    [Fact]
    public void Ordering_application_does_not_know_about_persistence_or_transport() =>
        AssertNoDependency(
            Types.InAssembly(OrderingApplication),
            "Ordering.Infrastructure",
            "Microsoft.EntityFrameworkCore",
            "Wolverine",
            "Npgsql",
            "Dapper",
            "Microsoft.AspNetCore");

    [Fact]
    public void Ordering_infrastructure_does_not_depend_on_the_api() =>
        AssertNoDependency(Types.InAssembly(OrderingInfrastructure), "Ordering.Api");

    [Theory]
    [MemberData(nameof(Services))]
    public void Services_do_not_reference_each_other(string service)
    {
        var assembly = Assembly.Load(service);
        var others = ServiceAssemblies.Where(name => name != service).ToHashSet();

        var references = ReferencedAssembliesOf(assembly).ToList();

        references.Where(others.Contains).ShouldBeEmpty();
        references.Where(r => r.StartsWith("Ordering.", StringComparison.Ordinal) && !service.StartsWith("Ordering.", StringComparison.Ordinal)).ShouldBeEmpty();
    }

    [Fact]
    public void Integration_events_are_immutable_sealed_records()
    {
        var events = Types.InAssembly(Contracts).That().ResideInNamespace("Storefront.Contracts.Events").GetTypes().ToList();

        events.ShouldNotBeEmpty();
        events.ShouldAllBe(t => t.IsSealed);
        events.SelectMany(t => t.GetProperties())
            .Where(p => p.SetMethod != null && p.SetMethod.IsPublic && !IsInitOnly(p.SetMethod))
            .ShouldBeEmpty();
    }

    [Fact]
    public void Aggregates_do_not_expose_public_setters()
    {
        var mutable = Types.InAssembly(OrderingDomain)
            .That().ResideInNamespace("Ordering.Domain.Orders").And().AreClasses()
            .GetTypes()
            .SelectMany(t => t.GetProperties().Select(p => (Type: t, Property: p)))
            .Where(x => x.Property.SetMethod is { IsPublic: true } setter && !IsInitOnly(setter))
            .Select(x => $"{x.Type.Name}.{x.Property.Name}")
            .ToList();

        mutable.ShouldBeEmpty();
    }

    private static void AssertNoDependency(Types types, params string[] forbidden)
    {
        var result = types.ShouldNot().HaveDependencyOnAny(forbidden).GetResult();
        (result.FailingTypeNames ?? []).ShouldBeEmpty();
    }

    // Only the service's own closure of first-party assemblies, not the framework.
    private static HashSet<string> ReferencedAssembliesOf(Assembly root)
    {
        var seen = new HashSet<string>();
        var queue = new Queue<Assembly>([root]);
        while (queue.TryDequeue(out var current))
        {
            foreach (var reference in current.GetReferencedAssemblies())
            {
                var name = reference.Name!;
                if (IsFirstParty(name) && seen.Add(name))
                {
                    queue.Enqueue(Assembly.Load(reference));
                }
            }
        }

        return seen;
    }

    private static bool IsFirstParty(string name) =>
        name.StartsWith("Storefront.", StringComparison.Ordinal)
        || name.EndsWith(".Api", StringComparison.Ordinal)
        || name.StartsWith("Ordering.", StringComparison.Ordinal);

    private static bool IsInitOnly(MethodInfo setter) =>
        setter.ReturnParameter.GetRequiredCustomModifiers().Any(m => m.FullName == "System.Runtime.CompilerServices.IsExternalInit");
}

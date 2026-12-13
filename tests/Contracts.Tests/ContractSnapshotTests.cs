using System.Text;
using Storefront.Contracts.Events;
using Storefront.Messaging;

namespace Contracts.Tests;

/// <summary>
/// Integration events are a public API between independently deployed services. Any change to their
/// shape or to the broker topology shows up as a diff in the verified snapshot and must be approved
/// on purpose (additive changes are safe; renames and removals need a versioning plan).
/// </summary>
public sealed class ContractSnapshotTests
{
    private static readonly IReadOnlyList<Type> Events = [.. typeof(OrderSubmitted).Assembly.GetExportedTypes()
        .Where(t => t.Namespace == typeof(OrderSubmitted).Namespace)
        .OrderBy(t => t.Name, StringComparer.Ordinal)];

    [Fact]
    public void Event_shapes_are_stable()
    {
        var text = new StringBuilder();
        foreach (var type in Events)
        {
            text.AppendLine(type.FullName);
            foreach (var parameter in type.GetConstructors().Single().GetParameters())
            {
                text.AppendLine($"  {parameter.Name}: {Describe(parameter.ParameterType)}");
            }
        }

        Snapshot.Match(text.ToString(), "event-shapes");
    }

    [Fact]
    public void Exchange_names_are_stable() =>
        Snapshot.Match(
            string.Join('\n', Events
                .Where(t => !t.Name.EndsWith("Line", StringComparison.Ordinal) && t != typeof(OrderItem) && t != typeof(ShippingAddress))
                .Select(t => $"{t.Name} -> {IntegrationEventTopology.ExchangeFor(t)}")),
            "exchanges");

    private static string Describe(Type type) =>
        Nullable.GetUnderlyingType(type) is { } underlying
            ? Describe(underlying) + "?"
            : type.IsGenericType
                ? $"{type.Name[..type.Name.IndexOf('`', StringComparison.Ordinal)]}<{string.Join(", ", type.GetGenericArguments().Select(Describe))}>"
                : type.Name;
}

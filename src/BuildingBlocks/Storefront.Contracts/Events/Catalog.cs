namespace Storefront.Contracts.Events;

/// <summary>Published by Catalog when a product is added to the assortment.</summary>
public sealed record ProductCreated(Guid ProductId, string Name, DateTimeOffset OccurredAt);

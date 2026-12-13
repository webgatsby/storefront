namespace Catalog.Api.Domain;

/// <summary>
/// Catalog has no invariants worth an aggregate: a product is a record with a few guarded setters.
/// The rich model lives in Ordering, where the rules are (see ADR 0003).
/// </summary>
public sealed class Product
{
    public const int NameMaxLength = 200;
    public const int DescriptionMaxLength = 4000;

    private Product()
    {
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public string Description { get; private set; } = string.Empty;

    public decimal Price { get; private set; }

    public Guid CategoryId { get; private set; }

    public bool IsActive { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Product Create(string name, string description, decimal price, Guid categoryId, DateTimeOffset now) =>
        new()
        {
            Id = Guid.CreateVersion7(now),
            Name = name,
            Description = description,
            Price = price,
            CategoryId = categoryId,
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now,
        };

    public void Update(string name, string description, decimal price, Guid categoryId, DateTimeOffset now)
    {
        Name = name;
        Description = description;
        Price = price;
        CategoryId = categoryId;
        UpdatedAt = now;
    }

    public void Discontinue(DateTimeOffset now)
    {
        IsActive = false;
        UpdatedAt = now;
    }
}

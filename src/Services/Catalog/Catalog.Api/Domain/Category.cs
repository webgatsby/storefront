namespace Catalog.Api.Domain;

public sealed class Category
{
    public const int NameMaxLength = 100;
    public const int SlugMaxLength = 100;

    private Category()
    {
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public string Slug { get; private set; } = string.Empty;

    public static Category Create(string name, string slug) =>
        new() { Id = Guid.CreateVersion7(), Name = name, Slug = slug };
}

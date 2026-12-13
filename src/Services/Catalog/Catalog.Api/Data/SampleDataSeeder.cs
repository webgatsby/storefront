using Catalog.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Storefront.Contracts.Events;
using Storefront.ServiceDefaults.Data;
using Wolverine.EntityFrameworkCore;

namespace Catalog.Api.Data;

/// <summary>Fills an empty catalog for local runs. Products go through the outbox like any other, so Inventory learns about them.</summary>
internal sealed class SampleDataSeeder(
    IDbContextOutbox<CatalogDbContext> outbox,
    CatalogSettings settings,
    TimeProvider clock) : IDataSeeder<CatalogDbContext>
{
    private static readonly (string Name, string Slug, (string Name, string Description, decimal Price)[] Products)[] Data =
    [
        ("Keyboards", "keyboards",
        [
            ("Mechanical Keyboard TKL", "Tenkeyless layout, hot-swappable switches, PBT keycaps.", 89.00m),
            ("Low-profile Wireless Keyboard", "Bluetooth and 2.4 GHz, three device slots, aluminium frame.", 119.00m),
            ("Ergonomic Split Keyboard", "Tented split layout with thumb clusters and wrist rests.", 249.00m),
        ]),
        ("Mice", "mice",
        [
            ("Wireless Mouse", "Silent clicks, 4000 DPI sensor, USB-C charging.", 39.90m),
            ("Vertical Ergonomic Mouse", "Handshake grip that reduces wrist pronation.", 54.50m),
        ]),
        ("Displays", "displays",
        [
            ("27\" 4K Monitor", "IPS panel, 99% sRGB, USB-C with 65 W power delivery.", 429.00m),
            ("34\" Ultrawide Monitor", "3440x1440, 144 Hz, curved VA panel.", 599.00m),
        ]),
        ("Accessories", "accessories",
        [
            ("USB-C Dock", "Dual HDMI, gigabit Ethernet, 100 W pass-through charging.", 149.00m),
            ("Laptop Stand", "Aluminium, six height positions, folds flat.", 45.00m),
            ("Desk Mat", "900x400 mm, stitched edges, water-resistant surface.", 24.90m),
        ]),
    ];

    public async Task SeedAsync(CatalogDbContext context, CancellationToken cancellationToken)
    {
        if (!settings.SeedSampleData || await context.Categories.AnyAsync(cancellationToken))
        {
            return;
        }

        var now = clock.GetUtcNow();
        foreach (var (categoryName, slug, products) in Data)
        {
            var category = Category.Create(categoryName, slug);
            outbox.DbContext.Categories.Add(category);

            foreach (var (name, description, price) in products)
            {
                var product = Product.Create(name, description, price, category.Id, now);
                outbox.DbContext.Products.Add(product);
                await outbox.PublishAsync(new ProductCreated(product.Id, product.Name, now));
            }
        }

        await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);
    }
}

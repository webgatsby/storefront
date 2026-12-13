using Inventory.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Wolverine.EntityFrameworkCore;

namespace Inventory.Api.Data;

public sealed class InventoryDbContext(DbContextOptions<InventoryDbContext> options) : DbContext(options)
{
    public DbSet<StockItem> StockItems => Set<StockItem>();

    public DbSet<Reservation> Reservations => Set<Reservation>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("inventory");

        modelBuilder.Entity<StockItem>(stock =>
        {
            stock.ToTable("stock_items", t => t.HasCheckConstraint("CK_stock_items_reserved_within_on_hand", "\"Reserved\" >= 0 AND \"Reserved\" <= \"OnHand\""));
            stock.HasKey(s => s.ProductId);
            stock.Property(s => s.ProductId).ValueGeneratedNever();
            stock.Property(s => s.ProductName).HasMaxLength(200);
            stock.Ignore(s => s.Available);
            stock.Property<uint>("Version").IsRowVersion();
        });

        modelBuilder.Entity<Reservation>(reservation =>
        {
            reservation.ToTable("reservations");
            reservation.HasKey(r => r.OrderId);
            reservation.Property(r => r.OrderId).ValueGeneratedNever();
            reservation.Property(r => r.Status).HasConversion<string>().HasMaxLength(16);
            reservation.OwnsMany(r => r.Lines, lines => lines.ToJson());
            reservation.Property<uint>("Version").IsRowVersion();

            // The expiration sweep only ever looks at active reservations.
            reservation.HasIndex(r => r.ExpiresAt).HasFilter("\"Status\" = 'Active'");
        });

        modelBuilder.MapWolverineEnvelopeStorage("wolverine");
    }
}

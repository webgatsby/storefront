using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Ordering.Domain.Orders;

namespace Ordering.Infrastructure.Data.Configurations;

internal sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("orders");
        builder.HasKey(o => o.Id);
        builder.Property(o => o.Id).ValueGeneratedNever();

        builder.Property(o => o.BuyerEmail).HasMaxLength(320).IsRequired();
        builder.Property(o => o.Status).HasConversion<string>().HasMaxLength(32);
        builder.Property(o => o.CancellationReason).HasMaxLength(500);

        builder.ComplexProperty(o => o.Total, money =>
        {
            money.Property(m => m.Amount).HasColumnName("TotalAmount").HasPrecision(14, 2);
            money.Property(m => m.Currency).HasColumnName("Currency").HasMaxLength(3).IsFixedLength();
        });

        builder.ComplexProperty(o => o.ShippingAddress, address =>
        {
            address.Property(a => a.Recipient).HasColumnName("ShipToRecipient").HasMaxLength(200);
            address.Property(a => a.Street).HasColumnName("ShipToStreet").HasMaxLength(200);
            address.Property(a => a.City).HasColumnName("ShipToCity").HasMaxLength(100);
            address.Property(a => a.PostalCode).HasColumnName("ShipToPostalCode").HasMaxLength(20);
            address.Property(a => a.Country).HasColumnName("ShipToCountry").HasMaxLength(2).IsFixedLength();
        });

        builder.HasMany(o => o.Lines).WithOne().HasForeignKey("OrderId").OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(o => o.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Ignore(o => o.DomainEvents);
        builder.Property<uint>("Version").IsRowVersion();

        // "My orders" page: keyset on (CreatedAt, Id) per buyer.
        builder.HasIndex(o => new { o.BuyerId, o.CreatedAt, o.Id }).IsDescending(false, true, true);
    }
}

internal sealed class OrderLineConfiguration : IEntityTypeConfiguration<OrderLine>
{
    public void Configure(EntityTypeBuilder<OrderLine> builder)
    {
        builder.ToTable("order_lines");
        builder.HasKey("OrderId", nameof(OrderLine.ProductId));
        builder.Property(l => l.ProductName).HasMaxLength(200).IsRequired();
        builder.Ignore(l => l.Total);

        builder.ComplexProperty(l => l.UnitPrice, money =>
        {
            money.Property(m => m.Amount).HasColumnName("UnitPrice").HasPrecision(12, 2);
            money.Property(m => m.Currency).HasColumnName("Currency").HasMaxLength(3).IsFixedLength();
        });
    }
}

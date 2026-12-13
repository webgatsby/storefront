using Microsoft.EntityFrameworkCore;
using Wolverine.EntityFrameworkCore;

namespace Payment.Api.Data;

public sealed class PaymentDbContext(DbContextOptions<PaymentDbContext> options) : DbContext(options)
{
    public DbSet<Domain.Payment> Payments => Set<Domain.Payment>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("payment");

        modelBuilder.Entity<Domain.Payment>(payment =>
        {
            payment.ToTable("payments");
            payment.HasKey(p => p.Id);
            payment.HasIndex(p => p.OrderId).IsUnique();
            payment.Property(p => p.Amount).HasPrecision(14, 2);
            payment.Property(p => p.Currency).HasMaxLength(3).IsFixedLength();
            payment.Property(p => p.Status).HasConversion<string>().HasMaxLength(16);
            payment.Property(p => p.ProviderReference).HasMaxLength(100);
            payment.Property(p => p.FailureReason).HasMaxLength(500);
            payment.Property<uint>("Version").IsRowVersion();
        });

        modelBuilder.MapWolverineEnvelopeStorage("wolverine");
    }
}

/// <summary>Used only by <c>dotnet ef</c> to generate migrations; never at runtime.</summary>
internal sealed class DesignTimeDbContextFactory : Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory<PaymentDbContext>
{
    public PaymentDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<PaymentDbContext>().UseNpgsql("Host=localhost;Database=payment").Options);
}

using CODGuard.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CODGuard.Infrastructure.Data.Configurations;

public class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> b)
    {
        b.Property(o => o.OrderNo).HasMaxLength(20).IsUnicode(false).IsRequired();
        b.HasIndex(o => o.OrderNo).IsUnique();

        b.Property(o => o.AddressLine).HasMaxLength(250).IsRequired();
        b.Property(o => o.Landmark).HasMaxLength(150).IsRequired();
        b.Property(o => o.RiskReasons).HasMaxLength(1000);
        b.Property(o => o.OverrideNote).HasMaxLength(500);

        b.Property(o => o.Total).HasPrecision(18, 2);
        b.Property(o => o.DeliveryCharge).HasPrecision(18, 2);
        b.Property(o => o.AdvancePaid).HasPrecision(18, 2);

        // Optimistic concurrency: two users saving the same order → DbUpdateConcurrencyException.
        b.Property(o => o.RowVersion).IsRowVersion();

        // Order list and reports filter by these.
        b.HasIndex(o => o.Status);
        b.HasIndex(o => o.CreatedAt);

        b.HasOne(o => o.Customer)
            .WithMany(c => c.Orders)
            .HasForeignKey(o => o.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(o => o.Area)
            .WithMany(a => a.Orders)
            .HasForeignKey(o => o.AreaId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(o => o.AssignedAgent)
            .WithMany()
            .HasForeignKey(o => o.AssignedAgentId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(o => o.AssignedRider)
            .WithMany()
            .HasForeignKey(o => o.AssignedRiderId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}


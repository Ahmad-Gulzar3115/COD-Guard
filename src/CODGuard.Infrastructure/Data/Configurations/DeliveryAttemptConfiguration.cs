using CODGuard.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CODGuard.Infrastructure.Data.Configurations;

public class DeliveryAttemptConfiguration : IEntityTypeConfiguration<DeliveryAttempt>
{
    public void Configure(EntityTypeBuilder<DeliveryAttempt> b)
    {
        b.Property(d => d.Reason).HasMaxLength(500);
        b.HasIndex(d => new { d.OrderId, d.AttemptNo }).IsUnique();

        b.HasOne(d => d.Order)
            .WithMany(o => o.DeliveryAttempts)
            .HasForeignKey(d => d.OrderId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(d => d.Rider)
            .WithMany()
            .HasForeignKey(d => d.RiderId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}


using CODGuard.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CODGuard.Infrastructure.Data.Configurations;

public class RefusalDisputeConfiguration : IEntityTypeConfiguration<RefusalDispute>
{
    public void Configure(EntityTypeBuilder<RefusalDispute> b)
    {
        // SHA-256 as 64 hex characters.
        b.Property(r => r.TokenHash).HasMaxLength(64).IsFixedLength().IsUnicode(false).IsRequired();
        b.Property(r => r.CustomerComment).HasMaxLength(500);

        b.HasIndex(r => r.TokenHash).IsUnique();
        b.HasIndex(r => r.DeliveryAttemptId).IsUnique();
        // Lets the expiry check find open disputes quickly.
        b.HasIndex(r => new { r.Response, r.ExpiresAt });

        b.HasOne(r => r.DeliveryAttempt)
            .WithOne(d => d.Dispute)
            .HasForeignKey<RefusalDispute>(r => r.DeliveryAttemptId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}


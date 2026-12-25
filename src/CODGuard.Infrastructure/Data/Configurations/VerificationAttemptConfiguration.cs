using CODGuard.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CODGuard.Infrastructure.Data.Configurations;

public class VerificationAttemptConfiguration : IEntityTypeConfiguration<VerificationAttempt>
{
    public void Configure(EntityTypeBuilder<VerificationAttempt> b)
    {
        b.Property(v => v.Notes).HasMaxLength(500);
        b.HasIndex(v => new { v.OrderId, v.AttemptNo }).IsUnique();

        b.HasOne(v => v.Order)
            .WithMany(o => o.VerificationAttempts)
            .HasForeignKey(v => v.OrderId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(v => v.Agent)
            .WithMany()
            .HasForeignKey(v => v.AgentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}


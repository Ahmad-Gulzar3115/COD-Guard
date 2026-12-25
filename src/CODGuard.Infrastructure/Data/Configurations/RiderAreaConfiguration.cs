using CODGuard.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CODGuard.Infrastructure.Data.Configurations;

public class RiderAreaConfiguration : IEntityTypeConfiguration<RiderArea>
{
    public void Configure(EntityTypeBuilder<RiderArea> b)
    {
        // Composite primary key = the unique (RiderUserId, AreaId) constraint.
        b.HasKey(ra => new { ra.RiderUserId, ra.AreaId });

        b.HasOne(ra => ra.Rider)
            .WithMany(u => u.RiderAreas)
            .HasForeignKey(ra => ra.RiderUserId)
            .OnDelete(DeleteBehavior.Restrict);

        b.HasOne(ra => ra.Area)
            .WithMany(a => a.RiderAreas)
            .HasForeignKey(ra => ra.AreaId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}


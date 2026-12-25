using CODGuard.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CODGuard.Infrastructure.Data.Configurations;

public class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> b)
    {
        b.Property(c => c.FullName).HasMaxLength(100).IsRequired();
        // Normalized 03XXXXXXXXX (R10): always 11 ASCII digits.
        b.Property(c => c.Phone).HasMaxLength(11).IsFixedLength().IsUnicode(false).IsRequired();
        b.HasIndex(c => c.Phone).IsUnique();

        // One login maps to at most one customer. On a nullable column EF Core adds the filter
        // "[UserId] IS NOT NULL", so many customers without a login are still allowed.
        b.HasIndex(c => c.UserId).IsUnique();

        b.HasOne(c => c.User)
            .WithMany()
            .HasForeignKey(c => c.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}


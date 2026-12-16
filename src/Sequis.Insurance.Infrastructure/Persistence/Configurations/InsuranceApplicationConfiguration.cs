using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sequis.Insurance.Domain.Entities;

namespace Sequis.Insurance.Infrastructure.Persistence.Configurations;

public class InsuranceApplicationConfiguration : IEntityTypeConfiguration<InsuranceApplication>
{
    public void Configure(EntityTypeBuilder<InsuranceApplication> builder)
    {
        builder.ToTable("insurance_applications");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");

        builder.Property(x => x.ApplicationNumber)
            .HasColumnName("application_number")
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(x => x.CustomerName)
            .HasColumnName("customer_name")
            .HasMaxLength(200)
            .IsRequired();

        builder.Property(x => x.ProductCode)
            .HasColumnName("product_code")
            .HasMaxLength(50)
            .IsRequired();

        builder.Property(x => x.Premium)
            .HasColumnName("premium")
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(x => x.Status)
            .HasColumnName("status")
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at");

        // Business keys and query patterns used by the dashboard.
        builder.HasIndex(x => x.ApplicationNumber)
            .IsUnique()
            .HasDatabaseName("ux_insurance_applications_number");

        builder.HasIndex(x => x.CreatedAt)
            .HasDatabaseName("ix_insurance_applications_created_at");

        builder.HasIndex(x => new { x.Status, x.CreatedAt })
            .HasDatabaseName("ix_insurance_applications_status_created_at");

        builder.HasMany(x => x.Images)
            .WithOne(x => x.Application)
            .HasForeignKey(x => x.ApplicationId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MpAnalytics.Core.Catalog;

namespace MpAnalytics.Infrastructure.Persistence.Configurations;

public sealed class ProductLinkConfiguration : IEntityTypeConfiguration<ProductLink>
{
    public void Configure(EntityTypeBuilder<ProductLink> builder)
    {
        builder.ToTable("product_links");
        builder.HasKey(link => link.Id);
        builder.Property(link => link.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();
        builder.Property(link => link.WbProductId)
            .HasColumnName("wb_product_id")
            .IsRequired();
        builder.Property(link => link.OzonProductId)
            .HasColumnName("ozon_product_id")
            .IsRequired();
        builder.Property(link => link.Status)
            .HasColumnName("status")
            .HasMaxLength(16)
            .HasConversion(
                status => CatalogConverters.ToDb(status),
                value => CatalogConverters.StatusFromDb(value))
            .IsRequired();
        builder.Property(link => link.MatchRule)
            .HasColumnName("match_rule")
            .HasMaxLength(16)
            .HasConversion(
                rule => CatalogConverters.ToDb(rule),
                value => CatalogConverters.RuleFromDb(value))
            .IsRequired();
        builder.Property(link => link.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .IsRequired();
        builder.Property(link => link.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnType("timestamptz")
            .IsRequired();
        builder.Property(link => link.ConfirmedAt)
            .HasColumnName("confirmed_at")
            .HasColumnType("timestamptz");

        builder.HasOne<Product>()
            .WithMany()
            .HasForeignKey(link => link.WbProductId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Product>()
            .WithMany()
            .HasForeignKey(link => link.OzonProductId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(link => link.WbProductId)
            .IsUnique()
            .HasFilter("status <> 'unlinked'")
            .HasDatabaseName("ux_product_links_active_wb");
        builder.HasIndex(link => link.OzonProductId)
            .IsUnique()
            .HasFilter("status <> 'unlinked'")
            .HasDatabaseName("ux_product_links_active_ozon");
        builder.HasIndex(link => link.Status)
            .HasDatabaseName("ix_product_links_status");
        builder.Ignore(link => link.IsActive);
    }
}

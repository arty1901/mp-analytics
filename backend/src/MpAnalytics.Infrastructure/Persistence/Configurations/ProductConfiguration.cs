using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Catalog;

namespace MpAnalytics.Infrastructure.Persistence.Configurations;

public sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("products");
        builder.HasKey(product => product.Id);
        builder.Property(product => product.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();
        builder.Property(product => product.AccountId)
            .HasColumnName("account_id")
            .IsRequired();
        builder.Property(product => product.Marketplace)
            .HasColumnName("marketplace")
            .HasMaxLength(16)
            .HasConversion(
                marketplace => MarketplaceConverters.ToDb(marketplace),
                value => MarketplaceConverters.FromDb(value))
            .IsRequired();
        builder.Property(product => product.ExternalId)
            .HasColumnName("external_id")
            .HasMaxLength(64)
            .IsRequired();
        builder.Property(product => product.VendorCode)
            .HasColumnName("vendor_code")
            .HasMaxLength(128);
        builder.Property(product => product.Barcodes)
            .HasColumnName("barcodes")
            .HasColumnType("text[]")
            .IsRequired();
        builder.Property(product => product.Title)
            .HasColumnName("title")
            .HasMaxLength(512);
        builder.Property(product => product.Brand)
            .HasColumnName("brand")
            .HasMaxLength(256);
        builder.Property(product => product.Category)
            .HasColumnName("category")
            .HasMaxLength(256);
        builder.Property(product => product.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .IsRequired();
        builder.Property(product => product.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.HasOne<Account>()
            .WithMany()
            .HasForeignKey(product => product.AccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(product => new { product.AccountId, product.Marketplace, product.ExternalId })
            .IsUnique()
            .HasDatabaseName("ux_products_account_marketplace_external");
        builder.HasIndex(product => new { product.AccountId, product.VendorCode })
            .HasDatabaseName("ix_products_account_vendor_code");
        builder.HasIndex(product => new { product.AccountId, product.UpdatedAt })
            .HasDatabaseName("ix_products_account_updated_at");
    }
}

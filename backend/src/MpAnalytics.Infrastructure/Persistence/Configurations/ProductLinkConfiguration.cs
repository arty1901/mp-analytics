using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MpAnalytics.Core.Catalog;
using MpAnalytics.Core.Workspaces;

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
        builder.Property(link => link.WorkspaceId)
            .HasColumnName("workspace_id")
            .IsRequired();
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
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Product>()
            .WithMany()
            .HasForeignKey(link => link.OzonProductId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(link => new { link.WorkspaceId, link.WbProductId })
            .IsUnique()
            .HasFilter("status <> 'unlinked'")
            .HasDatabaseName("ux_product_links_active_wb");
        builder.HasIndex(link => new { link.WorkspaceId, link.OzonProductId })
            .IsUnique()
            .HasFilter("status <> 'unlinked'")
            .HasDatabaseName("ux_product_links_active_ozon");
        builder.HasIndex(link => new { link.WorkspaceId, link.Status })
            .HasDatabaseName("ix_product_links_status");
        builder.HasOne<Workspace>()
    .WithMany()
    .HasForeignKey(link => link.WorkspaceId)
    .OnDelete(DeleteBehavior.Cascade);
        builder.Ignore(link => link.IsActive);
    }
}

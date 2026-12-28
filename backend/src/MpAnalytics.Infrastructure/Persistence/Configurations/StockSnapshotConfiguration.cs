using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Catalog;

namespace MpAnalytics.Infrastructure.Persistence.Configurations;

public sealed class StockSnapshotConfiguration : IEntityTypeConfiguration<StockSnapshot>
{
    public void Configure(EntityTypeBuilder<StockSnapshot> builder)
    {
        builder.ToTable("stocks_snapshot");
        builder.HasKey(snapshot => snapshot.Id);
        builder.Property(snapshot => snapshot.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();
        builder.Property(snapshot => snapshot.AccountId)
            .HasColumnName("account_id")
            .IsRequired();
        builder.Property(snapshot => snapshot.ProductId)
            .HasColumnName("product_id")
            .IsRequired();
        builder.Property(snapshot => snapshot.WarehouseName)
            .HasColumnName("warehouse_name")
            .HasMaxLength(256)
            .IsRequired();
        builder.Property(snapshot => snapshot.Quantity)
            .HasColumnName("quantity")
            .IsRequired();
        builder.Property(snapshot => snapshot.CapturedAt)
            .HasColumnName("captured_at")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.HasOne<Account>()
            .WithMany()
            .HasForeignKey(snapshot => snapshot.AccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Product>()
            .WithMany()
            .HasForeignKey(snapshot => snapshot.ProductId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(snapshot => new
        {
            snapshot.ProductId,
            snapshot.WarehouseName,
            snapshot.CapturedAt,
        })
            .IsUnique()
            .HasDatabaseName("ux_stocks_snapshot_product_warehouse_captured");
        builder.HasIndex(snapshot => new { snapshot.AccountId, snapshot.CapturedAt })
            .HasDatabaseName("ix_stocks_snapshot_account_captured");
        builder.HasIndex(snapshot => snapshot.CapturedAt)
            .HasDatabaseName("ix_stocks_snapshot_captured_at");
    }
}

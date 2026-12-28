using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Catalog;

namespace MpAnalytics.Infrastructure.Persistence.Configurations;

public sealed class PriceSnapshotConfiguration : IEntityTypeConfiguration<PriceSnapshot>
{
    public void Configure(EntityTypeBuilder<PriceSnapshot> builder)
    {
        builder.ToTable("prices_snapshot");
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
        builder.Property(snapshot => snapshot.Price)
            .HasColumnName("price")
            .HasColumnType("numeric(18,2)")
            .IsRequired();
        builder.Property(snapshot => snapshot.DiscountPercent)
            .HasColumnName("discount_percent")
            .HasColumnType("numeric(8,2)")
            .IsRequired();
        builder.Property(snapshot => snapshot.FinalPrice)
            .HasColumnName("final_price")
            .HasColumnType("numeric(18,2)")
            .IsRequired();
        builder.Property(snapshot => snapshot.Currency)
            .HasColumnName("currency")
            .HasMaxLength(3)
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
        builder.HasIndex(snapshot => new { snapshot.ProductId, snapshot.CapturedAt })
            .IsUnique()
            .HasDatabaseName("ux_prices_snapshot_product_captured");
        builder.HasIndex(snapshot => new { snapshot.AccountId, snapshot.CapturedAt })
            .HasDatabaseName("ix_prices_snapshot_account_captured");
        builder.HasIndex(snapshot => snapshot.CapturedAt)
            .HasDatabaseName("ix_prices_snapshot_captured_at");
    }
}

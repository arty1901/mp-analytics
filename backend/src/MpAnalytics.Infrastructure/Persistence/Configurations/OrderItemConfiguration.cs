using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Catalog;
using MpAnalytics.Core.Orders;

namespace MpAnalytics.Infrastructure.Persistence.Configurations;

public sealed class OrderItemConfiguration : IEntityTypeConfiguration<OrderItem>
{
    public void Configure(EntityTypeBuilder<OrderItem> builder)
    {
        builder.ToTable("order_items");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();
        builder.Property(item => item.OrderId)
            .HasColumnName("order_id")
            .IsRequired();
        builder.Property(item => item.AccountId)
            .HasColumnName("account_id")
            .IsRequired();
        builder.Property(item => item.ExternalId)
            .HasColumnName("external_id")
            .HasMaxLength(64)
            .IsRequired();
        builder.Property(item => item.ProductId)
            .HasColumnName("product_id")
            .IsRequired();
        builder.Property(item => item.VendorCode)
            .HasColumnName("vendor_code")
            .HasMaxLength(128);
        builder.Property(item => item.Barcode)
            .HasColumnName("barcode")
            .HasMaxLength(64);
        builder.Property(item => item.Quantity)
            .HasColumnName("quantity")
            .HasDefaultValue(1)
            .IsRequired();
        builder.Property(item => item.OrderedAt)
            .HasColumnName("ordered_at")
            .HasColumnType("timestamptz")
            .IsRequired();
        builder.Property(item => item.LastChangeAt)
            .HasColumnName("last_change_at")
            .HasColumnType("timestamptz")
            .IsRequired();
        builder.Property(item => item.IsCanceled)
            .HasColumnName("is_canceled")
            .IsRequired();
        builder.Property(item => item.CanceledAt)
            .HasColumnName("canceled_at")
            .HasColumnType("timestamptz");
        builder.Property(item => item.TotalPrice)
            .HasColumnName("total_price")
            .HasColumnType("numeric(18,2)")
            .IsRequired();
        builder.Property(item => item.DiscountPercent)
            .HasColumnName("discount_percent")
            .HasColumnType("numeric(8,2)")
            .IsRequired();
        builder.Property(item => item.Spp)
            .HasColumnName("spp")
            .HasColumnType("numeric(8,2)")
            .IsRequired();
        builder.Property(item => item.FinishedPrice)
            .HasColumnName("finished_price")
            .HasColumnType("numeric(18,2)")
            .IsRequired();
        builder.Property(item => item.PriceWithDiscount)
            .HasColumnName("price_with_discount")
            .HasColumnType("numeric(18,2)")
            .IsRequired();
        builder.Property(item => item.OrderType)
            .HasColumnName("order_type")
            .HasMaxLength(64);
        builder.Property(item => item.Sticker)
            .HasColumnName("sticker")
            .HasMaxLength(128);
        builder.Property(item => item.WarehouseName)
            .HasColumnName("warehouse_name")
            .HasMaxLength(256);
        builder.Property(item => item.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .IsRequired();
        builder.Property(item => item.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.HasOne<Order>()
            .WithMany()
            .HasForeignKey(item => item.OrderId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Account>()
            .WithMany()
            .HasForeignKey(item => item.AccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Product>()
            .WithMany()
            .HasForeignKey(item => item.ProductId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(item => new { item.OrderId, item.ExternalId })
            .IsUnique()
            .HasDatabaseName("ux_order_items_order_external");
        builder.HasIndex(item => new { item.AccountId, item.ExternalId })
            .IsUnique()
            .HasDatabaseName("ux_order_items_account_external");
        builder.HasIndex(item => item.OrderedAt)
            .HasDatabaseName("ix_order_items_ordered_at");
    }
}

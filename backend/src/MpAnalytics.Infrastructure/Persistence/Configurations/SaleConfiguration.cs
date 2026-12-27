using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Catalog;
using MpAnalytics.Core.Sales;

namespace MpAnalytics.Infrastructure.Persistence.Configurations;

public sealed class SaleConfiguration : IEntityTypeConfiguration<Sale>
{
    public void Configure(EntityTypeBuilder<Sale> builder)
    {
        builder.ToTable("sales");
        builder.HasKey(sale => sale.Id);
        builder.Property(sale => sale.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();
        builder.Property(sale => sale.AccountId)
            .HasColumnName("account_id")
            .IsRequired();
        builder.Property(sale => sale.ExternalId)
            .HasColumnName("external_id")
            .HasMaxLength(64)
            .IsRequired();
        builder.Property(sale => sale.OrderNumber)
            .HasColumnName("order_number")
            .HasMaxLength(64);
        builder.Property(sale => sale.OrderItemExternalId)
            .HasColumnName("order_item_external_id")
            .HasMaxLength(64);
        builder.Property(sale => sale.ProductId)
            .HasColumnName("product_id")
            .IsRequired();
        builder.Property(sale => sale.VendorCode)
            .HasColumnName("vendor_code")
            .HasMaxLength(128);
        builder.Property(sale => sale.Barcode)
            .HasColumnName("barcode")
            .HasMaxLength(64);
        builder.Property(sale => sale.Quantity)
            .HasColumnName("quantity")
            .HasDefaultValue(1)
            .IsRequired();
        builder.Property(sale => sale.SoldAt)
            .HasColumnName("sold_at")
            .HasColumnType("timestamptz")
            .IsRequired();
        builder.Property(sale => sale.LastChangeAt)
            .HasColumnName("last_change_at")
            .HasColumnType("timestamptz")
            .IsRequired();
        builder.Property(sale => sale.TotalPrice)
            .HasColumnName("total_price")
            .HasColumnType("numeric(18,2)")
            .IsRequired();
        builder.Property(sale => sale.DiscountPercent)
            .HasColumnName("discount_percent")
            .HasColumnType("numeric(8,2)")
            .IsRequired();
        builder.Property(sale => sale.Spp)
            .HasColumnName("spp")
            .HasColumnType("numeric(8,2)")
            .IsRequired();
        builder.Property(sale => sale.FinishedPrice)
            .HasColumnName("finished_price")
            .HasColumnType("numeric(18,2)")
            .IsRequired();
        builder.Property(sale => sale.PriceWithDiscount)
            .HasColumnName("price_with_discount")
            .HasColumnType("numeric(18,2)")
            .IsRequired();
        builder.Property(sale => sale.ForPay)
            .HasColumnName("for_pay")
            .HasColumnType("numeric(18,2)")
            .IsRequired();
        builder.Property(sale => sale.IsStorno)
            .HasColumnName("is_storno")
            .IsRequired();
        builder.Property(sale => sale.OrderType)
            .HasColumnName("order_type")
            .HasMaxLength(64);
        builder.Property(sale => sale.Sticker)
            .HasColumnName("sticker")
            .HasMaxLength(128);
        builder.Property(sale => sale.WarehouseName)
            .HasColumnName("warehouse_name")
            .HasMaxLength(256);
        builder.Property(sale => sale.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .IsRequired();
        builder.Property(sale => sale.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.HasOne<Account>()
            .WithMany()
            .HasForeignKey(sale => sale.AccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Product>()
            .WithMany()
            .HasForeignKey(sale => sale.ProductId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(sale => new { sale.AccountId, sale.ExternalId })
            .IsUnique()
            .HasDatabaseName("ux_sales_account_external");
        builder.HasIndex(sale => new { sale.AccountId, sale.SoldAt })
            .HasDatabaseName("ix_sales_account_sold_at");
        builder.HasIndex(sale => sale.SoldAt)
            .HasDatabaseName("ix_sales_sold_at");
        builder.HasIndex(sale => new { sale.AccountId, sale.UpdatedAt })
            .HasDatabaseName("ix_sales_account_updated_at");
    }
}

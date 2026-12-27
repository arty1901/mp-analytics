using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Orders;

namespace MpAnalytics.Infrastructure.Persistence.Configurations;

public sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("orders");
        builder.HasKey(order => order.Id);
        builder.Property(order => order.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();
        builder.Property(order => order.AccountId)
            .HasColumnName("account_id")
            .IsRequired();
        builder.Property(order => order.ExternalId)
            .HasColumnName("external_id")
            .HasMaxLength(64)
            .IsRequired();
        builder.Property(order => order.OrderedAt)
            .HasColumnName("ordered_at")
            .HasColumnType("timestamptz")
            .IsRequired();
        builder.Property(order => order.LastChangeAt)
            .HasColumnName("last_change_at")
            .HasColumnType("timestamptz")
            .IsRequired();
        builder.Property(order => order.TotalPrice)
            .HasColumnName("total_price")
            .HasColumnType("numeric(18,2)")
            .IsRequired();
        builder.Property(order => order.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .IsRequired();
        builder.Property(order => order.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.HasOne<Account>()
            .WithMany()
            .HasForeignKey(order => order.AccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(order => new { order.AccountId, order.ExternalId })
            .IsUnique()
            .HasDatabaseName("ux_orders_account_external");
        builder.HasIndex(order => new { order.AccountId, order.UpdatedAt })
            .HasDatabaseName("ix_orders_account_updated_at");
    }
}

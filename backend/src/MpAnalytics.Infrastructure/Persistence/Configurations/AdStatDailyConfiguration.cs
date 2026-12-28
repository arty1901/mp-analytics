using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Ads;
using MpAnalytics.Core.Catalog;

namespace MpAnalytics.Infrastructure.Persistence.Configurations;

public sealed class AdStatDailyConfiguration : IEntityTypeConfiguration<AdStatDaily>
{
    public void Configure(EntityTypeBuilder<AdStatDaily> builder)
    {
        builder.ToTable("ad_stats_daily");
        builder.HasKey(stat => stat.Id);
        builder.Property(stat => stat.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();
        builder.Property(stat => stat.AccountId)
            .HasColumnName("account_id")
            .IsRequired();
        builder.Property(stat => stat.Marketplace)
            .HasColumnName("marketplace")
            .HasMaxLength(16)
            .HasConversion(
                marketplace => MarketplaceConverters.ToDb(marketplace),
                value => MarketplaceConverters.FromDb(value))
            .IsRequired();
        builder.Property(stat => stat.StatDate)
            .HasColumnName("stat_date")
            .HasColumnType("date")
            .IsRequired();
        builder.Property(stat => stat.CampaignExternalId)
            .HasColumnName("campaign_external_id")
            .HasMaxLength(AdStatDaily.MaxCampaignIdLength)
            .IsRequired();
        builder.Property(stat => stat.CampaignName)
            .HasColumnName("campaign_name")
            .HasMaxLength(AdStatDaily.MaxCampaignNameLength);
        builder.Property(stat => stat.ProductId)
            .HasColumnName("product_id");
        builder.Property(stat => stat.ProductExternalId)
            .HasColumnName("product_external_id")
            .HasMaxLength(AdStatDaily.MaxProductExternalIdLength)
            .IsRequired();
        builder.Property(stat => stat.Impressions)
            .HasColumnName("impressions")
            .IsRequired();
        builder.Property(stat => stat.Clicks)
            .HasColumnName("clicks")
            .IsRequired();
        builder.Property(stat => stat.Spend)
            .HasColumnName("spend")
            .HasColumnType("numeric(18,2)")
            .IsRequired();
        builder.Property(stat => stat.AttributedRevenue)
            .HasColumnName("attributed_revenue")
            .HasColumnType("numeric(18,2)")
            .IsRequired();
        builder.Property(stat => stat.Orders)
            .HasColumnName("orders")
            .IsRequired();
        builder.Property(stat => stat.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.HasOne<Account>()
            .WithMany()
            .HasForeignKey(stat => stat.AccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Product>()
            .WithMany()
            .HasForeignKey(stat => stat.ProductId)
            .OnDelete(DeleteBehavior.SetNull);
        builder.HasIndex(stat => new
        {
            stat.AccountId,
            stat.StatDate,
            stat.CampaignExternalId,
            stat.ProductExternalId,
        })
            .IsUnique()
            .HasDatabaseName("ux_ad_stats_daily_account_date_campaign_product");
        builder.HasIndex(stat => new { stat.AccountId, stat.StatDate })
            .HasDatabaseName("ix_ad_stats_daily_account_date");
        builder.HasIndex(stat => new { stat.StatDate, stat.Marketplace })
            .HasDatabaseName("ix_ad_stats_daily_date_marketplace");
        builder.HasIndex(stat => new { stat.AccountId, stat.UpdatedAt })
            .HasDatabaseName("ix_ad_stats_daily_account_updated_at");
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Alerts;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Catalog;
using MpAnalytics.Core.Costs;
using MpAnalytics.Core.Workspaces;

namespace MpAnalytics.Infrastructure.Persistence.Configurations;

public sealed class FunnelDailyConfiguration : IEntityTypeConfiguration<FunnelDaily>
{
    public void Configure(EntityTypeBuilder<FunnelDaily> builder)
    {
        builder.ToTable("funnel_daily");
        builder.HasKey(entity => entity.Id);
        builder.Property(entity => entity.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(entity => entity.AccountId).HasColumnName("account_id").IsRequired();
        ConfigureMarketplace(builder.Property(entity => entity.Marketplace));
        builder.Property(entity => entity.StatDate).HasColumnName("stat_date").HasColumnType("date").IsRequired();
        builder.Property(entity => entity.ProductId).HasColumnName("product_id");
        builder.Property(entity => entity.ProductExternalId)
            .HasColumnName("product_external_id").HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.VendorCode).HasColumnName("vendor_code").HasMaxLength(128);
        builder.Property(entity => entity.Title).HasColumnName("title").HasMaxLength(512);
        builder.Property(entity => entity.Category).HasColumnName("category").HasMaxLength(256);
        builder.Property(entity => entity.Views).HasColumnName("views").IsRequired();
        builder.Property(entity => entity.AddToCart).HasColumnName("add_to_cart").IsRequired();
        builder.Property(entity => entity.Orders).HasColumnName("orders").IsRequired();
        builder.Property(entity => entity.Buyouts).HasColumnName("buyouts").IsRequired();
        builder.Property(entity => entity.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamptz").IsRequired();
        builder.HasOne<Account>().WithMany().HasForeignKey(entity => entity.AccountId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Product>().WithMany().HasForeignKey(entity => entity.ProductId)
            .OnDelete(DeleteBehavior.SetNull);
        builder.HasIndex(entity => new { entity.AccountId, entity.StatDate, entity.ProductExternalId })
            .IsUnique().HasDatabaseName("ux_funnel_daily_account_date_product");
        builder.HasIndex(entity => new { entity.AccountId, entity.StatDate })
            .HasDatabaseName("ix_funnel_daily_account_date");
        builder.HasIndex(entity => new { entity.StatDate, entity.Marketplace })
            .HasDatabaseName("ix_funnel_daily_date_marketplace");
        builder.HasIndex(entity => new { entity.AccountId, entity.UpdatedAt })
            .HasDatabaseName("ix_funnel_daily_account_updated_at");
    }

    internal static void ConfigureMarketplace(PropertyBuilder<Marketplace> property)
        => property.HasColumnName("marketplace")
            .HasMaxLength(16)
            .HasConversion(
                marketplace => MarketplaceConverters.ToDb(marketplace),
                value => MarketplaceConverters.FromDb(value))
            .IsRequired();
}

public sealed class CustomerReviewConfiguration : IEntityTypeConfiguration<CustomerReview>
{
    public void Configure(EntityTypeBuilder<CustomerReview> builder)
    {
        builder.ToTable("reviews");
        builder.HasKey(entity => entity.Id);
        builder.Property(entity => entity.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(entity => entity.AccountId).HasColumnName("account_id").IsRequired();
        ConfigureMarketplace(builder, entity => entity.Marketplace);
        builder.Property(entity => entity.ExternalId).HasColumnName("external_id").HasMaxLength(128).IsRequired();
        builder.Property(entity => entity.ProductId).HasColumnName("product_id");
        builder.Property(entity => entity.ProductExternalId)
            .HasColumnName("product_external_id").HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.VendorCode).HasColumnName("vendor_code").HasMaxLength(128);
        builder.Property(entity => entity.Title).HasColumnName("title").HasMaxLength(512);
        builder.Property(entity => entity.Category).HasColumnName("category").HasMaxLength(256);
        builder.Property(entity => entity.Rating).HasColumnName("rating").IsRequired();
        builder.Property(entity => entity.Text).HasColumnName("text");
        builder.Property(entity => entity.CreatedAt).HasColumnName("created_at").HasColumnType("timestamptz").IsRequired();
        builder.Property(entity => entity.RespondedAt).HasColumnName("responded_at").HasColumnType("timestamptz");
        builder.Property(entity => entity.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamptz").IsRequired();
        builder.HasOne<Account>().WithMany().HasForeignKey(entity => entity.AccountId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Product>().WithMany().HasForeignKey(entity => entity.ProductId)
            .OnDelete(DeleteBehavior.SetNull);
        builder.HasIndex(entity => new { entity.AccountId, entity.Marketplace, entity.ExternalId })
            .IsUnique().HasDatabaseName("ux_reviews_account_marketplace_external");
        builder.HasIndex(entity => new { entity.AccountId, entity.CreatedAt })
            .HasDatabaseName("ix_reviews_account_created");
        builder.HasIndex(entity => new { entity.Marketplace, entity.CreatedAt })
            .HasDatabaseName("ix_reviews_marketplace_created");
        builder.HasIndex(entity => new { entity.AccountId, entity.ProductId })
            .HasDatabaseName("ix_reviews_account_product");
        builder.HasIndex(entity => new { entity.AccountId, entity.UpdatedAt })
            .HasDatabaseName("ix_reviews_account_updated_at");
    }

    private static void ConfigureMarketplace(
        EntityTypeBuilder<CustomerReview> builder,
        System.Linq.Expressions.Expression<Func<CustomerReview, Marketplace>> expression)
        => builder.Property(expression)
            .HasColumnName("marketplace")
            .HasMaxLength(16)
            .HasConversion(
                marketplace => MarketplaceConverters.ToDb(marketplace),
                value => MarketplaceConverters.FromDb(value))
            .IsRequired();
}

public sealed class CustomerQuestionConfiguration : IEntityTypeConfiguration<CustomerQuestion>
{
    public void Configure(EntityTypeBuilder<CustomerQuestion> builder)
    {
        builder.ToTable("questions");
        builder.HasKey(entity => entity.Id);
        builder.Property(entity => entity.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(entity => entity.AccountId).HasColumnName("account_id").IsRequired();
        ConfigureMarketplace(builder, entity => entity.Marketplace);
        builder.Property(entity => entity.ExternalId).HasColumnName("external_id").HasMaxLength(128).IsRequired();
        builder.Property(entity => entity.ProductId).HasColumnName("product_id");
        builder.Property(entity => entity.ProductExternalId)
            .HasColumnName("product_external_id").HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.VendorCode).HasColumnName("vendor_code").HasMaxLength(128);
        builder.Property(entity => entity.Title).HasColumnName("title").HasMaxLength(512);
        builder.Property(entity => entity.Category).HasColumnName("category").HasMaxLength(256);
        builder.Property(entity => entity.Text).HasColumnName("text");
        builder.Property(entity => entity.CreatedAt).HasColumnName("created_at").HasColumnType("timestamptz").IsRequired();
        builder.Property(entity => entity.AnsweredAt).HasColumnName("answered_at").HasColumnType("timestamptz");
        builder.Property(entity => entity.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamptz").IsRequired();
        builder.HasOne<Account>().WithMany().HasForeignKey(entity => entity.AccountId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Product>().WithMany().HasForeignKey(entity => entity.ProductId)
            .OnDelete(DeleteBehavior.SetNull);
        builder.HasIndex(entity => new { entity.AccountId, entity.Marketplace, entity.ExternalId })
            .IsUnique().HasDatabaseName("ux_questions_account_marketplace_external");
        builder.HasIndex(entity => new { entity.AccountId, entity.CreatedAt })
            .HasDatabaseName("ix_questions_account_created");
        builder.HasIndex(entity => new { entity.Marketplace, entity.CreatedAt })
            .HasDatabaseName("ix_questions_marketplace_created");
        builder.HasIndex(entity => new { entity.AccountId, entity.UpdatedAt })
            .HasDatabaseName("ix_questions_account_updated_at");
    }

    private static void ConfigureMarketplace(
        EntityTypeBuilder<CustomerQuestion> builder,
        System.Linq.Expressions.Expression<Func<CustomerQuestion, Marketplace>> expression)
        => builder.Property(expression)
            .HasColumnName("marketplace")
            .HasMaxLength(16)
            .HasConversion(
                marketplace => MarketplaceConverters.ToDb(marketplace),
                value => MarketplaceConverters.FromDb(value))
            .IsRequired();
}

public sealed class SearchQueryDailyConfiguration : IEntityTypeConfiguration<SearchQueryDaily>
{
    public void Configure(EntityTypeBuilder<SearchQueryDaily> builder)
    {
        builder.ToTable("search_query_daily");
        builder.HasKey(entity => entity.Id);
        builder.Property(entity => entity.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(entity => entity.AccountId).HasColumnName("account_id").IsRequired();
        builder.Property(entity => entity.Marketplace).HasColumnName("marketplace")
            .HasMaxLength(16)
            .HasConversion(
                marketplace => MarketplaceConverters.ToDb(marketplace),
                value => MarketplaceConverters.FromDb(value))
            .IsRequired();
        builder.Property(entity => entity.StatDate).HasColumnName("stat_date").HasColumnType("date").IsRequired();
        builder.Property(entity => entity.QueryText).HasColumnName("query_text").HasMaxLength(256).IsRequired();
        builder.Property(entity => entity.ProductId).HasColumnName("product_id");
        builder.Property(entity => entity.ProductExternalId)
            .HasColumnName("product_external_id").HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.VendorCode).HasColumnName("vendor_code").HasMaxLength(128);
        builder.Property(entity => entity.Title).HasColumnName("title").HasMaxLength(512);
        builder.Property(entity => entity.Category).HasColumnName("category").HasMaxLength(256);
        builder.Property(entity => entity.Position).HasColumnName("position");
        builder.Property(entity => entity.Impressions).HasColumnName("impressions").IsRequired();
        builder.Property(entity => entity.Clicks).HasColumnName("clicks").IsRequired();
        builder.Property(entity => entity.Orders).HasColumnName("orders").IsRequired();
        builder.Property(entity => entity.Revenue).HasColumnName("revenue").HasColumnType("numeric(18,2)").IsRequired();
        builder.Property(entity => entity.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamptz").IsRequired();
        builder.HasOne<Account>().WithMany().HasForeignKey(entity => entity.AccountId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Product>().WithMany().HasForeignKey(entity => entity.ProductId)
            .OnDelete(DeleteBehavior.SetNull);
        builder.HasIndex(entity => new
        {
            entity.AccountId,
            entity.StatDate,
            entity.QueryText,
            entity.ProductExternalId,
        }).IsUnique().HasDatabaseName("ux_search_query_daily_account_date_query_product");
        builder.HasIndex(entity => new { entity.AccountId, entity.StatDate })
            .HasDatabaseName("ix_search_query_daily_account_date");
        builder.HasIndex(entity => new { entity.StatDate, entity.Marketplace })
            .HasDatabaseName("ix_search_query_daily_date_marketplace");
        builder.HasIndex(entity => new { entity.AccountId, entity.ProductId })
            .HasDatabaseName("ix_search_query_daily_account_product");
        builder.HasIndex(entity => new { entity.AccountId, entity.UpdatedAt })
            .HasDatabaseName("ix_search_query_daily_account_updated_at");
    }
}

public sealed class FinanceOperationConfiguration : IEntityTypeConfiguration<FinanceOperation>
{
    public void Configure(EntityTypeBuilder<FinanceOperation> builder)
    {
        builder.ToTable("finance_operations");
        builder.HasKey(entity => entity.Id);
        builder.Property(entity => entity.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(entity => entity.AccountId).HasColumnName("account_id").IsRequired();
        builder.Property(entity => entity.Marketplace).HasColumnName("marketplace")
            .HasMaxLength(16)
            .HasConversion(
                marketplace => MarketplaceConverters.ToDb(marketplace),
                value => MarketplaceConverters.FromDb(value))
            .IsRequired();
        builder.Property(entity => entity.ExternalId).HasColumnName("external_id").HasMaxLength(128).IsRequired();
        builder.Property(entity => entity.OperationDate).HasColumnName("operation_date")
            .HasColumnType("timestamptz").IsRequired();
        builder.Property(entity => entity.OperationType).HasColumnName("operation_type")
            .HasMaxLength(32).IsRequired();
        builder.Property(entity => entity.OrderNumber).HasColumnName("order_number").HasMaxLength(64);
        builder.Property(entity => entity.ProductId).HasColumnName("product_id");
        builder.Property(entity => entity.ProductExternalId)
            .HasColumnName("product_external_id").HasMaxLength(64);
        builder.Property(entity => entity.VendorCode).HasColumnName("vendor_code").HasMaxLength(128);
        builder.Property(entity => entity.Title).HasColumnName("title").HasMaxLength(512);
        builder.Property(entity => entity.Category).HasColumnName("category").HasMaxLength(256);
        builder.Property(entity => entity.Amount).HasColumnName("amount").HasColumnType("numeric(18,2)").IsRequired();
        builder.Property(entity => entity.Description).HasColumnName("description").HasMaxLength(512);
        builder.Property(entity => entity.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamptz").IsRequired();
        builder.HasOne<Account>().WithMany().HasForeignKey(entity => entity.AccountId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Product>().WithMany().HasForeignKey(entity => entity.ProductId)
            .OnDelete(DeleteBehavior.SetNull);
        builder.HasIndex(entity => new { entity.AccountId, entity.ExternalId })
            .IsUnique().HasDatabaseName("ux_finance_operations_account_external");
        builder.HasIndex(entity => new { entity.AccountId, entity.OperationDate })
            .HasDatabaseName("ix_finance_operations_account_date");
        builder.HasIndex(entity => new { entity.OperationDate, entity.Marketplace })
            .HasDatabaseName("ix_finance_operations_date_marketplace");
        builder.HasIndex(entity => new { entity.AccountId, entity.OperationType })
            .HasDatabaseName("ix_finance_operations_account_type");
        builder.HasIndex(entity => new { entity.AccountId, entity.ProductId })
            .HasDatabaseName("ix_finance_operations_account_product");
        builder.HasIndex(entity => new { entity.AccountId, entity.UpdatedAt })
            .HasDatabaseName("ix_finance_operations_account_updated_at");
    }
}

public sealed class SupplyConfiguration : IEntityTypeConfiguration<Supply>
{
    public void Configure(EntityTypeBuilder<Supply> builder)
    {
        builder.ToTable("supplies");
        builder.HasKey(entity => entity.Id);
        builder.Property(entity => entity.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(entity => entity.AccountId).HasColumnName("account_id").IsRequired();
        builder.Property(entity => entity.Marketplace).HasColumnName("marketplace")
            .HasMaxLength(16)
            .HasConversion(
                marketplace => MarketplaceConverters.ToDb(marketplace),
                value => MarketplaceConverters.FromDb(value))
            .IsRequired();
        builder.Property(entity => entity.ExternalId).HasColumnName("external_id").HasMaxLength(128).IsRequired();
        builder.Property(entity => entity.Number).HasColumnName("number").HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.Status).HasColumnName("status").HasMaxLength(32).IsRequired();
        builder.Property(entity => entity.WarehouseName).HasColumnName("warehouse_name").HasMaxLength(256);
        builder.Property(entity => entity.PlannedAt).HasColumnName("planned_at").HasColumnType("timestamptz").IsRequired();
        builder.Property(entity => entity.ShippedAt).HasColumnName("shipped_at").HasColumnType("timestamptz");
        builder.Property(entity => entity.AcceptedAt).HasColumnName("accepted_at").HasColumnType("timestamptz");
        builder.Property(entity => entity.PlannedUnits).HasColumnName("planned_units").IsRequired();
        builder.Property(entity => entity.AcceptedUnits).HasColumnName("accepted_units").IsRequired();
        builder.Property(entity => entity.RejectedUnits).HasColumnName("rejected_units").IsRequired();
        builder.Property(entity => entity.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamptz").IsRequired();
        builder.HasOne<Account>().WithMany().HasForeignKey(entity => entity.AccountId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(entity => new { entity.AccountId, entity.ExternalId })
            .IsUnique().HasDatabaseName("ux_supplies_account_external");
        builder.HasIndex(entity => new { entity.AccountId, entity.PlannedAt })
            .HasDatabaseName("ix_supplies_account_planned");
        builder.HasIndex(entity => new { entity.PlannedAt, entity.Marketplace })
            .HasDatabaseName("ix_supplies_planned_marketplace");
        builder.HasIndex(entity => new { entity.AccountId, entity.Status })
            .HasDatabaseName("ix_supplies_account_status");
        builder.HasIndex(entity => new { entity.AccountId, entity.UpdatedAt })
            .HasDatabaseName("ix_supplies_account_updated_at");
    }
}

public sealed class CompetitorPriceConfiguration : IEntityTypeConfiguration<CompetitorPrice>
{
    public void Configure(EntityTypeBuilder<CompetitorPrice> builder)
    {
        builder.ToTable("competitor_prices");
        builder.HasKey(entity => entity.Id);
        builder.Property(entity => entity.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(entity => entity.AccountId).HasColumnName("account_id").IsRequired();
        builder.Property(entity => entity.Marketplace).HasColumnName("marketplace")
            .HasMaxLength(16)
            .HasConversion(
                marketplace => MarketplaceConverters.ToDb(marketplace),
                value => MarketplaceConverters.FromDb(value))
            .IsRequired();
        builder.Property(entity => entity.ObservedDate).HasColumnName("observed_date").HasColumnType("date").IsRequired();
        builder.Property(entity => entity.ProductId).HasColumnName("product_id");
        builder.Property(entity => entity.ProductExternalId)
            .HasColumnName("product_external_id").HasMaxLength(64).IsRequired();
        builder.Property(entity => entity.VendorCode).HasColumnName("vendor_code").HasMaxLength(128);
        builder.Property(entity => entity.Title).HasColumnName("title").HasMaxLength(512);
        builder.Property(entity => entity.Category).HasColumnName("category").HasMaxLength(256);
        builder.Property(entity => entity.CompetitorName)
            .HasColumnName("competitor_name").HasMaxLength(128).IsRequired();
        builder.Property(entity => entity.OwnPrice)
            .HasColumnName("own_price").HasColumnType("numeric(18,2)").IsRequired();
        builder.Property(entity => entity.CompetitorPriceValue)
            .HasColumnName("competitor_price").HasColumnType("numeric(18,2)").IsRequired();
        builder.Property(entity => entity.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamptz").IsRequired();
        builder.HasOne<Account>().WithMany().HasForeignKey(entity => entity.AccountId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Product>().WithMany().HasForeignKey(entity => entity.ProductId)
            .OnDelete(DeleteBehavior.SetNull);
        builder.HasIndex(entity => new
        {
            entity.AccountId,
            entity.ObservedDate,
            entity.ProductExternalId,
            entity.CompetitorName,
        }).IsUnique().HasDatabaseName("ux_competitor_prices_account_date_product_competitor");
        builder.HasIndex(entity => new { entity.AccountId, entity.ObservedDate })
            .HasDatabaseName("ix_competitor_prices_account_date");
        builder.HasIndex(entity => new { entity.ObservedDate, entity.Marketplace })
            .HasDatabaseName("ix_competitor_prices_date_marketplace");
        builder.HasIndex(entity => new { entity.AccountId, entity.ProductId })
            .HasDatabaseName("ix_competitor_prices_account_product");
        builder.HasIndex(entity => new { entity.AccountId, entity.UpdatedAt })
            .HasDatabaseName("ix_competitor_prices_account_updated_at");
    }
}

public sealed class AlertRuleConfiguration : IEntityTypeConfiguration<AlertRule>
{
    public void Configure(EntityTypeBuilder<AlertRule> builder)
    {
        builder.ToTable("alert_rules");
        builder.HasKey(entity => entity.Id);
        builder.Property(entity => entity.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(entity => entity.WorkspaceId).HasColumnName("workspace_id").IsRequired();
        builder.Property(entity => entity.Type).HasColumnName("type").HasMaxLength(32).IsRequired();
        builder.Property(entity => entity.Name).HasColumnName("name")
            .HasMaxLength(AlertRule.MaxNameLength).IsRequired();
        builder.Property(entity => entity.Marketplace).HasColumnName("marketplace")
            .HasMaxLength(16)
            .HasConversion(
                marketplace => ReportConverters.MarketplaceToDb(marketplace),
                value => ReportConverters.MarketplaceFromDb(value));
        builder.Property(entity => entity.IsEnabled).HasColumnName("is_enabled").IsRequired();
        builder.Property(entity => entity.Threshold).HasColumnName("threshold")
            .HasColumnType("numeric(18,2)").IsRequired();
        builder.Property(entity => entity.WindowDays).HasColumnName("window_days").IsRequired();
        builder.Property(entity => entity.CooldownMinutes).HasColumnName("cooldown_minutes").IsRequired();
        builder.Property(entity => entity.ChatId).HasColumnName("chat_id");
        builder.Property(entity => entity.CreatedBy).HasColumnName("created_by");
        builder.Property(entity => entity.CreatedAt).HasColumnName("created_at").HasColumnType("timestamptz").IsRequired();
        builder.Property(entity => entity.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamptz").IsRequired();
        builder.Property(entity => entity.LastTriggeredAt).HasColumnName("last_triggered_at").HasColumnType("timestamptz");
        builder.HasOne<Workspace>()
    .WithMany()
    .HasForeignKey(entity => entity.WorkspaceId)
    .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(entity => new { entity.WorkspaceId, entity.IsEnabled, entity.Type })
                    .HasDatabaseName("ix_alert_rules_workspace_enabled_type");
    }
}

public sealed class AlertEventConfiguration : IEntityTypeConfiguration<AlertEvent>
{
    public void Configure(EntityTypeBuilder<AlertEvent> builder)
    {
        builder.ToTable("alerts");
        builder.HasKey(entity => entity.Id);
        builder.Property(entity => entity.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(entity => entity.WorkspaceId).HasColumnName("workspace_id").IsRequired();
        builder.Property(entity => entity.RuleId).HasColumnName("rule_id");
        builder.Property(entity => entity.Type).HasColumnName("type").HasMaxLength(32).IsRequired();
        builder.Property(entity => entity.Severity).HasColumnName("severity").HasMaxLength(16).IsRequired();
        builder.Property(entity => entity.Marketplace).HasColumnName("marketplace")
            .HasMaxLength(16)
            .HasConversion(
                marketplace => ReportConverters.MarketplaceToDb(marketplace),
                value => ReportConverters.MarketplaceFromDb(value));
        builder.Property(entity => entity.Title).HasColumnName("title")
            .HasMaxLength(AlertEvent.MaxTitleLength).IsRequired();
        builder.Property(entity => entity.Message).HasColumnName("message").HasColumnType("text").IsRequired();
        builder.Property(entity => entity.TriggerValue).HasColumnName("trigger_value").HasColumnType("numeric(18,2)");
        builder.Property(entity => entity.ThresholdValue).HasColumnName("threshold_value").HasColumnType("numeric(18,2)");
        builder.Property(entity => entity.EntityKey).HasColumnName("entity_key")
            .HasMaxLength(AlertEvent.MaxEntityKeyLength);
        builder.Property(entity => entity.TriggeredAt).HasColumnName("triggered_at")
            .HasColumnType("timestamptz").IsRequired();
        builder.Property(entity => entity.DeliveredAt).HasColumnName("delivered_at").HasColumnType("timestamptz");
        builder.Property(entity => entity.DeliveryError).HasColumnName("delivery_error")
            .HasMaxLength(AlertEvent.MaxDeliveryErrorLength);
        builder.HasOne<Workspace>()
    .WithMany()
    .HasForeignKey(entity => entity.WorkspaceId)
    .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<AlertRule>().WithMany().HasForeignKey(entity => entity.RuleId)
                    .OnDelete(DeleteBehavior.SetNull);
        builder.HasIndex(entity => new { entity.WorkspaceId, entity.TriggeredAt })
            .HasDatabaseName("ix_alerts_workspace_triggered_at");
        builder.HasIndex(entity => new { entity.WorkspaceId, entity.RuleId, entity.TriggeredAt })
            .HasDatabaseName("ix_alerts_workspace_rule_triggered");
        builder.HasIndex(entity => new { entity.WorkspaceId, entity.Type, entity.TriggeredAt })
            .HasDatabaseName("ix_alerts_workspace_type_triggered");
    }
}

public sealed class CostImportConfiguration : IEntityTypeConfiguration<CostImport>
{
    public void Configure(EntityTypeBuilder<CostImport> builder)
    {
        builder.ToTable("cost_imports");
        builder.HasKey(entity => entity.Id);
        builder.Property(entity => entity.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(entity => entity.WorkspaceId).HasColumnName("workspace_id").IsRequired();
        builder.Property(entity => entity.FileName).HasColumnName("file_name")
            .HasMaxLength(CostImport.MaxFileNameLength).IsRequired();
        builder.Property(entity => entity.Format).HasColumnName("format").HasMaxLength(16).IsRequired();
        builder.Property(entity => entity.ImportedBy).HasColumnName("imported_by");
        builder.Property(entity => entity.TotalRows).HasColumnName("total_rows").IsRequired();
        builder.Property(entity => entity.CreatedCount).HasColumnName("created_count").IsRequired();
        builder.Property(entity => entity.UpdatedCount).HasColumnName("updated_count").IsRequired();
        builder.Property(entity => entity.FailedCount).HasColumnName("failed_count").IsRequired();
        builder.Property(entity => entity.ErrorsJson).HasColumnName("errors_json").HasColumnType("jsonb");
        builder.Property(entity => entity.CreatedAt).HasColumnName("created_at").HasColumnType("timestamptz").IsRequired();
        builder.HasOne<Workspace>()
    .WithMany()
    .HasForeignKey(entity => entity.WorkspaceId)
    .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(entity => new { entity.WorkspaceId, entity.CreatedAt })
                    .HasDatabaseName("ix_cost_imports_workspace_created_at");
    }
}

using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Sync;

namespace MpAnalytics.Infrastructure.Persistence.Configurations;

public sealed class SyncRunConfiguration : IEntityTypeConfiguration<SyncRun>
{
    private static readonly JsonSerializerOptions IssuesJsonOptions = new(JsonSerializerDefaults.Web);

    public void Configure(EntityTypeBuilder<SyncRun> builder)
    {
        builder.ToTable("sync_runs");
        builder.HasKey(run => run.Id);
        builder.Property(run => run.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();
        builder.Property(run => run.AccountId)
            .HasColumnName("account_id")
            .IsRequired();
        builder.Property(run => run.Type)
            .HasColumnName("type")
            .HasMaxLength(32)
            .HasConversion(
                type => SyncRunConverters.ToDb(type),
                value => SyncRunConverters.TypeFromDb(value))
            .IsRequired();
        builder.Property(run => run.Blocks)
            .HasColumnName("blocks")
            .HasColumnType("text[]")
            .HasDefaultValueSql("'{}'::text[]")
            .IsRequired();
        builder.Property(run => run.Issues)
            .HasColumnName("issues")
            .HasColumnType("jsonb")
            .HasDefaultValueSql("'[]'::jsonb")
            .HasConversion(
                issues => JsonSerializer.Serialize(issues, IssuesJsonOptions),
                json => JsonSerializer.Deserialize<List<SyncIssue>>(json, IssuesJsonOptions) ?? new List<SyncIssue>())
            .Metadata.SetValueComparer(new ValueComparer<List<SyncIssue>>(
                (left, right) => left != null && right != null && left.SequenceEqual(right),
                issues => issues.Aggregate(0, (hash, issue) => HashCode.Combine(hash, issue.GetHashCode())),
                issues => issues.ToList()));
        builder.Property(run => run.Trigger)
            .HasColumnName("trigger")
            .HasMaxLength(16)
            .HasConversion(
                trigger => SyncRunConverters.ToDb(trigger),
                value => SyncRunConverters.TriggerFromDb(value))
            .IsRequired();
        builder.Property(run => run.Status)
            .HasColumnName("status")
            .HasMaxLength(16)
            .HasConversion(
                status => SyncRunConverters.ToDb(status),
                value => SyncRunConverters.StatusFromDb(value))
            .IsRequired();
        builder.Property(run => run.StartedAt)
            .HasColumnName("started_at")
            .HasColumnType("timestamptz")
            .IsRequired();
        builder.Property(run => run.FinishedAt)
            .HasColumnName("finished_at")
            .HasColumnType("timestamptz");
        builder.Property(run => run.ErrorMessage)
            .HasColumnName("error_message")
            .HasColumnType("text");
        builder.Property(run => run.ProductsSynced)
            .HasColumnName("products_synced")
            .HasDefaultValue(0)
            .IsRequired();
        builder.Property(run => run.PricesSynced)
            .HasColumnName("prices_synced")
            .HasDefaultValue(0)
            .IsRequired();
        builder.Property(run => run.StocksSynced)
            .HasColumnName("stocks_synced")
            .HasDefaultValue(0)
            .IsRequired();
        builder.Property(run => run.OrdersSynced)
            .HasColumnName("orders_synced")
            .HasDefaultValue(0)
            .IsRequired();
        builder.Property(run => run.SalesSynced)
            .HasColumnName("sales_synced")
            .HasDefaultValue(0)
            .IsRequired();
        builder.Property(run => run.AdsSynced)
            .HasColumnName("ads_synced")
            .HasDefaultValue(0)
            .IsRequired();
        AddCount(run => run.FunnelSynced, "funnel_synced");
        AddCount(run => run.ReviewsSynced, "reviews_synced");
        AddCount(run => run.QuestionsSynced, "questions_synced");
        AddCount(run => run.SearchQueriesSynced, "search_queries_synced");
        AddCount(run => run.FinanceOperationsSynced, "finance_operations_synced");
        AddCount(run => run.SuppliesSynced, "supplies_synced");
        AddCount(run => run.CompetitorPricesSynced, "competitor_prices_synced");

        builder.HasOne<Account>()
            .WithMany()
            .HasForeignKey(run => run.AccountId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(run => run.AccountId)
            .IsUnique()
            .HasFilter("status = 'running'")
            .HasDatabaseName("ux_sync_runs_running_account");
        builder.HasIndex(run => new { run.AccountId, run.StartedAt })
            .HasDatabaseName("ix_sync_runs_account_started_at");
        builder.HasIndex(run => new { run.AccountId, run.Status, run.Type, run.FinishedAt })
            .HasDatabaseName("ix_sync_runs_account_status_type_finished_at");
        builder.Ignore(run => run.Counts);

        void AddCount(
            System.Linq.Expressions.Expression<Func<SyncRun, int>> property,
            string columnName)
            => builder.Property(property)
                .HasColumnName(columnName)
                .HasDefaultValue(0)
                .IsRequired();
    }
}

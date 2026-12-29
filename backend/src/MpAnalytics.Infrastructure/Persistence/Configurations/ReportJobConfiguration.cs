using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MpAnalytics.Core.Reports;
using MpAnalytics.Core.Workspaces;

namespace MpAnalytics.Infrastructure.Persistence.Configurations;

public sealed class ReportJobConfiguration : IEntityTypeConfiguration<ReportJob>
{
    public void Configure(EntityTypeBuilder<ReportJob> builder)
    {
        builder.ToTable("report_jobs");
        builder.HasKey(job => job.Id);
        builder.Property(job => job.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();
        builder.Property(job => job.WorkspaceId)
            .HasColumnName("workspace_id")
            .IsRequired();
        builder.Property(job => job.Type)
            .HasColumnName("type")
            .HasMaxLength(ReportJob.MaxTypeLength)
            .IsRequired();
        builder.Property(job => job.Marketplace)
            .HasColumnName("marketplace")
            .HasMaxLength(16)
            .HasConversion(
                marketplace => ReportConverters.MarketplaceToDb(marketplace),
                value => ReportConverters.MarketplaceFromDb(value));
        builder.Property(job => job.PeriodFrom)
            .HasColumnName("period_from")
            .HasColumnType("date")
            .IsRequired();
        builder.Property(job => job.PeriodTo)
            .HasColumnName("period_to")
            .HasColumnType("date")
            .IsRequired();
        builder.Property(job => job.Category)
            .HasColumnName("category")
            .HasMaxLength(ReportJob.MaxCategoryLength);
        builder.Property(job => job.Sku)
            .HasColumnName("sku")
            .HasMaxLength(ReportJob.MaxSkuLength);
        builder.Property(job => job.Warehouse)
            .HasColumnName("warehouse")
            .HasMaxLength(ReportJob.MaxWarehouseLength);
        builder.Property(job => job.Campaign)
            .HasColumnName("campaign")
            .HasMaxLength(ReportJob.MaxCampaignLength);
        builder.Property(job => job.Status)
            .HasColumnName("status")
            .HasMaxLength(16)
            .HasConversion(
                status => ReportConverters.StatusToDb(status),
                value => ReportConverters.StatusFromDb(value))
            .IsRequired();
        builder.Property(job => job.ObjectKey)
            .HasColumnName("object_key")
            .HasColumnType("text");
        builder.Property(job => job.FileName)
            .HasColumnName("file_name")
            .HasColumnType("text");
        builder.Property(job => job.SizeBytes)
            .HasColumnName("size_bytes");
        builder.Property(job => job.Error)
            .HasColumnName("error")
            .HasColumnType("text");
        builder.Property(job => job.RequestedBy)
            .HasColumnName("requested_by");
        builder.Property(job => job.NotifyChatId)
            .HasColumnName("notify_chat_id");
        builder.Property(job => job.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .IsRequired();
        builder.Property(job => job.StartedAt)
            .HasColumnName("started_at")
            .HasColumnType("timestamptz");
        builder.Property(job => job.CompletedAt)
            .HasColumnName("completed_at")
            .HasColumnType("timestamptz");
        builder.Property(job => job.ExpiresAt)
            .HasColumnName("expires_at")
            .HasColumnType("timestamptz");
        builder.Property(job => job.DeliveredAt)
            .HasColumnName("delivered_at")
            .HasColumnType("timestamptz");
        builder.Property(job => job.DeliveryError)
            .HasColumnName("delivery_error")
            .HasColumnType("text");

        builder.HasOne<Workspace>()
    .WithMany()
    .HasForeignKey(job => job.WorkspaceId)
    .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(job => new { job.WorkspaceId, job.CreatedAt })
                    .HasDatabaseName("ix_report_jobs_workspace_created_at");
        builder.HasIndex(job => new { job.WorkspaceId, job.Status, job.ExpiresAt })
            .HasDatabaseName("ix_report_jobs_workspace_status_expires_at");
    }
}

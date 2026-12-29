using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MpAnalytics.Core.Ai;
using MpAnalytics.Core.Workspaces;

namespace MpAnalytics.Infrastructure.Persistence.Configurations;

public sealed class AiUsageRecordConfiguration : IEntityTypeConfiguration<AiUsageRecord>
{
    public void Configure(EntityTypeBuilder<AiUsageRecord> builder)
    {
        builder.ToTable("ai_usage");
        builder.HasKey(usage => usage.Id);
        builder.Property(usage => usage.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();
        builder.Property(usage => usage.WorkspaceId)
            .HasColumnName("workspace_id")
            .IsRequired();
        builder.Property(usage => usage.UserId)
            .HasColumnName("user_id")
            .IsRequired();
        builder.Property(usage => usage.UsageDate)
            .HasColumnName("usage_date")
            .HasColumnType("date")
            .IsRequired();
        builder.Property(usage => usage.QuestionCount)
            .HasColumnName("question_count")
            .IsRequired();
        builder.Property(usage => usage.PromptTokens)
            .HasColumnName("prompt_tokens")
            .IsRequired();
        builder.Property(usage => usage.CompletionTokens)
            .HasColumnName("completion_tokens")
            .IsRequired();
        builder.Property(usage => usage.TotalTokens)
            .HasColumnName("total_tokens")
            .IsRequired();
        builder.Property(usage => usage.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.HasOne<Workspace>()
    .WithMany()
    .HasForeignKey(usage => usage.WorkspaceId)
    .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(usage => new { usage.WorkspaceId, usage.UserId, usage.UsageDate })
                    .IsUnique()
                    .HasDatabaseName("ux_ai_usage_workspace_user_date");
    }
}

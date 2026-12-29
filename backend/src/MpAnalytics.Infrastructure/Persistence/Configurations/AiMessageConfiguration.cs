using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MpAnalytics.Core.Ai;
using MpAnalytics.Core.Workspaces;

namespace MpAnalytics.Infrastructure.Persistence.Configurations;

public sealed class AiMessageConfiguration : IEntityTypeConfiguration<AiMessage>
{
    public void Configure(EntityTypeBuilder<AiMessage> builder)
    {
        builder.ToTable("ai_messages");
        builder.HasKey(message => message.Id);
        builder.Property(message => message.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();
        builder.Property(message => message.WorkspaceId)
            .HasColumnName("workspace_id")
            .IsRequired();
        builder.Property(message => message.UserId)
            .HasColumnName("user_id");
        builder.Property(message => message.Question)
            .HasColumnName("question")
            .HasColumnType("text")
            .IsRequired();
        builder.Property(message => message.Context)
            .HasColumnName("context")
            .HasMaxLength(AiMessage.MaxContextLength);
        builder.Property(message => message.Answer)
            .HasColumnName("answer")
            .HasColumnType("text")
            .IsRequired();
        builder.Property(message => message.Tools)
            .HasColumnName("tools")
            .HasMaxLength(AiMessage.MaxToolsLength)
            .IsRequired();
        builder.Property(message => message.Model)
            .HasColumnName("model")
            .HasMaxLength(AiMessage.MaxModelLength)
            .IsRequired();
        builder.Property(message => message.PromptTokens)
            .HasColumnName("prompt_tokens")
            .IsRequired();
        builder.Property(message => message.CompletionTokens)
            .HasColumnName("completion_tokens")
            .IsRequired();
        builder.Property(message => message.TotalTokens)
            .HasColumnName("total_tokens")
            .IsRequired();
        builder.Property(message => message.Cached)
            .HasColumnName("cached")
            .IsRequired();
        builder.Property(message => message.Fallback)
            .HasColumnName("fallback")
            .IsRequired();
        builder.Property(message => message.DurationMs)
            .HasColumnName("duration_ms")
            .IsRequired();
        builder.Property(message => message.PeriodFrom)
            .HasColumnName("period_from")
            .HasColumnType("date")
            .IsRequired();
        builder.Property(message => message.PeriodTo)
            .HasColumnName("period_to")
            .HasColumnType("date")
            .IsRequired();
        builder.Property(message => message.Marketplace)
            .HasColumnName("marketplace")
            .HasMaxLength(16)
            .HasConversion(
                marketplace => ReportConverters.MarketplaceToDb(marketplace),
                value => ReportConverters.MarketplaceFromDb(value));
        builder.Property(message => message.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.HasOne<Workspace>()
    .WithMany()
    .HasForeignKey(message => message.WorkspaceId)
    .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(message => new { message.WorkspaceId, message.UserId, message.CreatedAt })
                    .HasDatabaseName("ix_ai_messages_workspace_user_created_at");
        builder.HasIndex(message => new { message.WorkspaceId, message.CreatedAt })
            .HasDatabaseName("ix_ai_messages_workspace_created_at");
    }
}

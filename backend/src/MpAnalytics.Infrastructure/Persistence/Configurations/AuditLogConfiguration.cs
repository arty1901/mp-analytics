using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MpAnalytics.Core.Audit;

namespace MpAnalytics.Infrastructure.Persistence.Configurations;

public sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLogEntry>
{
    public void Configure(EntityTypeBuilder<AuditLogEntry> builder)
    {
        builder.ToTable("audit_log");
        builder.HasKey(entry => entry.Id);
        builder.Property(entry => entry.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();
        builder.Property(entry => entry.WorkspaceId)
            .HasColumnName("workspace_id");
        builder.Property(entry => entry.WorkspaceName)
            .HasColumnName("workspace_name")
            .HasMaxLength(AuditLogEntry.WorkspaceNameMaxLength);
        builder.Property(entry => entry.ActorUserId)
            .HasColumnName("actor_user_id");
        builder.Property(entry => entry.Action)
            .HasColumnName("action")
            .HasMaxLength(AuditLogEntry.ActionMaxLength)
            .IsRequired();
        builder.Property(entry => entry.EntityType)
            .HasColumnName("entity_type")
            .HasMaxLength(AuditLogEntry.EntityTypeMaxLength);
        builder.Property(entry => entry.EntityId)
            .HasColumnName("entity_id")
            .HasMaxLength(AuditLogEntry.EntityIdMaxLength);
        builder.Property(entry => entry.Details)
            .HasColumnName("details")
            .HasMaxLength(AuditLogEntry.DetailsMaxLength);
        builder.Property(entry => entry.CorrelationId)
            .HasColumnName("correlation_id")
            .HasMaxLength(AuditLogEntry.CorrelationIdMaxLength);
        builder.Property(entry => entry.OccurredAt)
            .HasColumnName("occurred_at")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.HasIndex(entry => entry.OccurredAt)
            .HasDatabaseName("ix_audit_log_occurred_at");
        builder.HasIndex(entry => entry.ActorUserId)
            .HasDatabaseName("ix_audit_log_actor_user_id");
        builder.HasIndex(entry => new { entry.WorkspaceId, entry.OccurredAt })
            .HasDatabaseName("ix_audit_log_workspace_occurred_at");
    }
}

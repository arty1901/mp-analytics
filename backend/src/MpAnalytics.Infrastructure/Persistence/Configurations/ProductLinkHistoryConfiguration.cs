using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MpAnalytics.Core.Catalog;
using MpAnalytics.Core.Workspaces;

namespace MpAnalytics.Infrastructure.Persistence.Configurations;

public sealed class ProductLinkHistoryConfiguration : IEntityTypeConfiguration<ProductLinkHistory>
{
    public void Configure(EntityTypeBuilder<ProductLinkHistory> builder)
    {
        builder.ToTable("product_link_history");
        builder.HasKey(history => history.Id);
        builder.Property(history => history.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();
        builder.Property(history => history.WorkspaceId)
            .HasColumnName("workspace_id")
            .IsRequired();
        builder.Property(history => history.LinkId)
            .HasColumnName("link_id")
            .IsRequired();
        builder.Property(history => history.Action)
            .HasColumnName("action")
            .HasMaxLength(16)
            .HasConversion(
                action => CatalogConverters.ToDb(action),
                value => CatalogConverters.ActionFromDb(value))
            .IsRequired();
        builder.Property(history => history.MatchRule)
            .HasColumnName("match_rule")
            .HasMaxLength(16)
            .HasConversion(
                rule => CatalogConverters.ToDb(rule),
                value => CatalogConverters.RuleFromDb(value))
            .IsRequired();
        builder.Property(history => history.ActorUserId)
            .HasColumnName("actor_user_id");
        builder.Property(history => history.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.HasOne<ProductLink>()
            .WithMany()
            .HasForeignKey(history => history.LinkId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Workspace>()
    .WithMany()
    .HasForeignKey(history => history.WorkspaceId)
    .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(history => new { history.WorkspaceId, history.LinkId, history.CreatedAt })
                    .HasDatabaseName("ix_product_link_history_workspace_link_created");
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MpAnalytics.Core.Costs;
using MpAnalytics.Core.Workspaces;

namespace MpAnalytics.Infrastructure.Persistence.Configurations;

public sealed class CostHistoryConfiguration : IEntityTypeConfiguration<CostHistory>
{
    public void Configure(EntityTypeBuilder<CostHistory> builder)
    {
        builder.ToTable("cost_history");
        builder.HasKey(cost => cost.Id);
        builder.Property(cost => cost.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();
        builder.Property(cost => cost.WorkspaceId)
            .HasColumnName("workspace_id")
            .IsRequired();
        builder.Property(cost => cost.Sku)
            .HasColumnName("sku")
            .HasMaxLength(CostHistory.MaxSkuLength)
            .IsRequired();
        builder.Property(cost => cost.Cost)
            .HasColumnName("cost")
            .HasColumnType("numeric(18,2)")
            .IsRequired();
        builder.Property(cost => cost.PackagingCost)
            .HasColumnName("packaging_cost")
            .HasColumnType("numeric(18,2)")
            .IsRequired();
        builder.Property(cost => cost.OtherCosts)
            .HasColumnName("other_costs")
            .HasColumnType("numeric(18,2)")
            .IsRequired();
        builder.Property(cost => cost.EffectiveFrom)
            .HasColumnName("effective_from")
            .HasColumnType("date")
            .IsRequired();
        builder.Property(cost => cost.Note)
            .HasColumnName("note")
            .HasColumnType("text");
        builder.Property(cost => cost.CreatedBy)
            .HasColumnName("created_by");
        builder.Property(cost => cost.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .IsRequired();
        builder.Property(cost => cost.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnType("timestamptz");

        builder.HasIndex(cost => new { cost.WorkspaceId, cost.Sku, cost.EffectiveFrom })
            .IsUnique()
            .HasDatabaseName("ux_cost_history_workspace_sku_effective");
        builder.HasOne<Workspace>()
    .WithMany()
    .HasForeignKey(cost => cost.WorkspaceId)
    .OnDelete(DeleteBehavior.Cascade);
        builder.Ignore(cost => cost.TotalUnitCost);
    }
}

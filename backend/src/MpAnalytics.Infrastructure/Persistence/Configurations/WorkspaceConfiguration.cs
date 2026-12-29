using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MpAnalytics.Core.Auth;
using MpAnalytics.Core.Workspaces;

namespace MpAnalytics.Infrastructure.Persistence.Configurations;

public sealed class WorkspaceConfiguration : IEntityTypeConfiguration<Workspace>
{
    public void Configure(EntityTypeBuilder<Workspace> builder)
    {
        builder.ToTable("workspaces");
        builder.HasKey(workspace => workspace.Id);
        builder.Property(workspace => workspace.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();
        builder.Property(workspace => workspace.Name)
            .HasColumnName("name")
            .HasMaxLength(Workspace.MaxNameLength)
            .IsRequired();
        builder.Property(workspace => workspace.CreatedBy)
            .HasColumnName("created_by");
        builder.Property(workspace => workspace.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .IsRequired();
        builder.Property(workspace => workspace.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnType("timestamptz")
            .IsRequired();
        builder.Property(workspace => workspace.DeletedAt)
            .HasColumnName("deleted_at")
            .HasColumnType("timestamptz");
        builder.HasOne<AllowedUser>()
            .WithMany()
            .HasForeignKey(workspace => workspace.CreatedBy)
            .OnDelete(DeleteBehavior.SetNull);
        builder.HasIndex(workspace => workspace.DeletedAt)
            .HasDatabaseName("ix_workspaces_deleted_at");
        builder.Ignore(workspace => workspace.IsDeleted);
    }
}

public sealed class WorkspaceMemberConfiguration : IEntityTypeConfiguration<WorkspaceMember>
{
    public void Configure(EntityTypeBuilder<WorkspaceMember> builder)
    {
        builder.ToTable("workspace_members", table =>
            table.HasCheckConstraint(
                "ck_workspace_members_role",
                "role IN ('viewer', 'editor', 'admin', 'owner')"));
        builder.HasKey(member => new { member.WorkspaceId, member.UserId });
        builder.Property(member => member.WorkspaceId)
            .HasColumnName("workspace_id");
        builder.Property(member => member.UserId)
            .HasColumnName("user_id");
        builder.Property(member => member.Role)
            .HasColumnName("role")
            .HasMaxLength(16)
            .HasConversion(
                role => WorkspaceRoles.ToDbString(role),
                value => WorkspaceRoles.ParseDbString(value))
            .IsRequired();
        builder.Property(member => member.CreatedBy)
            .HasColumnName("created_by");
        builder.Property(member => member.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .IsRequired();
        builder.Property(member => member.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnType("timestamptz")
            .IsRequired();
        builder.HasOne<Workspace>()
            .WithMany()
            .HasForeignKey(member => member.WorkspaceId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<AllowedUser>()
            .WithMany()
            .HasForeignKey(member => member.UserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<AllowedUser>()
            .WithMany()
            .HasForeignKey(member => member.CreatedBy)
            .OnDelete(DeleteBehavior.SetNull);
        builder.HasIndex(member => member.UserId)
            .HasDatabaseName("ix_workspace_members_user_id");
    }
}

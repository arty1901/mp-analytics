using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MpAnalytics.Core.Auth;

namespace MpAnalytics.Infrastructure.Persistence.Configurations;

public sealed class AllowedUserConfiguration : IEntityTypeConfiguration<AllowedUser>
{
    public void Configure(EntityTypeBuilder<AllowedUser> builder)
    {
        builder.ToTable("allowed_users");
        builder.HasKey(user => user.Id);
        builder.Property(user => user.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();
        builder.Property(user => user.Username)
            .HasColumnName("username")
            .HasMaxLength(64)
            .IsRequired();
        builder.Property(user => user.TelegramUserId)
            .HasColumnName("telegram_user_id")
            .IsConcurrencyToken();
        builder.Property(user => user.IsActive)
            .HasColumnName("is_active")
            .IsRequired();
        builder.Property(user => user.TokenVersion)
            .HasColumnName("token_version")
            .HasDefaultValue(1)
            .IsRequired();
        builder.Property(user => user.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .IsRequired();
        builder.Property(user => user.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnType("timestamptz")
            .IsRequired();
        builder.HasIndex(user => user.Username)
            .IsUnique()
            .HasDatabaseName("ux_allowed_users_username");
        builder.HasIndex(user => user.TelegramUserId)
            .IsUnique()
            .HasDatabaseName("ux_allowed_users_telegram_user_id");
    }
}

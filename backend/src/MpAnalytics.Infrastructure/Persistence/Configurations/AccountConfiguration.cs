using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Workspaces;

namespace MpAnalytics.Infrastructure.Persistence.Configurations;

public sealed class AccountConfiguration : IEntityTypeConfiguration<Account>
{
    public void Configure(EntityTypeBuilder<Account> builder)
    {
        builder.ToTable("accounts");
        builder.HasKey(account => account.Id);
        builder.Property(account => account.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();
        builder.Property(account => account.WorkspaceId)
            .HasColumnName("workspace_id")
            .IsRequired();
        builder.Property(account => account.Marketplace)
            .HasColumnName("marketplace")
            .HasMaxLength(16)
            .HasConversion(
                marketplace => MarketplaceConverters.ToDb(marketplace),
                value => MarketplaceConverters.FromDb(value))
            .IsRequired();
        builder.Property(account => account.Name)
            .HasColumnName("name")
            .HasMaxLength(64)
            .IsRequired();
        builder.Property(account => account.IsActive)
            .HasColumnName("is_active")
            .IsRequired();
        builder.Property(account => account.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .IsRequired();
        builder.Property(account => account.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnType("timestamptz")
            .IsRequired();
        builder.HasOne<Workspace>()
            .WithMany()
            .HasForeignKey(account => account.WorkspaceId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.OwnsOne(account => account.Credential, credential =>
        {
            credential.ToTable("account_credentials");
            credential.WithOwner().HasForeignKey(item => item.AccountId);
            credential.HasKey(item => item.AccountId);
            credential.Property(item => item.AccountId)
                .HasColumnName("account_id")
                .ValueGeneratedNever();
            credential.Property(item => item.KeyId)
                .HasColumnName("key_id")
                .HasMaxLength(64)
                .HasDefaultValue(string.Empty)
                .IsRequired();
            credential.Property(item => item.WrappedDek)
                .HasColumnName("wrapped_dek")
                .HasColumnType("bytea")
                .HasDefaultValue(Array.Empty<byte>())
                .IsRequired();
            credential.Property(item => item.Ciphertext)
                .HasColumnName("ciphertext")
                .HasColumnType("bytea")
                .IsRequired();
            credential.Property(item => item.CipherVersion)
                .HasColumnName("cipher_version")
                .HasDefaultValue((short)1)
                .IsRequired();
            credential.Property(item => item.UpdatedAt)
                .HasColumnName("updated_at")
                .HasColumnType("timestamptz")
                .IsRequired();
            credential.Property(item => item.UpdatedBy)
                .HasColumnName("updated_by")
                .HasColumnType("uuid");
        });
        builder.HasIndex(account => new { account.WorkspaceId, account.Marketplace, account.Name })
            .IsUnique()
            .HasDatabaseName("ux_accounts_workspace_marketplace_name");
        builder.Ignore(account => account.HasCredentials);
        builder.Ignore(account => account.CredentialsUpdatedAt);
    }
}

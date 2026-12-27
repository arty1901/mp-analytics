using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MpAnalytics.Core.Accounts;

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
        builder.Property(account => account.EncryptedCredentials)
            .HasColumnName("encrypted_credentials")
            .HasColumnType("text");
        builder.Property(account => account.CredentialsUpdatedAt)
            .HasColumnName("credentials_updated_at")
            .HasColumnType("timestamptz");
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
        builder.HasIndex(account => new { account.Marketplace, account.Name })
            .IsUnique()
            .HasDatabaseName("ux_accounts_marketplace_name");
        builder.Ignore(account => account.HasCredentials);
    }
}

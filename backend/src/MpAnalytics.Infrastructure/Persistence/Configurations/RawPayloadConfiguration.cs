using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Raw;
using MpAnalytics.Core.Sync;

namespace MpAnalytics.Infrastructure.Persistence.Configurations;

public sealed class RawPayloadConfiguration : IEntityTypeConfiguration<RawPayload>
{
    public void Configure(EntityTypeBuilder<RawPayload> builder)
    {
        builder.ToTable("raw_payloads");
        builder.HasKey(payload => payload.Id);
        builder.Property(payload => payload.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();
        builder.Property(payload => payload.AccountId)
            .HasColumnName("account_id")
            .IsRequired();
        builder.Property(payload => payload.SyncRunId)
            .HasColumnName("sync_run_id");
        builder.Property(payload => payload.Endpoint)
            .HasColumnName("endpoint")
            .HasMaxLength(64)
            .IsRequired();
        builder.Property(payload => payload.RequestKey)
            .HasColumnName("request_key")
            .HasMaxLength(256);
        builder.Property(payload => payload.Payload)
            .HasColumnName("payload")
            .HasColumnType("jsonb")
            .IsRequired();
        builder.Property(payload => payload.FetchedAt)
            .HasColumnName("fetched_at")
            .HasColumnType("timestamptz")
            .IsRequired();
        builder.Property(payload => payload.ExpiresAt)
            .HasColumnName("expires_at")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.HasOne<Account>()
            .WithMany()
            .HasForeignKey(payload => payload.AccountId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SyncRun>()
            .WithMany()
            .HasForeignKey(payload => payload.SyncRunId)
            .OnDelete(DeleteBehavior.SetNull);
        builder.HasIndex(payload => new { payload.AccountId, payload.Endpoint, payload.FetchedAt })
            .HasDatabaseName("ix_raw_payloads_account_endpoint_fetched");
        builder.HasIndex(payload => payload.ExpiresAt)
            .HasDatabaseName("ix_raw_payloads_expires_at");
    }
}

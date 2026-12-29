using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Infrastructure.Persistence;

namespace MpAnalytics.Infrastructure.Security;

public sealed record AccountCredentialMigrationSummary(
    int Total,
    int Migrated,
    int AlreadyCurrent,
    int Failed);

public sealed record AccountCredentialKeyStatus(
    int CurrentCipherAccounts,
    int LegacyCipherAccounts,
    int UnreadableKeyAccounts,
    IReadOnlyCollection<string> KeyIds,
    string ActiveKeyId);

public sealed class AccountCredentialMigrationService(
    AppDbContext dbContext,
    IAccountCredentialProtector protector,
    IKeyEncryptionKeyProvider keyProvider,
    TimeProvider timeProvider)
{
    public async Task<AccountCredentialMigrationSummary> MigrateLegacyAsync(
        CancellationToken cancellationToken)
    {
        var accounts = await dbContext.Accounts.ToListAsync(cancellationToken);
        var total = 0;
        var migrated = 0;
        var alreadyCurrent = 0;
        var failed = 0;
        var now = timeProvider.GetUtcNow();

        foreach (var account in accounts)
        {
            if (account.Credential is not { } credential)
            {
                continue;
            }

            total++;
            if (credential.CipherVersion == AccountCredentialEnvelope.CurrentCipherVersion)
            {
                alreadyCurrent++;
                continue;
            }

            if (credential.CipherVersion != 1
                || !protector.TryUnprotectLegacy(
                    Encoding.UTF8.GetString(credential.Ciphertext),
                    out var plaintext))
            {
                failed++;
                continue;
            }

            var envelope = protector.Protect(
                account.WorkspaceId,
                account.Id,
                account.Marketplace,
                plaintext);
            credential.Update(envelope, now);
            migrated++;
        }

        if (migrated > 0)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return new AccountCredentialMigrationSummary(total, migrated, alreadyCurrent, failed);
    }

    public async Task<AccountCredentialMigrationSummary> RewrapAsync(
        CancellationToken cancellationToken)
    {
        var accounts = await dbContext.Accounts.ToListAsync(cancellationToken);
        var total = 0;
        var rewrapped = 0;
        var alreadyCurrent = 0;
        var failed = 0;
        var now = timeProvider.GetUtcNow();
        var activeKeyId = keyProvider.ActiveKeyId;

        foreach (var account in accounts)
        {
            if (account.Credential is not { } credential)
            {
                continue;
            }

            total++;
            if (credential.CipherVersion != AccountCredentialEnvelope.CurrentCipherVersion)
            {
                failed++;
                continue;
            }

            if (string.Equals(credential.KeyId, activeKeyId, StringComparison.Ordinal))
            {
                alreadyCurrent++;
                continue;
            }

            try
            {
                var envelope = protector.Rewrap(
                    account.WorkspaceId,
                    account.Id,
                    account.Marketplace,
                    credential.ToEnvelope());
                credential.Rewrap(envelope.KeyId, envelope.WrappedDek, now);
                rewrapped++;
            }
            catch (CryptographicException)
            {
                failed++;
            }
        }

        if (rewrapped > 0)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return new AccountCredentialMigrationSummary(total, rewrapped, alreadyCurrent, failed);
    }

    public async Task<AccountCredentialKeyStatus> GetStatusAsync(
        CancellationToken cancellationToken)
    {
        var accounts = await dbContext.Accounts
            .AsNoTracking()
            .Where(account => account.Credential != null)
            .Select(account => new
            {
                account.Credential!.CipherVersion,
                account.Credential.KeyId,
            })
            .ToListAsync(cancellationToken);

        var current = 0;
        var legacy = 0;
        var unreadable = 0;
        foreach (var credential in accounts)
        {
            if (credential.CipherVersion == 1)
            {
                legacy++;
            }
            else if (credential.CipherVersion == AccountCredentialEnvelope.CurrentCipherVersion)
            {
                current++;
                if (!keyProvider.TryGetKey(credential.KeyId, out _))
                {
                    unreadable++;
                }
            }
            else
            {
                unreadable++;
            }
        }

        return new AccountCredentialKeyStatus(
            current,
            legacy,
            unreadable,
            keyProvider.KeyIds.OrderBy(id => id, StringComparer.Ordinal).ToList(),
            keyProvider.ActiveKeyId);
    }
}

using System.Text;

namespace MpAnalytics.Core.Accounts;

public static class AccountCredentialAccess
{
    public static bool TryUnprotect(
        IAccountCredentialProtector protector,
        Account account,
        out string plaintext)
    {
        ArgumentNullException.ThrowIfNull(protector);
        ArgumentNullException.ThrowIfNull(account);

        plaintext = string.Empty;
        var credential = account.Credential;
        if (credential is null)
        {
            return false;
        }

        if (credential.CipherVersion == 1)
        {
            return protector.TryUnprotectLegacy(
                Encoding.UTF8.GetString(credential.Ciphertext),
                out plaintext);
        }

        return protector.TryUnprotect(
            account.WorkspaceId,
            account.Id,
            account.Marketplace,
            credential.ToEnvelope(),
            out plaintext);
    }
}

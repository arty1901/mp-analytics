namespace MpAnalytics.Core.Accounts;

public interface ISecretProtector
{
    string Protect(string plaintext);

    bool TryUnprotect(string protectedValue, out string plaintext);
}

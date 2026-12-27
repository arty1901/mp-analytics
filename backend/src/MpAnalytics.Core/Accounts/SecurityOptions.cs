namespace MpAnalytics.Core.Accounts;

public sealed class SecurityOptions
{
    public const string SectionName = "Security";

    public string TokenEncryptionKey { get; set; } = string.Empty;
}

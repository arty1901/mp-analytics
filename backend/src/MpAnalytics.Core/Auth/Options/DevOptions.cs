namespace MpAnalytics.Core.Auth;

public sealed class DevOptions
{
    public const string SectionName = "Dev";

    public string AllowlistUsername { get; set; } = "dev";

    public bool SeedMockWbAccount { get; set; }
}

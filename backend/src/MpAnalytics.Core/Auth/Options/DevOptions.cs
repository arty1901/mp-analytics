namespace MpAnalytics.Core.Auth;

public sealed class DevOptions
{
    public const string SectionName = "Dev";

    public string AllowlistUsername { get; set; } = "dev";

    public bool SeedMockWbAccount { get; set; }

    public bool SeedMockOzonAccount { get; set; }

    public bool SeedMockCosts { get; set; }

    public bool SeedMockAlerts { get; set; }
}

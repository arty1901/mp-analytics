namespace MpAnalytics.Core.Ai;

public sealed class AiOptions
{
    public const string SectionName = "Ai";
    public const string MockMode = "Mock";
    public const string LiveMode = "Live";

    public bool Enabled { get; set; } = true;

    public string Mode { get; set; } = LiveMode;

    public string BaseUrl { get; set; } = "https://api.deepseek.com/v1";

    public string ApiKey { get; set; } = string.Empty;

    public string Model { get; set; } = "deepseek-flash";

    public int TimeoutSeconds { get; set; } = 30;

    public int DailyQuestionLimit { get; set; } = 50;

    public int CacheTtlMinutes { get; set; } = 15;

    public int MaxQuestionLength { get; set; } = 1000;

    public int MaxToolIterations { get; set; } = 4;

    public bool IsMock => string.Equals(Mode, MockMode, StringComparison.OrdinalIgnoreCase);

    public bool IsLive => string.Equals(Mode, LiveMode, StringComparison.OrdinalIgnoreCase);
}

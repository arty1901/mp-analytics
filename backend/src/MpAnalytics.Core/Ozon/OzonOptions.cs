namespace MpAnalytics.Core.Ozon;

public sealed class OzonOptions
{
    public const string SectionName = "Integrations:Ozon";
    public const string MockMode = "Mock";
    public const string LiveMode = "Live";

    public string Mode { get; set; } = LiveMode;

    public string BaseUrl { get; set; } = "https://api-seller.ozon.ru";

    public string PerformanceBaseUrl { get; set; } = "https://api-performance.ozon.ru";

    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(30);

    public int MaxRetries { get; set; } = 3;

    public TimeSpan RetryBaseDelay { get; set; } = TimeSpan.FromSeconds(1);

    public int ProductsPageSize { get; set; } = 1000;

    public int InfoBatchSize { get; set; } = 1000;

    public int PricesPageSize { get; set; } = 1000;

    public int StocksPageSize { get; set; } = 1000;

    public int PostingsPageSize { get; set; } = 100;

    public int ProductsPerMinute { get; set; } = 60;

    public int ProductInfoPerMinute { get; set; } = 60;

    public int PricesPerMinute { get; set; } = 60;

    public int StocksPerMinute { get; set; } = 60;

    public int PostingsPerMinute { get; set; } = 120;

    public int AdsPerMinute { get; set; } = 60;

    public int FunnelPerMinute { get; set; } = 1;

    public int ReviewsPerMinute { get; set; } = 60;

    public int QuestionsPerMinute { get; set; } = 60;

    public int SearchPerMinute { get; set; } = 60;

    public int FinancePerMinute { get; set; } = 60;

    public int SuppliesPerMinute { get; set; } = 30;

    public int CompetitorsPerMinute { get; set; } = 60;

    public bool IsMock => string.Equals(Mode, MockMode, StringComparison.OrdinalIgnoreCase);
}

namespace MpAnalytics.Core.Wb;

public sealed class WbOptions
{
    public const string SectionName = "Integrations:Wb";
    public const string MockMode = "Mock";
    public const string LiveMode = "Live";

    public string Mode { get; set; } = LiveMode;

    public string ContentBaseUrl { get; set; } = "https://content-api.wildberries.ru";

    public string PricesBaseUrl { get; set; } = "https://discounts-prices-api.wildberries.ru";

    public string StatisticsBaseUrl { get; set; } = "https://statistics-api.wildberries.ru";

    public string CommonBaseUrl { get; set; } = "https://common-api.wildberries.ru";

    public string AdvertBaseUrl { get; set; } = "https://advert-api.wildberries.ru";

    public string AnalyticsBaseUrl { get; set; } = "https://seller-analytics-api.wildberries.ru";

    public string FeedbacksBaseUrl { get; set; } = "https://feedbacks-api.wildberries.ru";

    public string FinanceBaseUrl { get; set; } = "https://finance-api.wildberries.ru";

    public string SuppliesBaseUrl { get; set; } = "https://supplies-api.wildberries.ru";

    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(30);

    public int MaxRetries { get; set; } = 3;

    public TimeSpan RetryBaseDelay { get; set; } = TimeSpan.FromSeconds(1);

    public int CardsPageSize { get; set; } = 100;

    public int PricesPageSize { get; set; } = 1000;

    public int CardsPerMinute { get; set; } = 100;

    public int PricesPerMinute { get; set; } = 60;

    public int StocksPerMinute { get; set; } = 1;

    public int OrdersPerMinute { get; set; } = 1;

    public int SalesPerMinute { get; set; } = 1;

    public int AdsPerMinute { get; set; } = 3;

    public int FunnelPerMinute { get; set; } = 3;

    public int ReviewsPerMinute { get; set; } = 60;

    public int QuestionsPerMinute { get; set; } = 60;

    public int SearchPerMinute { get; set; } = 3;

    public int FinancePerMinute { get; set; } = 1;

    public int SuppliesPerMinute { get; set; } = 30;

    public bool IsMock => string.Equals(Mode, MockMode, StringComparison.OrdinalIgnoreCase);
}

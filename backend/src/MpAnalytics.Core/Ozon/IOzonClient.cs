using MpAnalytics.Core.Analytics;

namespace MpAnalytics.Core.Ozon;

public interface IOzonClient : IOzonCredentialsValidator
{
    Task<OzonProductsPage> GetProductsAsync(
        OzonCredentials credentials,
        string? lastId,
        int limit,
        CancellationToken cancellationToken);

    Task<OzonProductInfoPage> GetProductInfoAsync(
        OzonCredentials credentials,
        IReadOnlyList<long> productIds,
        CancellationToken cancellationToken);

    Task<OzonPricesPage> GetPricesAsync(
        OzonCredentials credentials,
        string? cursor,
        int limit,
        CancellationToken cancellationToken);

    Task<OzonStocksPage> GetStocksAsync(
        OzonCredentials credentials,
        string? cursor,
        int limit,
        CancellationToken cancellationToken);

    Task<OzonPostingsPage> GetPostingsAsync(
        OzonCredentials credentials,
        OzonPostingType type,
        DateTimeOffset dateFrom,
        DateTimeOffset dateTo,
        string? cursor,
        int limit,
        CancellationToken cancellationToken);

    Task<OzonAdStatsPage> GetAdStatsAsync(
        OzonCredentials credentials,
        DateTimeOffset fromDate,
        DateTimeOffset toDate,
        CancellationToken cancellationToken);

    Task<OzonDataPage<FunnelStatRecord>> GetFunnelAsync(
        OzonCredentials credentials,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken);

    Task<OzonDataPage<ReviewRecord>> GetReviewsAsync(
        OzonCredentials credentials,
        DateTimeOffset fromDate,
        CancellationToken cancellationToken);

    Task<OzonDataPage<QuestionRecord>> GetQuestionsAsync(
        OzonCredentials credentials,
        DateTimeOffset fromDate,
        CancellationToken cancellationToken);

    Task<OzonDataPage<SearchQueryRecord>> GetSearchQueriesAsync(
        OzonCredentials credentials,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken);

    Task<OzonDataPage<FinanceOperationRecord>> GetFinanceOperationsAsync(
        OzonCredentials credentials,
        DateTimeOffset fromDate,
        DateTimeOffset toDate,
        CancellationToken cancellationToken);

    Task<OzonDataPage<SupplyRecord>> GetSuppliesAsync(
        OzonCredentials credentials,
        DateTimeOffset fromDate,
        DateTimeOffset toDate,
        CancellationToken cancellationToken);

    Task<OzonDataPage<CompetitorPriceRecord>> GetCompetitorPricesAsync(
        OzonCredentials credentials,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken);
}

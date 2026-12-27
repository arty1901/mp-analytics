using MpAnalytics.Core.Analytics;

namespace MpAnalytics.Core.Wb;

public interface IWbClient : IWbTokenValidator
{
    Task<WbCardsPage> GetCardsAsync(
        string token,
        WbCardsCursor? cursor,
        int limit,
        CancellationToken cancellationToken);

    Task<WbPricesPage> GetPricesAsync(
        string token,
        int offset,
        int limit,
        CancellationToken cancellationToken);

    Task<WbDataPage<WbStock>> GetStocksAsync(
        string token,
        DateTimeOffset dateFrom,
        CancellationToken cancellationToken);

    Task<WbDataPage<WbOrder>> GetOrdersAsync(
        string token,
        DateTimeOffset dateFrom,
        CancellationToken cancellationToken);

    Task<WbDataPage<WbSale>> GetSalesAsync(
        string token,
        DateTimeOffset dateFrom,
        CancellationToken cancellationToken);

    Task<WbDataPage<WbAdStat>> GetAdStatsAsync(
        string token,
        DateTimeOffset fromDate,
        DateTimeOffset toDate,
        CancellationToken cancellationToken);

    Task<WbDataPage<FunnelStatRecord>> GetFunnelAsync(
        string token,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken);

    Task<WbDataPage<ReviewRecord>> GetReviewsAsync(
        string token,
        DateTimeOffset fromDate,
        CancellationToken cancellationToken);

    Task<WbDataPage<QuestionRecord>> GetQuestionsAsync(
        string token,
        DateTimeOffset fromDate,
        CancellationToken cancellationToken);

    Task<WbDataPage<SearchQueryRecord>> GetSearchQueriesAsync(
        string token,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken);

    Task<WbDataPage<FinanceOperationRecord>> GetFinanceOperationsAsync(
        string token,
        DateTimeOffset fromDate,
        DateTimeOffset toDate,
        CancellationToken cancellationToken);

    Task<WbDataPage<SupplyRecord>> GetSuppliesAsync(
        string token,
        DateTimeOffset fromDate,
        DateTimeOffset toDate,
        CancellationToken cancellationToken);
}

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
}

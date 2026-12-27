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
        int offset,
        int limit,
        CancellationToken cancellationToken);

    Task<OzonAdStatsPage> GetAdStatsAsync(
        OzonCredentials credentials,
        DateTimeOffset fromDate,
        DateTimeOffset toDate,
        CancellationToken cancellationToken);
}

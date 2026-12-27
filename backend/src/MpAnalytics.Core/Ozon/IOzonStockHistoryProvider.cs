namespace MpAnalytics.Core.Ozon;

public interface IOzonStockHistoryProvider
{
    Task<IReadOnlyList<OzonStockHistoryDay>> GetStockHistoryAsync(
        OzonCredentials credentials,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken);
}

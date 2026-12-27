namespace MpAnalytics.Core.Wb;

public interface IWbStockHistoryProvider
{
    Task<IReadOnlyList<WbStockHistoryDay>> GetStockHistoryAsync(
        string token,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken);
}

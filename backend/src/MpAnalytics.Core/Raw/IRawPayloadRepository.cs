namespace MpAnalytics.Core.Raw;

public interface IRawPayloadRepository
{
    Task<int> DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken);
}

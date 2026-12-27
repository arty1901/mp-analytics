namespace MpAnalytics.Core.Sync;

public static class WbSyncWindow
{
    public static DateTimeOffset ComputeOrdersFrom(
        DateTimeOffset now,
        DateTimeOffset? lastSuccessfulFinishedAt,
        SyncOptions options)
    {
        var earliest = now - TimeSpan.FromDays(options.InitialBackfillDays);
        if (lastSuccessfulFinishedAt is null)
        {
            return earliest;
        }

        var calculated = lastSuccessfulFinishedAt.Value - TimeSpan.FromMinutes(options.OverlapMinutes);
        if (calculated < earliest)
        {
            return earliest;
        }

        return calculated > now ? now : calculated;
    }
}

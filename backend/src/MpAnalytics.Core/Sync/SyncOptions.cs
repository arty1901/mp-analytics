namespace MpAnalytics.Core.Sync;

public sealed class SyncOptions
{
    public const string SectionName = "Sync";

    public int InitialBackfillDays { get; set; } = 30;

    public int OverlapMinutes { get; set; } = 10;

    public int RawRetentionDays { get; set; } = 90;

    public int SnapshotRetentionDays { get; set; } = 90;

    public SyncSchedulingOptions Scheduling { get; set; } = new();
}

public sealed class SyncSchedulingOptions
{
    public bool Enabled { get; set; } = true;

    public string TimeZone { get; set; } = "Europe/Moscow";

    public string FullSyncCron { get; set; } = "0 0 3 * * ?";

    public string OrdersStocksCron { get; set; } = "0 0/30 9-21 * * ?";

    public string RawCleanupCron { get; set; } = "0 30 3 * * ?";
}

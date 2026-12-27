namespace MpAnalytics.Core.Alerts;

public sealed class AlertsOptions
{
    public const string SectionName = "Alerts";

    public AlertsSchedulingOptions Scheduling { get; set; } = new();
}

public sealed class AlertsSchedulingOptions
{
    public bool Enabled { get; set; } = true;

    public string Cron { get; set; } = "0 */15 * * * ?";
}

namespace MpAnalytics.Core.Metrics;

public sealed record MetricDefinition(
    string Code,
    string Title,
    string Formula,
    string Source,
    string Granularity,
    bool Available,
    string? Note);

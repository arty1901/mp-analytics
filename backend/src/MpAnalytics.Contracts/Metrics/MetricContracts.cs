namespace MpAnalytics.Contracts.Metrics;

public sealed record MetricDefinitionResponse(
    string Code,
    string Title,
    string Formula,
    string Source,
    string Granularity,
    bool Available,
    string? Note);

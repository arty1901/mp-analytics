using MpAnalytics.Core.Accounts;

namespace MpAnalytics.Core.Metrics;

public sealed record MetricsQuery(
    DateOnly From,
    DateOnly To,
    Marketplace? Marketplace,
    string? Category = null,
    string? Sku = null);

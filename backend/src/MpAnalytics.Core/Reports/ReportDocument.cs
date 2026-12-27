using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Metrics;

namespace MpAnalytics.Core.Reports;

public sealed record ReportDocument(
    DateOnly From,
    DateOnly To,
    Marketplace? Marketplace,
    DateTimeOffset GeneratedAt,
    SummaryMetricsResult Metrics);

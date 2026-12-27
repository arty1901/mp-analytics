using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Metrics;

namespace MpAnalytics.Core.Analytics;

public sealed record SuppliesQuery(
    DateOnly From,
    DateOnly To,
    Marketplace? Marketplace,
    string? Warehouse);

public sealed record SupplyFact(
    Marketplace Marketplace,
    string ExternalId,
    string Number,
    string Status,
    string? WarehouseName,
    DateTimeOffset PlannedAt,
    DateTimeOffset? ShippedAt,
    DateTimeOffset? AcceptedAt,
    int PlannedUnits,
    int AcceptedUnits,
    int RejectedUnits);

public sealed record SuppliesFacts(IReadOnlyList<SupplyFact> Rows);

public interface ISuppliesRepository
{
    Task<SuppliesFacts> GetFactsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        Marketplace? marketplace,
        CancellationToken cancellationToken);
}

public sealed record SupplyTotals(
    int SupplyCount,
    int PlannedUnits,
    int AcceptedUnits,
    int RejectedUnits,
    int DiscrepancyUnits,
    int AcceptedSupplyCount,
    int OnTimeSupplyCount,
    decimal? AcceptanceRatePercent,
    decimal? OnTimePercent,
    decimal? AverageAcceptanceDays);

public sealed record SupplyDailyPoint(
    DateOnly Date,
    int SupplyCount,
    int PlannedUnits,
    int AcceptedUnits,
    int RejectedUnits);

public sealed record SupplyStatusSummary(
    string Status,
    string Label,
    int Count,
    int PlannedUnits,
    int AcceptedUnits,
    int RejectedUnits);

public sealed record SupplyWarehouseSummary(
    string WarehouseName,
    int SupplyCount,
    int PlannedUnits,
    int AcceptedUnits,
    int RejectedUnits,
    decimal? AcceptanceRatePercent);

public sealed record SupplyRow(
    Marketplace Marketplace,
    string Number,
    string Status,
    string StatusLabel,
    string? WarehouseName,
    DateTimeOffset PlannedAt,
    DateTimeOffset? ShippedAt,
    DateTimeOffset? AcceptedAt,
    int PlannedUnits,
    int AcceptedUnits,
    int RejectedUnits,
    int DiscrepancyUnits,
    bool? OnTime);

public sealed record SuppliesMetricsResult(
    DateOnly From,
    DateOnly To,
    DateOnly PreviousFrom,
    DateOnly PreviousTo,
    Marketplace? Marketplace,
    string? Warehouse,
    SupplyTotals Current,
    SupplyTotals Previous,
    IReadOnlyList<string> Warehouses,
    IReadOnlyList<SupplyDailyPoint> Series,
    IReadOnlyList<SupplyStatusSummary> ByStatus,
    IReadOnlyList<SupplyWarehouseSummary> ByWarehouse,
    IReadOnlyList<SupplyRow> Supplies);

public sealed class SuppliesMetricsService(ISuppliesRepository repository)
{
    public async Task<SuppliesMetricsResult> GetAsync(
        SuppliesQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        AssortmentMetricsService.ValidatePeriod(query.From, query.To);
        var (previousFrom, previousTo) = AnalyticsPeriod.Previous(query.From, query.To);
        var facts = await repository.GetFactsAsync(
            previousFrom,
            query.To,
            query.Marketplace,
            cancellationToken);
        return Calculate(
            facts,
            query.From,
            query.To,
            previousFrom,
            previousTo,
            query.Marketplace,
            query.Warehouse);
    }

    internal static SuppliesMetricsResult Calculate(
        SuppliesFacts facts,
        DateOnly from,
        DateOnly to,
        DateOnly previousFrom,
        DateOnly previousTo,
        Marketplace? marketplace,
        string? warehouse)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var filtered = facts.Rows
            .Where(row => marketplace is null || row.Marketplace == marketplace)
            .Where(row => string.IsNullOrWhiteSpace(warehouse)
                || string.Equals(row.WarehouseName?.Trim(), warehouse.Trim(), StringComparison.OrdinalIgnoreCase))
            .ToList();
        var current = filtered
            .Where(row => InPeriod(PlannedDay(row), from, to))
            .ToList();
        var previous = filtered
            .Where(row => InPeriod(PlannedDay(row), previousFrom, previousTo))
            .ToList();
        var warehouses = facts.Rows
            .Where(row => marketplace is null || row.Marketplace == marketplace)
            .Where(row => !string.IsNullOrWhiteSpace(row.WarehouseName))
            .Select(row => row.WarehouseName!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var series = AnalyticsPeriod.EnumerateDays(from, to)
            .Select(day =>
            {
                var dayRows = current.Where(row => PlannedDay(row) == day).ToList();
                return new SupplyDailyPoint(
                    day,
                    dayRows.Count,
                    dayRows.Sum(row => row.PlannedUnits),
                    dayRows.Sum(row => row.AcceptedUnits),
                    dayRows.Sum(row => row.RejectedUnits));
            })
            .ToList();
        var byStatus = current
            .GroupBy(row => SupplyStatuses.Normalize(row.Status))
            .Select(group => new SupplyStatusSummary(
                group.Key,
                SupplyStatuses.Label(group.Key),
                group.Count(),
                group.Sum(row => row.PlannedUnits),
                group.Sum(row => row.AcceptedUnits),
                group.Sum(row => row.RejectedUnits)))
            .OrderByDescending(row => row.Count)
            .ThenBy(row => row.Status, StringComparer.Ordinal)
            .ToList();
        var byWarehouse = current
            .GroupBy(row => string.IsNullOrWhiteSpace(row.WarehouseName)
                ? "Не указан"
                : row.WarehouseName.Trim(),
                StringComparer.OrdinalIgnoreCase)
            .Select(group =>
            {
                var planned = group.Sum(row => row.PlannedUnits);
                var accepted = group.Sum(row => row.AcceptedUnits);
                return new SupplyWarehouseSummary(
                    group.Key,
                    group.Count(),
                    planned,
                    accepted,
                    group.Sum(row => row.RejectedUnits),
                    MetricMath.Percent(accepted, planned));
            })
            .OrderByDescending(row => row.SupplyCount)
            .ThenBy(row => row.WarehouseName, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var supplies = current
            .OrderByDescending(row => row.PlannedAt)
            .ThenBy(row => row.Number, StringComparer.Ordinal)
            .Select(row =>
            {
                var status = SupplyStatuses.Normalize(row.Status);
                var onTime = row.AcceptedAt is { } acceptedAt
                    ? acceptedAt <= row.PlannedAt
                    : (bool?)null;
                return new SupplyRow(
                    row.Marketplace,
                    row.Number,
                    status,
                    SupplyStatuses.Label(status),
                    row.WarehouseName,
                    row.PlannedAt,
                    row.ShippedAt,
                    row.AcceptedAt,
                    row.PlannedUnits,
                    row.AcceptedUnits,
                    row.RejectedUnits,
                    Math.Max(0, row.PlannedUnits - row.AcceptedUnits),
                    onTime);
            })
            .ToList();

        return new SuppliesMetricsResult(
            from,
            to,
            previousFrom,
            previousTo,
            marketplace,
            warehouse,
            BuildTotals(current),
            BuildTotals(previous),
            warehouses,
            series,
            byStatus,
            byWarehouse,
            supplies);
    }

    private static DateOnly PlannedDay(SupplyFact row)
        => MoscowTime.ToDate(row.PlannedAt);

    private static SupplyTotals BuildTotals(List<SupplyFact> rows)
    {
        var planned = rows.Sum(row => row.PlannedUnits);
        var accepted = rows.Sum(row => row.AcceptedUnits);
        var acceptedRows = rows.Where(row => row.AcceptedAt is not null).ToList();
        var onTimeCount = acceptedRows.Count(row => row.AcceptedAt <= row.PlannedAt);
        var acceptanceDays = acceptedRows
            .Select(row => Math.Max(
                0d,
                (row.AcceptedAt!.Value - (row.ShippedAt ?? row.PlannedAt)).TotalDays))
            .ToList();
        return new SupplyTotals(
            rows.Count,
            planned,
            accepted,
            rows.Sum(row => row.RejectedUnits),
            rows.Sum(row => Math.Max(0, row.PlannedUnits - row.AcceptedUnits)),
            acceptedRows.Count,
            onTimeCount,
            MetricMath.Percent(accepted, planned),
            MetricMath.Percent(onTimeCount, acceptedRows.Count),
            acceptanceDays.Count > 0
                ? MetricMath.Round((decimal)acceptanceDays.Average())
                : null);
    }

    private static bool InPeriod(DateOnly day, DateOnly from, DateOnly to)
        => day >= from && day <= to;
}

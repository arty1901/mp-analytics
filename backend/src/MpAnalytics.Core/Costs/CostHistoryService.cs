namespace MpAnalytics.Core.Costs;

public sealed class CostHistoryService(
    ICostHistoryRepository repository,
    TimeProvider timeProvider)
{
    public async Task<CostUpdateResult> SetCostAsync(
        string? sku,
        decimal cost,
        decimal packagingCost,
        decimal otherCosts,
        DateOnly? effectiveFrom,
        string? note,
        Guid? actorUserId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(sku))
        {
            return new CostUpdateResult(CostUpdateStatus.EmptySku);
        }

        var normalizedSku = CostHistory.NormalizeSku(sku);
        if (normalizedSku is null
            || !CostHistory.IsValidAmount(cost)
            || !CostHistory.IsValidAmount(packagingCost)
            || !CostHistory.IsValidAmount(otherCosts))
        {
            return new CostUpdateResult(CostUpdateStatus.InvalidValues);
        }

        var now = timeProvider.GetUtcNow();
        var effectiveDate = effectiveFrom ?? DateOnly.FromDateTime(now.UtcDateTime);
        Guid? actor = actorUserId is { } id && id != Guid.Empty ? id : null;
        var existing = await repository.FindAsync(normalizedSku, effectiveDate, cancellationToken);
        if (existing is not null)
        {
            existing.Update(cost, packagingCost, otherCosts, note, now);
            await repository.SaveChangesAsync(cancellationToken);
            return new CostUpdateResult(CostUpdateStatus.Updated, existing);
        }

        var created = CostHistory.Create(
            normalizedSku,
            cost,
            packagingCost,
            otherCosts,
            effectiveDate,
            note,
            actor,
            now);
        repository.Add(created);
        await repository.SaveChangesAsync(cancellationToken);
        return new CostUpdateResult(CostUpdateStatus.Updated, created);
    }

    public async Task<IReadOnlyList<CostHistory>> GetCurrentAsync(
        DateOnly onDate,
        CancellationToken cancellationToken)
    {
        var rows = await repository.GetEffectiveAsync(onDate, cancellationToken);
        return rows
            .GroupBy(row => row.Sku, StringComparer.Ordinal)
            .Select(group => group
                .OrderByDescending(row => row.EffectiveFrom)
                .ThenByDescending(row => row.UpdatedAt ?? row.CreatedAt)
                .First())
            .OrderBy(row => row.Sku, StringComparer.Ordinal)
            .ToList();
    }

    public async Task<CostSkuView?> GetSkuAsync(
        string? sku,
        CancellationToken cancellationToken)
    {
        var normalizedSku = CostHistory.NormalizeSku(sku);
        if (normalizedSku is null)
        {
            return null;
        }

        var history = await repository.GetHistoryAsync(normalizedSku, cancellationToken);
        if (history.Count == 0)
        {
            return null;
        }

        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        var current = history
            .Where(row => row.EffectiveFrom <= today)
            .OrderByDescending(row => row.EffectiveFrom)
            .FirstOrDefault();
        return new CostSkuView(normalizedSku, current, history);
    }
}

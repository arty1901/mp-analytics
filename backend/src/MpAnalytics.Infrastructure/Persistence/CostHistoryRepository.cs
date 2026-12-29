using Microsoft.EntityFrameworkCore;
using MpAnalytics.Core.Costs;
using MpAnalytics.Core.Workspaces;

namespace MpAnalytics.Infrastructure.Persistence;

public sealed class CostHistoryRepository(
    AppDbContext dbContext,
    IWorkspaceContext workspaceContext) : ICostHistoryRepository
{
    public Task<CostHistory?> FindAsync(
        string sku,
        DateOnly effectiveFrom,
        CancellationToken cancellationToken)
        => dbContext.CostHistories.FirstOrDefaultAsync(
            cost => cost.Sku == sku && cost.EffectiveFrom == effectiveFrom,
            cancellationToken);

    public async Task<IReadOnlyList<CostHistory>> GetHistoryAsync(
        string sku,
        CancellationToken cancellationToken)
        => await dbContext.CostHistories
            .AsNoTracking()
            .Where(cost => cost.Sku == sku)
            .OrderByDescending(cost => cost.EffectiveFrom)
            .ThenByDescending(cost => cost.CreatedAt)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<CostHistory>> GetEffectiveAsync(
        DateOnly onDate,
        CancellationToken cancellationToken)
    {
        var workspaceId = workspaceContext.IsScoped ? workspaceContext.WorkspaceId : null;
        return await dbContext.CostHistories
            .FromSqlInterpolated($"""
                SELECT DISTINCT ON (sku)
                    id, sku, cost, packaging_cost, other_costs, effective_from,
                    note, created_by, created_at, updated_at, workspace_id
                FROM cost_history
                WHERE effective_from <= {onDate}
                  AND ({workspaceId}::uuid IS NULL OR workspace_id = {workspaceId})
                ORDER BY sku, effective_from DESC, COALESCE(updated_at, created_at) DESC
                """)
            .AsNoTracking()
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<CostHistory>> GetBySkusAsync(
        IReadOnlyCollection<string> skus,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(skus);
        var normalized = skus.Distinct(StringComparer.Ordinal).ToArray();
        if (normalized.Length == 0)
        {
            return [];
        }

        return await dbContext.CostHistories
            .Where(cost => normalized.Contains(cost.Sku))
            .ToListAsync(cancellationToken);
    }

    public void Add(CostHistory cost) => dbContext.CostHistories.Add(cost);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => dbContext.SaveChangesAsync(cancellationToken);
}

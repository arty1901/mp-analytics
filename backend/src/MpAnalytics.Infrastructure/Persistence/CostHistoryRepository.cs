using Microsoft.EntityFrameworkCore;
using MpAnalytics.Core.Costs;

namespace MpAnalytics.Infrastructure.Persistence;

public sealed class CostHistoryRepository(AppDbContext dbContext) : ICostHistoryRepository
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
        => await dbContext.CostHistories
            .AsNoTracking()
            .Where(cost => cost.EffectiveFrom <= onDate)
            .ToListAsync(cancellationToken);

    public void Add(CostHistory cost) => dbContext.CostHistories.Add(cost);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => dbContext.SaveChangesAsync(cancellationToken);
}

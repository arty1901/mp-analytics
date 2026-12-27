using Microsoft.EntityFrameworkCore;
using MpAnalytics.Core.Costs;

namespace MpAnalytics.Infrastructure.Persistence;

public sealed class CostImportRepository(AppDbContext dbContext) : ICostImportRepository
{
    public void Add(CostImport import) => dbContext.CostImports.Add(import);

    public async Task<IReadOnlyList<CostImport>> ListRecentAsync(
        int limit,
        CancellationToken cancellationToken)
        => await dbContext.CostImports
            .AsNoTracking()
            .OrderByDescending(import => import.CreatedAt)
            .ThenByDescending(import => import.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => dbContext.SaveChangesAsync(cancellationToken);
}

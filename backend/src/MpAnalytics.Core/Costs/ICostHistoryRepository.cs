namespace MpAnalytics.Core.Costs;

public interface ICostHistoryRepository
{
    Task<CostHistory?> FindAsync(
        string sku,
        DateOnly effectiveFrom,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<CostHistory>> GetHistoryAsync(
        string sku,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<CostHistory>> GetEffectiveAsync(
        DateOnly onDate,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<CostHistory>> GetBySkusAsync(
        IReadOnlyCollection<string> skus,
        CancellationToken cancellationToken);

    void Add(CostHistory cost);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

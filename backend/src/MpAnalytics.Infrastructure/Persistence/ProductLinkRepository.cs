using Microsoft.EntityFrameworkCore;
using MpAnalytics.Core.Catalog;
using Npgsql;

namespace MpAnalytics.Infrastructure.Persistence;

public sealed class ProductLinkRepository : IProductLinkRepository
{
    private readonly AppDbContext dbContext;
    private readonly List<object> pendingAdditions = [];

    public ProductLinkRepository(AppDbContext dbContext)
    {
        this.dbContext = dbContext;
    }

    public async Task<IReadOnlyList<Product>> GetProductsAsync(CancellationToken cancellationToken)
        => await dbContext.Products.AsNoTracking().ToListAsync(cancellationToken);

    public async Task<IReadOnlySet<Guid>> GetActivelyLinkedProductIdsAsync(
        CancellationToken cancellationToken)
    {
        var pairs = await dbContext.ProductLinks
            .AsNoTracking()
            .Where(link => link.Status != ProductLinkStatus.Unlinked)
            .Select(link => new { link.WbProductId, link.OzonProductId })
            .ToListAsync(cancellationToken);
        var ids = new HashSet<Guid>();
        foreach (var pair in pairs)
        {
            ids.Add(pair.WbProductId);
            ids.Add(pair.OzonProductId);
        }

        return ids;
    }

    public async Task<IReadOnlySet<ProductLinkPair>> GetUnlinkedPairsAsync(
        CancellationToken cancellationToken)
    {
        var pairs = await dbContext.ProductLinks
            .AsNoTracking()
            .Where(link => link.Status == ProductLinkStatus.Unlinked)
            .Select(link => new { link.WbProductId, link.OzonProductId })
            .ToListAsync(cancellationToken);
        return pairs
            .Select(pair => new ProductLinkPair(pair.WbProductId, pair.OzonProductId))
            .ToHashSet();
    }

    public Task<Product?> FindProductAsync(Guid productId, CancellationToken cancellationToken)
        => dbContext.Products
            .AsNoTracking()
            .FirstOrDefaultAsync(product => product.Id == productId, cancellationToken);

    public Task<ProductLink?> FindLinkAsync(Guid linkId, CancellationToken cancellationToken)
        => dbContext.ProductLinks.FirstOrDefaultAsync(link => link.Id == linkId, cancellationToken);

    public Task<bool> HasActiveLinkAsync(Guid productId, CancellationToken cancellationToken)
        => dbContext.ProductLinks.AnyAsync(
            link => link.Status != ProductLinkStatus.Unlinked
                && (link.WbProductId == productId || link.OzonProductId == productId),
            cancellationToken);

    public async Task<CatalogLink?> GetCatalogLinkAsync(
        Guid linkId,
        CancellationToken cancellationToken)
    {
        var link = await dbContext.ProductLinks
            .AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Id == linkId, cancellationToken);
        if (link is null)
        {
            return null;
        }

        var products = await dbContext.Products
            .AsNoTracking()
            .Where(product => product.Id == link.WbProductId || product.Id == link.OzonProductId)
            .ToListAsync(cancellationToken);
        var wbProduct = products.FirstOrDefault(product => product.Id == link.WbProductId);
        var ozonProduct = products.FirstOrDefault(product => product.Id == link.OzonProductId);
        return wbProduct is null || ozonProduct is null
            ? null
            : CatalogQueryMapper.ToCatalogLink(link, wbProduct, ozonProduct);
    }

    public async Task<IReadOnlyList<CatalogLink>> GetCatalogLinksAsync(
        ProductLinkStatus? status,
        CancellationToken cancellationToken)
    {
        var query = dbContext.ProductLinks.AsNoTracking().AsQueryable();
        query = status is null
            ? query.Where(link => link.Status != ProductLinkStatus.Unlinked)
            : query.Where(link => link.Status == status.Value);
        var links = await query
            .OrderByDescending(link => link.UpdatedAt)
            .ThenBy(link => link.Id)
            .ToListAsync(cancellationToken);
        if (links.Count == 0)
        {
            return [];
        }

        var productIds = links
            .SelectMany(link => new[] { link.WbProductId, link.OzonProductId })
            .Distinct()
            .ToArray();
        var products = await dbContext.Products
            .AsNoTracking()
            .Where(product => productIds.Contains(product.Id))
            .ToListAsync(cancellationToken);
        var productsById = products.ToDictionary(product => product.Id);
        var result = new List<CatalogLink>(links.Count);
        foreach (var link in links)
        {
            if (productsById.TryGetValue(link.WbProductId, out var wbProduct)
                && productsById.TryGetValue(link.OzonProductId, out var ozonProduct))
            {
                result.Add(CatalogQueryMapper.ToCatalogLink(link, wbProduct, ozonProduct));
            }
        }

        return result;
    }

    public async Task<IReadOnlyList<ProductLinkHistoryEntry>> GetHistoryAsync(
        Guid linkId,
        CancellationToken cancellationToken)
    {
        var entries = await dbContext.ProductLinkHistories
            .AsNoTracking()
            .Where(entry => entry.LinkId == linkId)
            .OrderBy(entry => entry.CreatedAt)
            .ThenBy(entry => entry.Id)
            .ToListAsync(cancellationToken);
        return entries.Select(CatalogQueryMapper.ToHistoryEntry).ToList();
    }

    public void AddLink(ProductLink link)
    {
        dbContext.ProductLinks.Add(link);
        pendingAdditions.Add(link);
    }

    public void AddHistory(ProductLinkHistory history)
    {
        dbContext.ProductLinkHistories.Add(history);
        pendingAdditions.Add(history);
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            pendingAdditions.Clear();
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
            })
        {
            foreach (var entity in pendingAdditions)
            {
                dbContext.Entry(entity).State = EntityState.Detached;
            }

            pendingAdditions.Clear();
            throw new ProductLinkConflictException(
                "Product link conflicts with an active link.",
                exception);
        }
    }
}

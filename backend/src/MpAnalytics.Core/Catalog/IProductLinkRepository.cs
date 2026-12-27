namespace MpAnalytics.Core.Catalog;

public interface IProductLinkRepository
{
    Task<IReadOnlyList<Product>> GetProductsAsync(CancellationToken cancellationToken);

    Task<IReadOnlySet<Guid>> GetActivelyLinkedProductIdsAsync(CancellationToken cancellationToken);

    Task<IReadOnlySet<ProductLinkPair>> GetUnlinkedPairsAsync(CancellationToken cancellationToken);

    Task<Product?> FindProductAsync(Guid productId, CancellationToken cancellationToken);

    Task<ProductLink?> FindLinkAsync(Guid linkId, CancellationToken cancellationToken);

    Task<bool> HasActiveLinkAsync(Guid productId, CancellationToken cancellationToken);

    Task<CatalogLink?> GetCatalogLinkAsync(Guid linkId, CancellationToken cancellationToken);

    Task<IReadOnlyList<CatalogLink>> GetCatalogLinksAsync(
        ProductLinkStatus? status,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<ProductLinkHistoryEntry>> GetHistoryAsync(
        Guid linkId,
        CancellationToken cancellationToken);

    void AddLink(ProductLink link);

    void AddHistory(ProductLinkHistory history);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

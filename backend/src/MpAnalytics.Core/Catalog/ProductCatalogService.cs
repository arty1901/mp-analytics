using MpAnalytics.Core.Accounts;

namespace MpAnalytics.Core.Catalog;

public sealed class ProductCatalogService(
    IProductLinkRepository repository,
    TimeProvider timeProvider)
{
    public async Task<AutoMatchResult> AutoMatchAsync(CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            var products = await repository.GetProductsAsync(cancellationToken);
            var activelyLinkedIds = await repository.GetActivelyLinkedProductIdsAsync(cancellationToken);
            var unlinkedPairs = await repository.GetUnlinkedPairsAsync(cancellationToken);
            var wbProducts = products
                .Where(product => product.Marketplace == Marketplace.Wb
                    && !activelyLinkedIds.Contains(product.Id))
                .ToList();
            var ozonProducts = products
                .Where(product => product.Marketplace == Marketplace.Ozon
                    && !activelyLinkedIds.Contains(product.Id))
                .ToList();
            var plan = ProductMatcher.Match(wbProducts, ozonProducts, unlinkedPairs);
            var now = timeProvider.GetUtcNow();

            foreach (var suggestion in plan.Suggestions)
            {
                var link = ProductLink.CreateSuggested(
                    suggestion.WbProductId,
                    suggestion.OzonProductId,
                    suggestion.Rule,
                    now);
                repository.AddLink(link);
                repository.AddHistory(ProductLinkHistory.Create(
                    link.Id,
                    ProductLinkHistoryAction.Suggested,
                    suggestion.Rule,
                    actorUserId: null,
                    now));
            }

            try
            {
                if (plan.Suggestions.Count > 0)
                {
                    await repository.SaveChangesAsync(cancellationToken);
                }

                return new AutoMatchResult(
                    plan.Suggestions.Count,
                    plan.AmbiguousSkipped,
                    plan.DismissedSkipped);
            }
            catch (ProductLinkConflictException) when (attempt < 2)
            {
                // A concurrent auto-match or manual link claimed some products; recompute once.
            }
        }
    }

    public Task<IReadOnlyList<CatalogLink>> GetLinksAsync(
        ProductLinkStatus? status,
        CancellationToken cancellationToken)
        => repository.GetCatalogLinksAsync(status, cancellationToken);

    public Task<CatalogLink?> GetLinkAsync(Guid linkId, CancellationToken cancellationToken)
        => repository.GetCatalogLinkAsync(linkId, cancellationToken);

    public async Task<UnmatchedProducts> GetUnmatchedAsync(CancellationToken cancellationToken)
    {
        var products = await repository.GetProductsAsync(cancellationToken);
        var activelyLinkedIds = await repository.GetActivelyLinkedProductIdsAsync(cancellationToken);
        var unmatched = products
            .Where(product => !activelyLinkedIds.Contains(product.Id))
            .Select(ToCatalogProduct)
            .ToList();

        return new UnmatchedProducts(
            unmatched
                .Where(product => product.Marketplace == Marketplace.Wb)
                .OrderBy(product => product.VendorCode ?? product.ExternalId, StringComparer.OrdinalIgnoreCase)
                .ThenBy(product => product.Id)
                .ToList(),
            unmatched
                .Where(product => product.Marketplace == Marketplace.Ozon)
                .OrderBy(product => product.VendorCode ?? product.ExternalId, StringComparer.OrdinalIgnoreCase)
                .ThenBy(product => product.Id)
                .ToList());
    }

    public async Task<ProductLinkHistoryResult> GetHistoryAsync(
        Guid linkId,
        CancellationToken cancellationToken)
    {
        var link = await repository.FindLinkAsync(linkId, cancellationToken);
        if (link is null)
        {
            return new ProductLinkHistoryResult(false, []);
        }

        var history = await repository.GetHistoryAsync(linkId, cancellationToken);
        return new ProductLinkHistoryResult(true, history);
    }

    public async Task<ProductLinkOperationResult> ConfirmLinkAsync(
        Guid linkId,
        Guid? actorUserId,
        CancellationToken cancellationToken)
    {
        var link = await repository.FindLinkAsync(linkId, cancellationToken);
        if (link is null)
        {
            return new ProductLinkOperationResult(ProductLinkOperationStatus.NotFound);
        }

        if (link.Status == ProductLinkStatus.Unlinked)
        {
            return new ProductLinkOperationResult(ProductLinkOperationStatus.Conflict);
        }

        if (link.Status == ProductLinkStatus.Suggested)
        {
            var now = timeProvider.GetUtcNow();
            link.Confirm(now);
            repository.AddHistory(ProductLinkHistory.Create(
                link.Id,
                ProductLinkHistoryAction.Confirmed,
                link.MatchRule,
                NormalizeActor(actorUserId),
                now));
            try
            {
                await repository.SaveChangesAsync(cancellationToken);
            }
            catch (ProductLinkConflictException)
            {
                return new ProductLinkOperationResult(ProductLinkOperationStatus.Conflict);
            }
        }

        var view = await repository.GetCatalogLinkAsync(linkId, cancellationToken);
        return view is null
            ? new ProductLinkOperationResult(ProductLinkOperationStatus.NotFound)
            : new ProductLinkOperationResult(ProductLinkOperationStatus.Success, view);
    }

    public async Task<ProductLinkOperationResult> UnlinkAsync(
        Guid linkId,
        Guid? actorUserId,
        CancellationToken cancellationToken)
    {
        var link = await repository.FindLinkAsync(linkId, cancellationToken);
        if (link is null)
        {
            return new ProductLinkOperationResult(ProductLinkOperationStatus.NotFound);
        }

        if (link.IsActive)
        {
            var now = timeProvider.GetUtcNow();
            link.Unlink(now);
            repository.AddHistory(ProductLinkHistory.Create(
                link.Id,
                ProductLinkHistoryAction.Unlinked,
                link.MatchRule,
                NormalizeActor(actorUserId),
                now));
            await repository.SaveChangesAsync(cancellationToken);
        }

        var view = await repository.GetCatalogLinkAsync(linkId, cancellationToken);
        return view is null
            ? new ProductLinkOperationResult(ProductLinkOperationStatus.NotFound)
            : new ProductLinkOperationResult(ProductLinkOperationStatus.Success, view);
    }

    public async Task<ProductLinkOperationResult> LinkManuallyAsync(
        Guid wbProductId,
        Guid ozonProductId,
        Guid? actorUserId,
        CancellationToken cancellationToken)
    {
        if (wbProductId == Guid.Empty || ozonProductId == Guid.Empty || wbProductId == ozonProductId)
        {
            return new ProductLinkOperationResult(ProductLinkOperationStatus.InvalidPair);
        }

        var wbProduct = await repository.FindProductAsync(wbProductId, cancellationToken);
        var ozonProduct = await repository.FindProductAsync(ozonProductId, cancellationToken);
        if (wbProduct is null || ozonProduct is null)
        {
            return new ProductLinkOperationResult(ProductLinkOperationStatus.NotFound);
        }

        if (wbProduct.Marketplace != Marketplace.Wb || ozonProduct.Marketplace != Marketplace.Ozon)
        {
            return new ProductLinkOperationResult(ProductLinkOperationStatus.InvalidPair);
        }

        if (await repository.HasActiveLinkAsync(wbProductId, cancellationToken)
            || await repository.HasActiveLinkAsync(ozonProductId, cancellationToken))
        {
            return new ProductLinkOperationResult(ProductLinkOperationStatus.Conflict);
        }

        var now = timeProvider.GetUtcNow();
        var link = ProductLink.CreateManual(wbProductId, ozonProductId, now);
        repository.AddLink(link);
        repository.AddHistory(ProductLinkHistory.Create(
            link.Id,
            ProductLinkHistoryAction.ManualLinked,
            ProductLinkMatchRule.Manual,
            NormalizeActor(actorUserId),
            now));
        try
        {
            await repository.SaveChangesAsync(cancellationToken);
        }
        catch (ProductLinkConflictException)
        {
            return new ProductLinkOperationResult(ProductLinkOperationStatus.Conflict);
        }

        var view = await repository.GetCatalogLinkAsync(link.Id, cancellationToken);
        return view is null
            ? new ProductLinkOperationResult(ProductLinkOperationStatus.NotFound)
            : new ProductLinkOperationResult(ProductLinkOperationStatus.Success, view);
    }

    private static Guid? NormalizeActor(Guid? actorUserId)
        => actorUserId is { } actor && actor != Guid.Empty ? actor : null;

    private static CatalogProduct ToCatalogProduct(Product product)
        => new(
            product.Id,
            product.Marketplace,
            product.ExternalId,
            product.VendorCode,
            product.Title,
            product.Brand,
            product.Category,
            product.Barcodes,
            product.UpdatedAt);
}

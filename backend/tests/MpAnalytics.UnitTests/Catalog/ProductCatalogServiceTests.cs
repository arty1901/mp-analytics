using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Catalog;

namespace MpAnalytics.UnitTests.Catalog;

public sealed class ProductCatalogServiceTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1798286400);
    private static readonly Guid AccountId = Guid.CreateVersion7();
    private static readonly Guid ActorId = Guid.CreateVersion7();

    [Fact]
    public async Task AutoMatchAsync_CreatesSuggestedLinksWithHistory()
    {
        var repository = new FakeProductLinkRepository();
        var wb = AddProduct(repository, Marketplace.Wb, "A-1", null);
        var ozon = AddProduct(repository, Marketplace.Ozon, " a-1 ", null);
        AddProduct(repository, Marketplace.Wb, "UNMATCHED", null);
        var service = CreateService(repository);

        var result = await service.AutoMatchAsync(CancellationToken.None);

        Assert.Equal(1, result.Suggested);
        Assert.Equal(0, result.AmbiguousSkipped);
        Assert.Equal(0, result.DismissedSkipped);
        var link = Assert.Single(repository.Links);
        Assert.Equal(wb.Id, link.WbProductId);
        Assert.Equal(ozon.Id, link.OzonProductId);
        Assert.Equal(ProductLinkStatus.Suggested, link.Status);
        Assert.Equal(ProductLinkMatchRule.VendorCode, link.MatchRule);
        var history = Assert.Single(repository.History);
        Assert.Equal(link.Id, history.LinkId);
        Assert.Equal(ProductLinkHistoryAction.Suggested, history.Action);
        Assert.Equal(ProductLinkMatchRule.VendorCode, history.MatchRule);
        Assert.Null(history.ActorUserId);
        Assert.Equal(Now, history.CreatedAt);
    }

    [Fact]
    public async Task AutoMatchAsync_ExcludesActivelyLinkedProducts()
    {
        var repository = new FakeProductLinkRepository();
        var wb = AddProduct(repository, Marketplace.Wb, "A-1", null);
        var ozon = AddProduct(repository, Marketplace.Ozon, "A-1", null);
        repository.Links.Add(ProductLink.CreateManual(wb.Id, ozon.Id, Now.AddHours(-1)));
        var service = CreateService(repository);

        var result = await service.AutoMatchAsync(CancellationToken.None);

        Assert.Equal(0, result.Suggested);
        Assert.Single(repository.Links);
        Assert.Empty(repository.History);
    }

    [Fact]
    public async Task AutoMatchAsync_DismissedPair_IsNotSuggestedAgain()
    {
        var repository = new FakeProductLinkRepository();
        var wb = AddProduct(repository, Marketplace.Wb, "A-1", null);
        var ozon = AddProduct(repository, Marketplace.Ozon, "A-1", null);
        var unlinked = ProductLink.CreateSuggested(wb.Id, ozon.Id, ProductLinkMatchRule.VendorCode, Now.AddHours(-2));
        unlinked.Unlink(Now.AddHours(-1));
        repository.Links.Add(unlinked);
        var service = CreateService(repository);

        var result = await service.AutoMatchAsync(CancellationToken.None);

        Assert.Equal(0, result.Suggested);
        Assert.Equal(1, result.DismissedSkipped);
        Assert.Single(repository.Links);
        Assert.Empty(repository.History);
    }

    [Fact]
    public async Task AutoMatchAsync_SecondRun_DoesNotDuplicateSuggestions()
    {
        var repository = new FakeProductLinkRepository();
        AddProduct(repository, Marketplace.Wb, "A-1", null);
        AddProduct(repository, Marketplace.Ozon, "A-1", null);
        var service = CreateService(repository);

        var first = await service.AutoMatchAsync(CancellationToken.None);
        var second = await service.AutoMatchAsync(CancellationToken.None);

        Assert.Equal(1, first.Suggested);
        Assert.Equal(0, second.Suggested);
        Assert.Single(repository.Links);
        Assert.Single(repository.History);
    }

    [Fact]
    public async Task GetLinksAsync_WithoutStatus_ReturnsOnlyActiveLinks()
    {
        var repository = new FakeProductLinkRepository();
        var wb1 = AddProduct(repository, Marketplace.Wb, "A-1", null);
        var ozon1 = AddProduct(repository, Marketplace.Ozon, "A-1", null);
        var wb2 = AddProduct(repository, Marketplace.Wb, "A-2", null);
        var ozon2 = AddProduct(repository, Marketplace.Ozon, "A-2", null);
        var suggested = ProductLink.CreateSuggested(wb1.Id, ozon1.Id, ProductLinkMatchRule.VendorCode, Now);
        var confirmed = ProductLink.CreateManual(wb2.Id, ozon2.Id, Now);
        var unlinked = ProductLink.CreateSuggested(wb1.Id, ozon2.Id, ProductLinkMatchRule.Barcode, Now);
        unlinked.Unlink(Now);
        repository.Links.AddRange([suggested, confirmed, unlinked]);
        var service = CreateService(repository);

        var active = await service.GetLinksAsync(status: null, CancellationToken.None);
        var onlyConfirmed = await service.GetLinksAsync(ProductLinkStatus.Confirmed, CancellationToken.None);
        var onlyUnlinked = await service.GetLinksAsync(ProductLinkStatus.Unlinked, CancellationToken.None);

        Assert.Equal(2, active.Count);
        Assert.Contains(active, link => link.Id == suggested.Id);
        Assert.Contains(active, link => link.Id == confirmed.Id);
        Assert.Equal(confirmed.Id, Assert.Single(onlyConfirmed).Id);
        Assert.Equal(unlinked.Id, Assert.Single(onlyUnlinked).Id);
        Assert.Equal("A-1", active.Single(link => link.Id == suggested.Id).WbProduct.VendorCode);
        Assert.Equal(Marketplace.Ozon, active.Single(link => link.Id == suggested.Id).OzonProduct.Marketplace);
    }

    [Fact]
    public async Task GetUnmatchedAsync_ReturnsProductsWithoutActiveLinks()
    {
        var repository = new FakeProductLinkRepository();
        var wbLinked = AddProduct(repository, Marketplace.Wb, "LINKED", null);
        var wbUnmatched = AddProduct(repository, Marketplace.Wb, "FREE", null);
        var ozonLinked = AddProduct(repository, Marketplace.Ozon, "LINKED", null);
        var ozonUnmatched = AddProduct(repository, Marketplace.Ozon, "FREE-OZON", null);
        var suggested = ProductLink.CreateSuggested(
            wbLinked.Id,
            ozonLinked.Id,
            ProductLinkMatchRule.VendorCode,
            Now);
        repository.Links.Add(suggested);
        var service = CreateService(repository);

        var unmatched = await service.GetUnmatchedAsync(CancellationToken.None);

        Assert.Equal(wbUnmatched.Id, Assert.Single(unmatched.Wb).Id);
        Assert.Equal(ozonUnmatched.Id, Assert.Single(unmatched.Ozon).Id);

        suggested.Unlink(Now.AddMinutes(1));
        var afterUnlink = await service.GetUnmatchedAsync(CancellationToken.None);
        Assert.Contains(afterUnlink.Wb, product => product.Id == wbLinked.Id);
        Assert.Contains(afterUnlink.Ozon, product => product.Id == ozonLinked.Id);
    }

    [Fact]
    public async Task ConfirmLinkAsync_SuggestedLink_ConfirmsAndRecordsHistoryWithActor()
    {
        var repository = new FakeProductLinkRepository();
        var wb = AddProduct(repository, Marketplace.Wb, "A-1", null);
        var ozon = AddProduct(repository, Marketplace.Ozon, "A-1", null);
        var link = ProductLink.CreateSuggested(wb.Id, ozon.Id, ProductLinkMatchRule.VendorCode, Now.AddMinutes(-1));
        repository.Links.Add(link);
        var service = CreateService(repository);

        var result = await service.ConfirmLinkAsync(link.Id, ActorId, CancellationToken.None);

        Assert.Equal(ProductLinkOperationStatus.Success, result.Status);
        Assert.NotNull(result.Link);
        Assert.Equal(ProductLinkStatus.Confirmed, result.Link.Status);
        Assert.Equal(ProductLinkMatchRule.VendorCode, result.Link.MatchRule);
        Assert.Equal(Now, result.Link.ConfirmedAt);
        var history = Assert.Single(repository.History);
        Assert.Equal(ProductLinkHistoryAction.Confirmed, history.Action);
        Assert.Equal(ProductLinkMatchRule.VendorCode, history.MatchRule);
        Assert.Equal(ActorId, history.ActorUserId);
        Assert.Equal(Now, history.CreatedAt);
    }

    [Fact]
    public async Task ConfirmLinkAsync_AlreadyConfirmed_IsIdempotentWithoutNewHistory()
    {
        var repository = new FakeProductLinkRepository();
        var wb = AddProduct(repository, Marketplace.Wb, "A-1", null);
        var ozon = AddProduct(repository, Marketplace.Ozon, "A-1", null);
        var link = ProductLink.CreateSuggested(wb.Id, ozon.Id, ProductLinkMatchRule.VendorCode, Now.AddMinutes(-1));
        repository.Links.Add(link);
        var service = CreateService(repository);

        await service.ConfirmLinkAsync(link.Id, ActorId, CancellationToken.None);
        var second = await service.ConfirmLinkAsync(link.Id, ActorId, CancellationToken.None);

        Assert.Equal(ProductLinkOperationStatus.Success, second.Status);
        Assert.Equal(ProductLinkStatus.Confirmed, second.Link!.Status);
        Assert.Single(repository.History);
    }

    [Fact]
    public async Task ConfirmLinkAsync_UnlinkedLink_ReturnsConflict()
    {
        var repository = new FakeProductLinkRepository();
        var wb = AddProduct(repository, Marketplace.Wb, "A-1", null);
        var ozon = AddProduct(repository, Marketplace.Ozon, "A-1", null);
        var link = ProductLink.CreateSuggested(wb.Id, ozon.Id, ProductLinkMatchRule.VendorCode, Now.AddMinutes(-2));
        link.Unlink(Now.AddMinutes(-1));
        repository.Links.Add(link);
        var service = CreateService(repository);

        var result = await service.ConfirmLinkAsync(link.Id, ActorId, CancellationToken.None);

        Assert.Equal(ProductLinkOperationStatus.Conflict, result.Status);
        Assert.Null(result.Link);
        Assert.Empty(repository.History);
    }

    [Fact]
    public async Task ConfirmLinkAsync_NotFound_ReturnsNotFound()
    {
        var service = CreateService(new FakeProductLinkRepository());

        var result = await service.ConfirmLinkAsync(Guid.CreateVersion7(), ActorId, CancellationToken.None);

        Assert.Equal(ProductLinkOperationStatus.NotFound, result.Status);
    }

    [Fact]
    public async Task UnlinkAsync_ActiveLink_UnlinksAndRecordsHistory()
    {
        var repository = new FakeProductLinkRepository();
        var wb = AddProduct(repository, Marketplace.Wb, "A-1", null);
        var ozon = AddProduct(repository, Marketplace.Ozon, "A-1", null);
        var link = ProductLink.CreateManual(wb.Id, ozon.Id, Now.AddMinutes(-5));
        repository.Links.Add(link);
        var service = CreateService(repository);

        var result = await service.UnlinkAsync(link.Id, ActorId, CancellationToken.None);

        Assert.Equal(ProductLinkOperationStatus.Success, result.Status);
        Assert.Equal(ProductLinkStatus.Unlinked, result.Link!.Status);
        var history = Assert.Single(repository.History);
        Assert.Equal(ProductLinkHistoryAction.Unlinked, history.Action);
        Assert.Equal(ProductLinkMatchRule.Manual, history.MatchRule);
        Assert.Equal(ActorId, history.ActorUserId);
    }

    [Fact]
    public async Task UnlinkAsync_AlreadyUnlinked_IsIdempotentWithoutNewHistory()
    {
        var repository = new FakeProductLinkRepository();
        var wb = AddProduct(repository, Marketplace.Wb, "A-1", null);
        var ozon = AddProduct(repository, Marketplace.Ozon, "A-1", null);
        var link = ProductLink.CreateManual(wb.Id, ozon.Id, Now.AddMinutes(-5));
        link.Unlink(Now.AddMinutes(-1));
        repository.Links.Add(link);
        var service = CreateService(repository);

        var result = await service.UnlinkAsync(link.Id, ActorId, CancellationToken.None);

        Assert.Equal(ProductLinkOperationStatus.Success, result.Status);
        Assert.Equal(ProductLinkStatus.Unlinked, result.Link!.Status);
        Assert.Empty(repository.History);
    }

    [Fact]
    public async Task UnlinkAsync_NotFound_ReturnsNotFound()
    {
        var service = CreateService(new FakeProductLinkRepository());

        var result = await service.UnlinkAsync(Guid.CreateVersion7(), ActorId, CancellationToken.None);

        Assert.Equal(ProductLinkOperationStatus.NotFound, result.Status);
    }

    [Fact]
    public async Task LinkManuallyAsync_ValidPair_CreatesConfirmedLinkWithHistory()
    {
        var repository = new FakeProductLinkRepository();
        var wb = AddProduct(repository, Marketplace.Wb, "A-1", null);
        var ozon = AddProduct(repository, Marketplace.Ozon, "B-1", null);
        var service = CreateService(repository);

        var result = await service.LinkManuallyAsync(wb.Id, ozon.Id, ActorId, CancellationToken.None);

        Assert.Equal(ProductLinkOperationStatus.Success, result.Status);
        Assert.NotNull(result.Link);
        Assert.Equal(ProductLinkStatus.Confirmed, result.Link.Status);
        Assert.Equal(ProductLinkMatchRule.Manual, result.Link.MatchRule);
        Assert.Equal(Now, result.Link.ConfirmedAt);
        Assert.Equal(wb.Id, result.Link.WbProduct.Id);
        Assert.Equal(ozon.Id, result.Link.OzonProduct.Id);
        var history = Assert.Single(repository.History);
        Assert.Equal(ProductLinkHistoryAction.ManualLinked, history.Action);
        Assert.Equal(ProductLinkMatchRule.Manual, history.MatchRule);
        Assert.Equal(ActorId, history.ActorUserId);
    }

    [Fact]
    public async Task LinkManuallyAsync_MissingProduct_ReturnsNotFound()
    {
        var repository = new FakeProductLinkRepository();
        var wb = AddProduct(repository, Marketplace.Wb, "A-1", null);
        var ozon = AddProduct(repository, Marketplace.Ozon, "B-1", null);
        var service = CreateService(repository);

        var result = await service.LinkManuallyAsync(wb.Id, Guid.CreateVersion7(), ActorId, CancellationToken.None);

        Assert.Equal(ProductLinkOperationStatus.NotFound, result.Status);
        Assert.Empty(repository.Links);
    }

    [Fact]
    public async Task LinkManuallyAsync_WrongMarketplacesOrSameProduct_ReturnsInvalidPair()
    {
        var repository = new FakeProductLinkRepository();
        var wb1 = AddProduct(repository, Marketplace.Wb, "A-1", null);
        var wb2 = AddProduct(repository, Marketplace.Wb, "A-2", null);
        var ozon = AddProduct(repository, Marketplace.Ozon, "B-1", null);
        var service = CreateService(repository);

        Assert.Equal(
            ProductLinkOperationStatus.InvalidPair,
            (await service.LinkManuallyAsync(wb1.Id, wb2.Id, ActorId, CancellationToken.None)).Status);
        Assert.Equal(
            ProductLinkOperationStatus.InvalidPair,
            (await service.LinkManuallyAsync(ozon.Id, wb1.Id, ActorId, CancellationToken.None)).Status);
        Assert.Equal(
            ProductLinkOperationStatus.InvalidPair,
            (await service.LinkManuallyAsync(wb1.Id, wb1.Id, ActorId, CancellationToken.None)).Status);
        Assert.Equal(
            ProductLinkOperationStatus.InvalidPair,
            (await service.LinkManuallyAsync(Guid.Empty, ozon.Id, ActorId, CancellationToken.None)).Status);
        Assert.Empty(repository.Links);
    }

    [Fact]
    public async Task LinkManuallyAsync_WhenProductAlreadyLinked_ReturnsConflict()
    {
        var repository = new FakeProductLinkRepository();
        var wb1 = AddProduct(repository, Marketplace.Wb, "A-1", null);
        var wb2 = AddProduct(repository, Marketplace.Wb, "A-2", null);
        var ozon1 = AddProduct(repository, Marketplace.Ozon, "B-1", null);
        var ozon2 = AddProduct(repository, Marketplace.Ozon, "B-2", null);
        repository.Links.Add(ProductLink.CreateSuggested(wb1.Id, ozon1.Id, ProductLinkMatchRule.VendorCode, Now));
        var service = CreateService(repository);

        var byWb = await service.LinkManuallyAsync(wb1.Id, ozon2.Id, ActorId, CancellationToken.None);
        var byOzon = await service.LinkManuallyAsync(wb2.Id, ozon1.Id, ActorId, CancellationToken.None);

        Assert.Equal(ProductLinkOperationStatus.Conflict, byWb.Status);
        Assert.Equal(ProductLinkOperationStatus.Conflict, byOzon.Status);
        Assert.Single(repository.Links);
        Assert.Empty(repository.History);
    }

    [Fact]
    public async Task LinkManuallyAsync_AfterUnlink_CreatesNewConfirmedLink()
    {
        var repository = new FakeProductLinkRepository();
        var wb = AddProduct(repository, Marketplace.Wb, "A-1", null);
        var ozon = AddProduct(repository, Marketplace.Ozon, "B-1", null);
        var unlinked = ProductLink.CreateSuggested(wb.Id, ozon.Id, ProductLinkMatchRule.VendorCode, Now.AddHours(-2));
        unlinked.Unlink(Now.AddHours(-1));
        repository.Links.Add(unlinked);
        var service = CreateService(repository);

        var result = await service.LinkManuallyAsync(wb.Id, ozon.Id, ActorId, CancellationToken.None);

        Assert.Equal(ProductLinkOperationStatus.Success, result.Status);
        Assert.NotEqual(unlinked.Id, result.Link!.Id);
        Assert.Equal(2, repository.Links.Count);
        Assert.Equal(ProductLinkStatus.Confirmed, result.Link.Status);
    }

    [Fact]
    public async Task LinkManuallyAsync_WhenSaveConflicts_ReturnsConflict()
    {
        var repository = new FakeProductLinkRepository { ThrowConflictOnSave = true };
        var wb = AddProduct(repository, Marketplace.Wb, "A-1", null);
        var ozon = AddProduct(repository, Marketplace.Ozon, "B-1", null);
        var service = CreateService(repository);

        var result = await service.LinkManuallyAsync(wb.Id, ozon.Id, ActorId, CancellationToken.None);

        Assert.Equal(ProductLinkOperationStatus.Conflict, result.Status);
        Assert.Null(result.Link);
    }

    [Fact]
    public async Task GetHistoryAsync_UnknownLink_ReturnsNotFound()
    {
        var service = CreateService(new FakeProductLinkRepository());

        var result = await service.GetHistoryAsync(Guid.CreateVersion7(), CancellationToken.None);

        Assert.False(result.Found);
        Assert.Empty(result.History);
    }

    [Fact]
    public async Task GetHistoryAsync_ReturnsChronologicalHistoryEntries()
    {
        var repository = new FakeProductLinkRepository();
        var wb = AddProduct(repository, Marketplace.Wb, "A-1", null);
        var ozon = AddProduct(repository, Marketplace.Ozon, "A-1", null);
        var link = ProductLink.CreateSuggested(wb.Id, ozon.Id, ProductLinkMatchRule.VendorCode, Now.AddMinutes(-10));
        repository.Links.Add(link);
        var service = CreateService(repository);
        await service.ConfirmLinkAsync(link.Id, ActorId, CancellationToken.None);
        await service.UnlinkAsync(link.Id, ActorId, CancellationToken.None);

        var result = await service.GetHistoryAsync(link.Id, CancellationToken.None);

        Assert.True(result.Found);
        Assert.Equal(
            [ProductLinkHistoryAction.Confirmed, ProductLinkHistoryAction.Unlinked],
            result.History.Select(entry => entry.Action));
        Assert.All(result.History, entry => Assert.Equal(link.Id, entry.LinkId));
    }

    private static ProductCatalogService CreateService(FakeProductLinkRepository repository)
        => new(repository, new FixedTimeProvider(Now));

    private static Product AddProduct(
        FakeProductLinkRepository repository,
        Marketplace marketplace,
        string? vendorCode,
        string? barcode)
    {
        var product = Product.Create(
            AccountId,
            marketplace,
            Guid.NewGuid().ToString("N"),
            vendorCode,
            barcode is null ? null : [barcode],
            "Test product",
            "Test",
            "Test",
            Now.AddDays(-1));
        repository.Products.Add(product);
        return product;
    }

    private sealed class FakeProductLinkRepository : IProductLinkRepository
    {
        public List<Product> Products { get; } = [];

        public List<ProductLink> Links { get; } = [];

        public List<ProductLinkHistory> History { get; } = [];

        public bool ThrowConflictOnSave { get; init; }

        public Task<IReadOnlyList<Product>> GetProductsAsync(CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<Product>>(Products.ToList());

        public Task<IReadOnlySet<Guid>> GetActivelyLinkedProductIdsAsync(CancellationToken cancellationToken)
        {
            var ids = new HashSet<Guid>();
            foreach (var link in Links.Where(link => link.IsActive))
            {
                ids.Add(link.WbProductId);
                ids.Add(link.OzonProductId);
            }

            return Task.FromResult<IReadOnlySet<Guid>>(ids);
        }

        public Task<IReadOnlySet<ProductLinkPair>> GetUnlinkedPairsAsync(CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlySet<ProductLinkPair>>(
                Links.Where(link => link.Status == ProductLinkStatus.Unlinked)
                    .Select(link => new ProductLinkPair(link.WbProductId, link.OzonProductId))
                    .ToHashSet());

        public Task<Product?> FindProductAsync(Guid productId, CancellationToken cancellationToken)
            => Task.FromResult(Products.FirstOrDefault(product => product.Id == productId));

        public Task<ProductLink?> FindLinkAsync(Guid linkId, CancellationToken cancellationToken)
            => Task.FromResult(Links.FirstOrDefault(link => link.Id == linkId));

        public Task<bool> HasActiveLinkAsync(Guid productId, CancellationToken cancellationToken)
            => Task.FromResult(Links.Any(link => link.IsActive
                && (link.WbProductId == productId || link.OzonProductId == productId)));

        public Task<CatalogLink?> GetCatalogLinkAsync(Guid linkId, CancellationToken cancellationToken)
        {
            var link = Links.FirstOrDefault(candidate => candidate.Id == linkId);
            return Task.FromResult(link is null ? null : ToCatalogLink(link));
        }

        public Task<IReadOnlyList<CatalogLink>> GetCatalogLinksAsync(
            ProductLinkStatus? status,
            CancellationToken cancellationToken)
        {
            var query = status is null
                ? Links.Where(link => link.IsActive)
                : Links.Where(link => link.Status == status.Value);
            return Task.FromResult<IReadOnlyList<CatalogLink>>(
                query.OrderByDescending(link => link.UpdatedAt).Select(ToCatalogLink).ToList());
        }

        public Task<IReadOnlyList<ProductLinkHistoryEntry>> GetHistoryAsync(
            Guid linkId,
            CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ProductLinkHistoryEntry>>(
                History.Where(entry => entry.LinkId == linkId)
                    .Select(entry => new ProductLinkHistoryEntry(
                        entry.Id,
                        entry.LinkId,
                        entry.Action,
                        entry.MatchRule,
                        entry.ActorUserId,
                        entry.CreatedAt))
                    .ToList());

        public void AddLink(ProductLink link) => Links.Add(link);

        public void AddHistory(ProductLinkHistory history) => History.Add(history);

        public Task SaveChangesAsync(CancellationToken cancellationToken)
            => ThrowConflictOnSave
                ? throw new ProductLinkConflictException("conflict")
                : Task.CompletedTask;

        private CatalogLink ToCatalogLink(ProductLink link)
        {
            var wb = Products.Single(product => product.Id == link.WbProductId);
            var ozon = Products.Single(product => product.Id == link.OzonProductId);
            return new CatalogLink(
                link.Id,
                link.Status,
                link.MatchRule,
                ToCatalogProduct(wb),
                ToCatalogProduct(ozon),
                link.CreatedAt,
                link.UpdatedAt,
                link.ConfirmedAt);
        }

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
}

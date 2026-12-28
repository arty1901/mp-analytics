using Microsoft.EntityFrameworkCore;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Metrics;

namespace MpAnalytics.Infrastructure.Persistence;

public sealed class AnalyticsRepository(AppDbContext dbContext) :
    IFunnelRepository,
    IReviewsRepository,
    ISearchRepository,
    IFinanceRepository,
    ISuppliesRepository,
    IPricesRepository
{
    async Task<FunnelFacts> IFunnelRepository.GetFactsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        Marketplace? marketplace,
        CancellationToken cancellationToken)
        => await GetFunnelFactsAsync(fromDate, toDate, marketplace, cancellationToken);

    private async Task<FunnelFacts> GetFunnelFactsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        Marketplace? marketplace,
        CancellationToken cancellationToken)
    {
        var rows = await (
            from row in dbContext.FunnelDaily.AsNoTracking()
            join product in dbContext.Products.AsNoTracking()
                on row.ProductId equals (Guid?)product.Id into productGroup
            from product in productGroup.DefaultIfEmpty()
            where row.StatDate >= fromDate
                && row.StatDate <= toDate
                && (marketplace == null || row.Marketplace == marketplace)
            select new
            {
                row.StatDate,
                row.Marketplace,
                row.ProductId,
                row.ProductExternalId,
                VendorCode = row.VendorCode ?? (product != null ? product.VendorCode : null),
                Title = row.Title ?? (product != null ? product.Title : null),
                Category = row.Category ?? (product != null ? product.Category : null),
                row.Views,
                row.AddToCart,
                row.Orders,
                row.Buyouts,
            }).ToListAsync(cancellationToken);
        return new FunnelFacts(rows
            .Select(row => new FunnelFact(
                row.StatDate,
                row.Marketplace,
                row.ProductId,
                row.ProductExternalId,
                row.VendorCode,
                row.Title,
                row.Category,
                row.Views,
                row.AddToCart,
                row.Orders,
                row.Buyouts))
            .ToList());
    }

    async Task<ReviewsFacts> IReviewsRepository.GetFactsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        Marketplace? marketplace,
        CancellationToken cancellationToken)
        => await GetReviewsFactsAsync(fromDate, toDate, marketplace, cancellationToken);

    private async Task<ReviewsFacts> GetReviewsFactsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        Marketplace? marketplace,
        CancellationToken cancellationToken)
    {
        var startUtc = MoscowTime.DayStartUtc(fromDate);
        var endUtc = MoscowTime.DayEndUtcExclusive(toDate);
        var reviewRows = await (
            from row in dbContext.Reviews.AsNoTracking()
            join product in dbContext.Products.AsNoTracking()
                on row.ProductId equals (Guid?)product.Id into productGroup
            from product in productGroup.DefaultIfEmpty()
            where row.CreatedAt >= startUtc
                && row.CreatedAt < endUtc
                && (marketplace == null || row.Marketplace == marketplace)
            select new
            {
                row.ProductId,
                row.Marketplace,
                row.ExternalId,
                row.ProductExternalId,
                VendorCode = row.VendorCode ?? (product != null ? product.VendorCode : null),
                Title = row.Title ?? (product != null ? product.Title : null),
                Category = row.Category ?? (product != null ? product.Category : null),
                row.Rating,
                row.Text,
                row.CreatedAt,
                row.RespondedAt,
            }).ToListAsync(cancellationToken);
        var reviews = reviewRows
            .Select(row => new ReviewFact(
                row.ProductId,
                row.Marketplace,
                row.ExternalId,
                row.ProductExternalId,
                row.VendorCode,
                row.Title,
                row.Category,
                row.Rating,
                row.Text,
                row.CreatedAt,
                row.RespondedAt))
            .ToList();

        var questionRows = await (
            from row in dbContext.Questions.AsNoTracking()
            join product in dbContext.Products.AsNoTracking()
                on row.ProductId equals (Guid?)product.Id into productGroup
            from product in productGroup.DefaultIfEmpty()
            where row.CreatedAt >= startUtc
                && row.CreatedAt < endUtc
                && (marketplace == null || row.Marketplace == marketplace)
            select new
            {
                row.ProductId,
                row.Marketplace,
                row.ExternalId,
                row.ProductExternalId,
                VendorCode = row.VendorCode ?? (product != null ? product.VendorCode : null),
                Title = row.Title ?? (product != null ? product.Title : null),
                Category = row.Category ?? (product != null ? product.Category : null),
                row.Text,
                row.CreatedAt,
                row.AnsweredAt,
            }).ToListAsync(cancellationToken);
        var questions = questionRows
            .Select(row => new QuestionFact(
                row.ProductId,
                row.Marketplace,
                row.ExternalId,
                row.ProductExternalId,
                row.VendorCode,
                row.Title,
                row.Category,
                row.Text,
                row.CreatedAt,
                row.AnsweredAt))
            .ToList();
        return new ReviewsFacts(reviews, questions);
    }

    async Task<SearchFacts> ISearchRepository.GetFactsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        Marketplace? marketplace,
        CancellationToken cancellationToken)
        => await GetSearchFactsAsync(fromDate, toDate, marketplace, cancellationToken);

    private async Task<SearchFacts> GetSearchFactsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        Marketplace? marketplace,
        CancellationToken cancellationToken)
    {
        var rows = await (
            from row in dbContext.SearchQueriesDaily.AsNoTracking()
            join product in dbContext.Products.AsNoTracking()
                on row.ProductId equals (Guid?)product.Id into productGroup
            from product in productGroup.DefaultIfEmpty()
            where row.StatDate >= fromDate
                && row.StatDate <= toDate
                && (marketplace == null || row.Marketplace == marketplace)
            select new
            {
                row.StatDate,
                row.Marketplace,
                row.QueryText,
                row.ProductId,
                row.ProductExternalId,
                VendorCode = row.VendorCode ?? (product != null ? product.VendorCode : null),
                Title = row.Title ?? (product != null ? product.Title : null),
                Category = row.Category ?? (product != null ? product.Category : null),
                row.Position,
                row.Impressions,
                row.Clicks,
                row.Orders,
                row.Revenue,
            }).ToListAsync(cancellationToken);
        return new SearchFacts(rows
            .Select(row => new SearchQueryFact(
                row.StatDate,
                row.Marketplace,
                row.QueryText,
                row.ProductId,
                row.ProductExternalId,
                row.VendorCode,
                row.Title,
                row.Category,
                row.Position,
                row.Impressions,
                row.Clicks,
                row.Orders,
                row.Revenue))
            .ToList());
    }

    async Task<FinanceFacts> IFinanceRepository.GetFactsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        Marketplace? marketplace,
        CancellationToken cancellationToken)
        => await GetFinanceFactsAsync(fromDate, toDate, marketplace, cancellationToken);

    private async Task<FinanceFacts> GetFinanceFactsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        Marketplace? marketplace,
        CancellationToken cancellationToken)
    {
        var startUtc = MoscowTime.DayStartUtc(fromDate);
        var endUtc = MoscowTime.DayEndUtcExclusive(toDate);
        var rows = await (
            from row in dbContext.FinanceOperations.AsNoTracking()
            join product in dbContext.Products.AsNoTracking()
                on row.ProductId equals (Guid?)product.Id into productGroup
            from product in productGroup.DefaultIfEmpty()
            where row.OperationDate >= startUtc
                && row.OperationDate < endUtc
                && (marketplace == null || row.Marketplace == marketplace)
            select new
            {
                row.AccountId,
                row.ProductId,
                row.Marketplace,
                row.ExternalId,
                row.OperationDate,
                row.OperationType,
                row.OrderNumber,
                row.ProductExternalId,
                VendorCode = row.VendorCode ?? (product != null ? product.VendorCode : null),
                Title = row.Title ?? (product != null ? product.Title : null),
                Category = row.Category ?? (product != null ? product.Category : null),
                row.Amount,
                row.Description,
            }).ToListAsync(cancellationToken);
        return new FinanceFacts(rows
            .Select(row => new FinanceOperationFact(
                row.ProductId,
                row.Marketplace,
                row.ExternalId,
                row.OperationDate,
                row.OperationType,
                row.OrderNumber,
                row.ProductExternalId,
                row.VendorCode,
                row.Title,
                row.Category,
                row.Amount,
                row.Description,
                row.AccountId))
            .ToList());
    }

    async Task<SuppliesFacts> ISuppliesRepository.GetFactsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        Marketplace? marketplace,
        CancellationToken cancellationToken)
        => await GetSuppliesFactsAsync(fromDate, toDate, marketplace, cancellationToken);

    private async Task<SuppliesFacts> GetSuppliesFactsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        Marketplace? marketplace,
        CancellationToken cancellationToken)
    {
        var startUtc = MoscowTime.DayStartUtc(fromDate);
        var endUtc = MoscowTime.DayEndUtcExclusive(toDate);
        var rows = await dbContext.Supplies
            .AsNoTracking()
            .Where(row => row.PlannedAt >= startUtc
                && row.PlannedAt < endUtc
                && (marketplace == null || row.Marketplace == marketplace))
            .Select(row => new
            {
                row.Marketplace,
                row.ExternalId,
                row.Number,
                row.Status,
                row.WarehouseName,
                row.PlannedAt,
                row.ShippedAt,
                row.AcceptedAt,
                row.PlannedUnits,
                row.AcceptedUnits,
                row.RejectedUnits,
            })
            .ToListAsync(cancellationToken);
        return new SuppliesFacts(rows
            .Select(row => new SupplyFact(
                row.Marketplace,
                row.ExternalId,
                row.Number,
                row.Status,
                row.WarehouseName,
                row.PlannedAt,
                row.ShippedAt,
                row.AcceptedAt,
                row.PlannedUnits,
                row.AcceptedUnits,
                row.RejectedUnits))
            .ToList());
    }

    async Task<PricesFacts> IPricesRepository.GetFactsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        Marketplace? marketplace,
        CancellationToken cancellationToken)
        => await GetPricesFactsAsync(fromDate, toDate, marketplace, cancellationToken);

    private async Task<PricesFacts> GetPricesFactsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        Marketplace? marketplace,
        CancellationToken cancellationToken)
    {
        var startUtc = MoscowTime.DayStartUtc(fromDate);
        var endUtc = MoscowTime.DayEndUtcExclusive(toDate);
        var snapshotRows = await (
            from snapshot in dbContext.PriceSnapshots.AsNoTracking()
            join product in dbContext.Products.AsNoTracking()
                on snapshot.ProductId equals product.Id
            where snapshot.CapturedAt >= startUtc
                && snapshot.CapturedAt < endUtc
                && (marketplace == null || product.Marketplace == marketplace)
            select new
            {
                snapshot.CapturedAt,
                product.Marketplace,
                snapshot.ProductId,
                product.ExternalId,
                product.VendorCode,
                product.Title,
                product.Category,
                snapshot.Price,
                snapshot.DiscountPercent,
                snapshot.FinalPrice,
            }).ToListAsync(cancellationToken);
        var snapshots = snapshotRows
            .Select(row => new PriceSnapshotFact(
                row.CapturedAt,
                row.Marketplace,
                row.ProductId,
                row.ExternalId,
                row.VendorCode,
                row.Title,
                row.Category,
                row.Price,
                row.DiscountPercent,
                row.FinalPrice))
            .ToList();

        var competitorRows = await (
            from row in dbContext.CompetitorPrices.AsNoTracking()
            join product in dbContext.Products.AsNoTracking()
                on row.ProductId equals (Guid?)product.Id into productGroup
            from product in productGroup.DefaultIfEmpty()
            where row.ObservedDate >= fromDate
                && row.ObservedDate <= toDate
                && (marketplace == null || row.Marketplace == marketplace)
            select new
            {
                row.ObservedDate,
                row.Marketplace,
                row.ProductId,
                row.ProductExternalId,
                VendorCode = row.VendorCode ?? (product != null ? product.VendorCode : null),
                Title = row.Title ?? (product != null ? product.Title : null),
                Category = row.Category ?? (product != null ? product.Category : null),
                row.CompetitorName,
                row.OwnPrice,
                row.CompetitorPriceValue,
            }).ToListAsync(cancellationToken);
        var competitors = competitorRows
            .Select(row => new CompetitorPriceFact(
                row.ObservedDate,
                row.Marketplace,
                row.ProductId,
                row.ProductExternalId,
                row.VendorCode,
                row.Title,
                row.Category,
                row.CompetitorName,
                row.OwnPrice,
                row.CompetitorPriceValue))
            .ToList();
        return new PricesFacts(snapshots, competitors);
    }
}

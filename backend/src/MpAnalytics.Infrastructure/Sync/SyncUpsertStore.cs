using Microsoft.EntityFrameworkCore;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Ads;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Catalog;
using MpAnalytics.Core.Orders;
using MpAnalytics.Core.Sales;
using MpAnalytics.Core.Sync;
using MpAnalytics.Infrastructure.Persistence;

namespace MpAnalytics.Infrastructure.Sync;

internal sealed record ProductSyncData(
    string ExternalId,
    string? VendorCode,
    IReadOnlyList<string> Barcodes,
    string? Title,
    string? Brand,
    string? Category);

internal sealed record ProductRef(string ExternalId, string? VendorCode, string? Barcode);

internal sealed record PriceSyncData(
    string ProductExternalId,
    string? VendorCode,
    decimal Price,
    decimal DiscountPercent,
    decimal FinalPrice,
    string Currency);

internal sealed record StockSyncData(
    string ProductExternalId,
    string? VendorCode,
    string? Barcode,
    string WarehouseName,
    int Quantity);

internal sealed record OrderSyncData(
    string ItemExternalId,
    string OrderNumber,
    string ProductExternalId,
    string? VendorCode,
    string? Barcode,
    int Quantity,
    DateTimeOffset OrderedAt,
    DateTimeOffset LastChangeAt,
    bool IsCanceled,
    DateTimeOffset? CanceledAt,
    decimal TotalPrice,
    decimal DiscountPercent,
    decimal Spp,
    decimal FinishedPrice,
    decimal PriceWithDiscount,
    string? OrderType,
    string? Sticker,
    string? WarehouseName);

internal sealed record SaleSyncData(
    string ExternalId,
    string? OrderNumber,
    string? OrderItemExternalId,
    string ProductExternalId,
    string? VendorCode,
    string? Barcode,
    int Quantity,
    DateTimeOffset SoldAt,
    DateTimeOffset LastChangeAt,
    decimal TotalPrice,
    decimal DiscountPercent,
    decimal Spp,
    decimal FinishedPrice,
    decimal PriceWithDiscount,
    decimal ForPay,
    bool IsStorno,
    string? OrderType,
    string? Sticker,
    string? WarehouseName);

internal sealed record AdStatSyncData(
    DateOnly StatDate,
    string CampaignExternalId,
    string? CampaignName,
    string? ProductExternalId,
    int Impressions,
    int Clicks,
    decimal Spend,
    decimal AttributedRevenue,
    int Orders);

internal sealed class SyncUpsertStore(AppDbContext dbContext)
{
    public async Task<int> UpsertProductsAsync(
        Account account,
        Marketplace marketplace,
        IReadOnlyList<ProductSyncData> products,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (products.Count > 0)
        {
            var externalIds = products
                .Select(product => product.ExternalId)
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            var existing = await dbContext.Products
                .Where(product => product.AccountId == account.Id
                    && product.Marketplace == marketplace
                    && externalIds.Contains(product.ExternalId))
                .ToListAsync(cancellationToken);
            var byExternalId = existing.ToDictionary(product => product.ExternalId, StringComparer.Ordinal);

            foreach (var data in products)
            {
                if (!byExternalId.TryGetValue(data.ExternalId, out var product))
                {
                    product = Product.Create(
                        account.Id,
                        marketplace,
                        data.ExternalId,
                        data.VendorCode,
                        data.Barcodes,
                        data.Title,
                        data.Brand,
                        data.Category,
                        now);
                    dbContext.Products.Add(product);
                    byExternalId[data.ExternalId] = product;
                }
                else
                {
                    product.UpdateDetails(
                        data.VendorCode,
                        data.Barcodes,
                        data.Title,
                        data.Brand,
                        data.Category,
                        now);
                }
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
        return products.Count;
    }

    public async Task<int> UpsertPricesAsync(
        SyncRun run,
        Account account,
        Marketplace marketplace,
        IReadOnlyList<PriceSyncData> prices,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (prices.Count > 0)
        {
            var products = await LoadOrCreateProductsAsync(
                account,
                marketplace,
                prices.Select(price => new ProductRef(price.ProductExternalId, price.VendorCode, null)),
                now,
                cancellationToken);
            var capturedAt = run.StartedAt;
            var productIds = products.Values.Select(product => product.Id).Distinct().ToArray();
            var existing = await dbContext.PriceSnapshots
                .Where(snapshot => snapshot.AccountId == account.Id
                    && snapshot.CapturedAt == capturedAt
                    && productIds.Contains(snapshot.ProductId))
                .ToListAsync(cancellationToken);
            var byProductId = existing.ToDictionary(snapshot => snapshot.ProductId);

            foreach (var price in prices)
            {
                if (!products.TryGetValue(price.ProductExternalId, out var product))
                {
                    continue;
                }

                if (byProductId.TryGetValue(product.Id, out var snapshot))
                {
                    snapshot.Update(price.Price, price.DiscountPercent, price.FinalPrice, price.Currency);
                }
                else
                {
                    snapshot = PriceSnapshot.Create(
                        account.Id,
                        product.Id,
                        price.Price,
                        price.DiscountPercent,
                        price.FinalPrice,
                        price.Currency,
                        capturedAt);
                    dbContext.PriceSnapshots.Add(snapshot);
                    byProductId[product.Id] = snapshot;
                }
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
        return prices.Count;
    }

    public async Task<int> UpsertStocksAsync(
        SyncRun run,
        Account account,
        Marketplace marketplace,
        IReadOnlyList<StockSyncData> stocks,
        DateTimeOffset now,
        CancellationToken cancellationToken)
        => await UpsertStocksAtAsync(
            account,
            marketplace,
            stocks,
            run.StartedAt,
            now,
            cancellationToken);

    public async Task<int> UpsertStockHistoryAsync(
        Account account,
        Marketplace marketplace,
        IReadOnlyList<StockSyncData> stocks,
        DateTimeOffset capturedAt,
        DateTimeOffset now,
        CancellationToken cancellationToken)
        => await UpsertStocksAtAsync(
            account,
            marketplace,
            stocks,
            capturedAt,
            now,
            cancellationToken);

    public async Task<int> UpsertAdStatsAsync(
        Account account,
        Marketplace marketplace,
        IReadOnlyList<AdStatSyncData> stats,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (stats.Count > 0)
        {
            var externalIds = stats
                .Where(stat => !string.IsNullOrWhiteSpace(stat.ProductExternalId))
                .Select(stat => stat.ProductExternalId!.Trim())
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            var existingProducts = new List<(string ExternalId, Guid Id)>();
            if (externalIds.Length > 0)
            {
                var rows = await dbContext.Products
                    .AsNoTracking()
                    .Where(product => product.AccountId == account.Id
                        && product.Marketplace == marketplace
                        && externalIds.Contains(product.ExternalId))
                    .Select(product => new { product.ExternalId, product.Id })
                    .ToListAsync(cancellationToken);
                existingProducts.AddRange(rows.Select(product => (product.ExternalId, product.Id)));
            }

            var productIdsByExternalId = existingProducts
                .ToDictionary(product => product.ExternalId, product => product.Id, StringComparer.Ordinal);

            var aggregated = new Dictionary<(DateOnly Date, string CampaignId, string ProductExternalId), AdStatAccumulator>();
            foreach (var stat in stats)
            {
                var campaignId = stat.CampaignExternalId.Trim();
                if (campaignId.Length == 0)
                {
                    continue;
                }

                var externalId = string.IsNullOrWhiteSpace(stat.ProductExternalId)
                    ? null
                    : stat.ProductExternalId.Trim();
                Guid? productId = null;
                var keyProductId = string.Empty;
                if (externalId is not null && productIdsByExternalId.TryGetValue(externalId, out var matchedProductId))
                {
                    productId = matchedProductId;
                    keyProductId = externalId;
                }

                var key = (stat.StatDate, campaignId, keyProductId);
                if (!aggregated.TryGetValue(key, out var accumulator))
                {
                    accumulator = new AdStatAccumulator();
                    aggregated[key] = accumulator;
                }

                accumulator.Add(
                    stat.CampaignName,
                    productId,
                    stat.Impressions,
                    stat.Clicks,
                    stat.Spend,
                    stat.AttributedRevenue,
                    stat.Orders);
            }

            if (aggregated.Count > 0)
            {
                var dates = aggregated.Keys.Select(key => key.Date).Distinct().ToArray();
                var campaignIds = aggregated.Keys.Select(key => key.CampaignId).Distinct(StringComparer.Ordinal).ToArray();
                var existing = await dbContext.AdStats
                    .Where(stat => stat.AccountId == account.Id
                        && dates.Contains(stat.StatDate)
                        && campaignIds.Contains(stat.CampaignExternalId))
                    .ToListAsync(cancellationToken);
                var byKey = new Dictionary<(DateOnly Date, string CampaignId, string ProductExternalId), AdStatDaily>();
                var duplicates = new List<AdStatDaily>();
                foreach (var stored in existing)
                {
                    var key = (stored.StatDate, stored.CampaignExternalId, stored.ProductExternalId ?? string.Empty);
                    if (!byKey.TryAdd(key, stored))
                    {
                        duplicates.Add(stored);
                    }
                }

                foreach (var (key, accumulator) in aggregated)
                {
                    if (byKey.TryGetValue(key, out var stored))
                    {
                        stored.Update(
                            accumulator.CampaignName ?? stored.CampaignName,
                            accumulator.ProductId,
                            accumulator.Impressions,
                            accumulator.Clicks,
                            accumulator.Spend,
                            accumulator.AttributedRevenue,
                            accumulator.Orders,
                            now);
                    }
                    else
                    {
                        stored = AdStatDaily.Create(
                            account.Id,
                            marketplace,
                            key.Date,
                            key.CampaignId,
                            accumulator.CampaignName,
                            accumulator.ProductId,
                            key.ProductExternalId.Length == 0 ? null : key.ProductExternalId,
                            accumulator.Impressions,
                            accumulator.Clicks,
                            accumulator.Spend,
                            accumulator.AttributedRevenue,
                            accumulator.Orders,
                            now);
                        dbContext.AdStats.Add(stored);
                        byKey[key] = stored;
                    }
                }

                foreach (var duplicate in duplicates)
                {
                    dbContext.AdStats.Remove(duplicate);
                }

                foreach (var (key, stored) in byKey)
                {
                    if (!aggregated.ContainsKey(key))
                    {
                        dbContext.AdStats.Remove(stored);
                    }
                }
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
        return stats.Count;
    }

    private async Task<int> UpsertStocksAtAsync(
        Account account,
        Marketplace marketplace,
        IReadOnlyList<StockSyncData> stocks,
        DateTimeOffset capturedAt,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (stocks.Count > 0)
        {
            var products = await LoadOrCreateProductsAsync(
                account,
                marketplace,
                stocks.Select(stock => new ProductRef(stock.ProductExternalId, stock.VendorCode, stock.Barcode)),
                now,
                cancellationToken);
            var productIds = products.Values.Select(product => product.Id).Distinct().ToArray();
            var existing = await dbContext.StockSnapshots
                .Where(snapshot => snapshot.AccountId == account.Id
                    && snapshot.CapturedAt == capturedAt
                    && productIds.Contains(snapshot.ProductId))
                .ToListAsync(cancellationToken);
            var byKey = existing.ToDictionary(snapshot => (snapshot.ProductId, snapshot.WarehouseName));

            foreach (var stock in stocks)
            {
                if (!products.TryGetValue(stock.ProductExternalId, out var product))
                {
                    continue;
                }

                var key = (product.Id, stock.WarehouseName.Trim());
                if (byKey.TryGetValue(key, out var snapshot))
                {
                    snapshot.UpdateQuantity(stock.Quantity);
                }
                else
                {
                    snapshot = StockSnapshot.Create(
                        account.Id,
                        product.Id,
                        stock.WarehouseName,
                        stock.Quantity,
                        capturedAt);
                    dbContext.StockSnapshots.Add(snapshot);
                    byKey[key] = snapshot;
                }
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
        return stocks.Count;
    }

    public async Task<int> UpsertOrdersAsync(
        Account account,
        Marketplace marketplace,
        IReadOnlyList<OrderSyncData> orders,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (orders.Count > 0)
        {
            var products = await LoadOrCreateProductsAsync(
                account,
                marketplace,
                orders.Select(order => new ProductRef(order.ProductExternalId, order.VendorCode, order.Barcode)),
                now,
                cancellationToken);

            var itemIds = orders
                .Select(order => order.ItemExternalId)
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            var existingItems = await dbContext.OrderItems
                .Where(item => item.AccountId == account.Id && itemIds.Contains(item.ExternalId))
                .ToListAsync(cancellationToken);
            var itemsByExternalId = existingItems.ToDictionary(item => item.ExternalId, StringComparer.Ordinal);

            var orderNumbers = orders
                .Select(order => order.OrderNumber)
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            var existingOrders = await dbContext.Orders
                .Where(order => order.AccountId == account.Id && orderNumbers.Contains(order.ExternalId))
                .ToListAsync(cancellationToken);
            var ordersByNumber = existingOrders.ToDictionary(order => order.ExternalId, StringComparer.Ordinal);

            var existingOrderIds = existingOrders.Select(order => order.Id).ToArray();
            var allItemsForExistingOrders = await dbContext.OrderItems
                .Where(item => existingOrderIds.Contains(item.OrderId))
                .ToListAsync(cancellationToken);
            var itemsByOrderId = allItemsForExistingOrders
                .GroupBy(item => item.OrderId)
                .ToDictionary(group => group.Key, group => group.ToList());

            foreach (var orderData in orders)
            {
                if (!products.TryGetValue(orderData.ProductExternalId, out var product))
                {
                    continue;
                }

                if (!ordersByNumber.TryGetValue(orderData.OrderNumber, out var order))
                {
                    order = Order.Create(
                        account.Id,
                        orderData.OrderNumber,
                        orderData.OrderedAt,
                        orderData.LastChangeAt,
                        totalPrice: 0m,
                        now);
                    dbContext.Orders.Add(order);
                    ordersByNumber[orderData.OrderNumber] = order;
                    itemsByOrderId[order.Id] = [];
                }

                var details = new OrderItemDetails(
                    product.Id,
                    orderData.VendorCode,
                    orderData.Barcode,
                    orderData.Quantity,
                    orderData.OrderedAt,
                    orderData.LastChangeAt,
                    orderData.IsCanceled,
                    orderData.CanceledAt,
                    orderData.TotalPrice,
                    orderData.DiscountPercent,
                    orderData.Spp,
                    orderData.FinishedPrice,
                    orderData.PriceWithDiscount,
                    orderData.OrderType,
                    orderData.Sticker,
                    orderData.WarehouseName);

                if (itemsByExternalId.TryGetValue(orderData.ItemExternalId, out var item))
                {
                    item.UpdateDetails(details, now);
                }
                else
                {
                    item = OrderItem.Create(order.Id, account.Id, orderData.ItemExternalId, details, now);
                    dbContext.OrderItems.Add(item);
                    itemsByExternalId[orderData.ItemExternalId] = item;
                    if (!itemsByOrderId.TryGetValue(order.Id, out var orderItems))
                    {
                        orderItems = [];
                        itemsByOrderId[order.Id] = orderItems;
                    }

                    orderItems.Add(item);
                }
            }

            foreach (var order in ordersByNumber.Values)
            {
                if (itemsByOrderId.TryGetValue(order.Id, out var orderItems) && orderItems.Count > 0)
                {
                    order.Recalculate(orderItems, now);
                }
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
        return orders.Count;
    }

    public async Task<int> UpsertSalesAsync(
        Account account,
        Marketplace marketplace,
        IReadOnlyList<SaleSyncData> sales,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (sales.Count > 0)
        {
            var products = await LoadOrCreateProductsAsync(
                account,
                marketplace,
                sales.Select(sale => new ProductRef(sale.ProductExternalId, sale.VendorCode, sale.Barcode)),
                now,
                cancellationToken);
            var externalIds = sales
                .Select(sale => sale.ExternalId)
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            var existing = await dbContext.Sales
                .Where(sale => sale.AccountId == account.Id && externalIds.Contains(sale.ExternalId))
                .ToListAsync(cancellationToken);
            var byExternalId = existing.ToDictionary(sale => sale.ExternalId, StringComparer.Ordinal);

            foreach (var sale in sales)
            {
                if (!products.TryGetValue(sale.ProductExternalId, out var product))
                {
                    continue;
                }

                var details = new SaleDetails(
                    sale.OrderNumber,
                    sale.OrderItemExternalId,
                    product.Id,
                    sale.VendorCode,
                    sale.Barcode,
                    sale.Quantity,
                    sale.SoldAt,
                    sale.LastChangeAt,
                    sale.TotalPrice,
                    sale.DiscountPercent,
                    sale.Spp,
                    sale.FinishedPrice,
                    sale.PriceWithDiscount,
                    sale.ForPay,
                    sale.IsStorno,
                    sale.OrderType,
                    sale.Sticker,
                    sale.WarehouseName);

                if (byExternalId.TryGetValue(sale.ExternalId, out var stored))
                {
                    stored.UpdateDetails(details, now);
                }
                else
                {
                    stored = Sale.Create(account.Id, sale.ExternalId, details, now);
                    dbContext.Sales.Add(stored);
                    byExternalId[sale.ExternalId] = stored;
                }
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
        return sales.Count;
    }

    public async Task<int> UpsertFunnelAsync(
        Account account,
        Marketplace marketplace,
        IReadOnlyList<FunnelStatRecord> stats,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var grouped = stats
            .Select(record => new FunnelStatRecord(
                record.Date,
                NormalizeRequired(record.ProductExternalId, 64, "-"),
                NormalizeOptional(record.VendorCode, 128),
                NormalizeOptional(record.Category, 256),
                record.Views,
                record.AddToCart,
                record.Orders,
                record.Buyouts))
            .GroupBy(record => (record.Date, record.ProductExternalId))
            .Select(group => group.Last())
            .ToList();
        if (grouped.Count > 0)
        {
            var products = await LoadProductMetadataAsync(
                account,
                marketplace,
                grouped.Select(item => item.ProductExternalId),
                cancellationToken);
            var dates = grouped.Select(item => item.Date).Distinct().ToArray();
            var externalIds = grouped.Select(item => item.ProductExternalId).Distinct(StringComparer.Ordinal).ToArray();
            var existing = await dbContext.FunnelDaily
                .Where(row => row.AccountId == account.Id
                    && dates.Contains(row.StatDate)
                    && externalIds.Contains(row.ProductExternalId))
                .ToListAsync(cancellationToken);
            var byKey = existing.ToDictionary(row => (row.StatDate, row.ProductExternalId));
            foreach (var item in grouped)
            {
                products.TryGetValue(item.ProductExternalId, out var product);
                var key = (item.Date, item.ProductExternalId);
                if (byKey.TryGetValue(key, out var stored))
                {
                    stored.Update(
                        product?.Id,
                        item.VendorCode ?? product?.VendorCode,
                        product?.Title,
                        item.Category ?? product?.Category,
                        item.Views,
                        item.AddToCart,
                        item.Orders,
                        item.Buyouts,
                        now);
                }
                else
                {
                    stored = FunnelDaily.Create(
                        account.Id,
                        marketplace,
                        item.Date,
                        product?.Id,
                        item.ProductExternalId,
                        item.VendorCode ?? product?.VendorCode,
                        product?.Title,
                        item.Category ?? product?.Category,
                        item.Views,
                        item.AddToCart,
                        item.Orders,
                        item.Buyouts,
                        now);
                    dbContext.FunnelDaily.Add(stored);
                    byKey[key] = stored;
                }
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
        return grouped.Count;
    }

    public async Task<int> UpsertReviewsAsync(
        Account account,
        Marketplace marketplace,
        IReadOnlyList<ReviewRecord> reviews,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var grouped = reviews
            .Select(record => record with
            {
                ExternalId = NormalizeRequired(record.ExternalId, 128, "-"),
                ProductExternalId = NormalizeRequired(record.ProductExternalId, 64, "-"),
                VendorCode = NormalizeOptional(record.VendorCode, 128),
                ProductTitle = NormalizeOptional(record.ProductTitle, 512),
            })
            .GroupBy(record => record.ExternalId, StringComparer.Ordinal)
            .Select(group => group.Last())
            .ToList();
        if (grouped.Count > 0)
        {
            var products = await LoadProductMetadataAsync(
                account,
                marketplace,
                grouped.Select(item => item.ProductExternalId),
                cancellationToken);
            var externalIds = grouped.Select(item => item.ExternalId).Distinct(StringComparer.Ordinal).ToArray();
            var existing = await dbContext.Reviews
                .Where(row => row.AccountId == account.Id
                    && row.Marketplace == marketplace
                    && externalIds.Contains(row.ExternalId))
                .ToListAsync(cancellationToken);
            var byExternalId = existing.ToDictionary(row => row.ExternalId, StringComparer.Ordinal);
            foreach (var item in grouped)
            {
                products.TryGetValue(item.ProductExternalId, out var product);
                if (byExternalId.TryGetValue(item.ExternalId, out var stored))
                {
                    stored.Update(
                        product?.Id,
                        item.VendorCode ?? product?.VendorCode,
                        item.ProductTitle ?? product?.Title,
                        product?.Category,
                        item.Rating,
                        item.Text,
                        item.CreatedAt,
                        item.RespondedAt,
                        now);
                }
                else
                {
                    stored = CustomerReview.Create(
                        account.Id,
                        marketplace,
                        item.ExternalId,
                        product?.Id,
                        item.ProductExternalId,
                        item.VendorCode ?? product?.VendorCode,
                        item.ProductTitle ?? product?.Title,
                        product?.Category,
                        item.Rating,
                        item.Text,
                        item.CreatedAt,
                        item.RespondedAt,
                        now);
                    dbContext.Reviews.Add(stored);
                    byExternalId[item.ExternalId] = stored;
                }
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
        return grouped.Count;
    }

    public async Task<int> UpsertQuestionsAsync(
        Account account,
        Marketplace marketplace,
        IReadOnlyList<QuestionRecord> questions,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var grouped = questions
            .Select(record => record with
            {
                ExternalId = NormalizeRequired(record.ExternalId, 128, "-"),
                ProductExternalId = NormalizeRequired(record.ProductExternalId, 64, "-"),
                VendorCode = NormalizeOptional(record.VendorCode, 128),
                ProductTitle = NormalizeOptional(record.ProductTitle, 512),
            })
            .GroupBy(record => record.ExternalId, StringComparer.Ordinal)
            .Select(group => group.Last())
            .ToList();
        if (grouped.Count > 0)
        {
            var products = await LoadProductMetadataAsync(
                account,
                marketplace,
                grouped.Select(item => item.ProductExternalId),
                cancellationToken);
            var externalIds = grouped.Select(item => item.ExternalId).Distinct(StringComparer.Ordinal).ToArray();
            var existing = await dbContext.Questions
                .Where(row => row.AccountId == account.Id
                    && row.Marketplace == marketplace
                    && externalIds.Contains(row.ExternalId))
                .ToListAsync(cancellationToken);
            var byExternalId = existing.ToDictionary(row => row.ExternalId, StringComparer.Ordinal);
            foreach (var item in grouped)
            {
                products.TryGetValue(item.ProductExternalId, out var product);
                if (byExternalId.TryGetValue(item.ExternalId, out var stored))
                {
                    stored.Update(
                        product?.Id,
                        item.VendorCode ?? product?.VendorCode,
                        item.ProductTitle ?? product?.Title,
                        product?.Category,
                        item.Text,
                        item.CreatedAt,
                        item.AnsweredAt,
                        now);
                }
                else
                {
                    stored = CustomerQuestion.Create(
                        account.Id,
                        marketplace,
                        item.ExternalId,
                        product?.Id,
                        item.ProductExternalId,
                        item.VendorCode ?? product?.VendorCode,
                        item.ProductTitle ?? product?.Title,
                        product?.Category,
                        item.Text,
                        item.CreatedAt,
                        item.AnsweredAt,
                        now);
                    dbContext.Questions.Add(stored);
                    byExternalId[item.ExternalId] = stored;
                }
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
        return grouped.Count;
    }

    public async Task<int> UpsertSearchQueriesAsync(
        Account account,
        Marketplace marketplace,
        IReadOnlyList<SearchQueryRecord> stats,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var grouped = stats
            .Where(record => !string.IsNullOrWhiteSpace(record.Query))
            .Select(record => new SearchQueryRecord(
                record.Date,
                NormalizeRequired(record.Query, 256, "-"),
                NormalizeOptional(record.ProductExternalId, 64),
                NormalizeOptional(record.VendorCode, 128),
                NormalizeOptional(record.Category, 256),
                record.Position,
                record.Impressions,
                record.Clicks,
                record.Orders,
                record.Revenue))
            .GroupBy(record => (record.Date, record.Query, record.ProductExternalId ?? "-"))
            .Select(group => group.Last())
            .ToList();
        if (grouped.Count > 0)
        {
            var normalized = grouped
                .Select(record => record with
                {
                    ProductExternalId = NormalizeRequired(record.ProductExternalId, 64, "-"),
                })
                .ToList();
            var products = await LoadProductMetadataAsync(
                account,
                marketplace,
                normalized.Select(item => item.ProductExternalId),
                cancellationToken);
            var dates = normalized.Select(item => item.Date).Distinct().ToArray();
            var externalIds = normalized
                .Select(item => item.ProductExternalId!)
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            var existing = await dbContext.SearchQueriesDaily
                .Where(row => row.AccountId == account.Id
                    && dates.Contains(row.StatDate)
                    && externalIds.Contains(row.ProductExternalId))
                .ToListAsync(cancellationToken);
            var byKey = existing.ToDictionary(row => (row.StatDate, row.QueryText, row.ProductExternalId));
            foreach (var item in normalized)
            {
                var externalId = item.ProductExternalId!;
                products.TryGetValue(externalId, out var product);
                var key = (item.Date, item.Query, externalId);
                if (byKey.TryGetValue(key, out var stored))
                {
                    stored.Update(
                        product?.Id,
                        item.VendorCode ?? product?.VendorCode,
                        product?.Title,
                        item.Category ?? product?.Category,
                        item.Position,
                        item.Impressions,
                        item.Clicks,
                        item.Orders,
                        item.Revenue,
                        now);
                }
                else
                {
                    stored = SearchQueryDaily.Create(
                        account.Id,
                        marketplace,
                        item.Date,
                        item.Query,
                        product?.Id,
                        externalId,
                        item.VendorCode ?? product?.VendorCode,
                        product?.Title,
                        item.Category ?? product?.Category,
                        item.Position,
                        item.Impressions,
                        item.Clicks,
                        item.Orders,
                        item.Revenue,
                        now);
                    dbContext.SearchQueriesDaily.Add(stored);
                    byKey[key] = stored;
                }
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
        return grouped.Count;
    }

    public async Task<int> UpsertFinanceOperationsAsync(
        Account account,
        Marketplace marketplace,
        IReadOnlyList<FinanceOperationRecord> operations,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var grouped = operations
            .Select(record => record with
            {
                ExternalId = NormalizeRequired(record.ExternalId, 128, "-"),
                ProductExternalId = NormalizeOptional(record.ProductExternalId, 64),
                VendorCode = NormalizeOptional(record.VendorCode, 128),
                OrderNumber = NormalizeOptional(record.OrderNumber, 64),
            })
            .GroupBy(record => record.ExternalId, StringComparer.Ordinal)
            .Select(group => group.Last())
            .ToList();
        if (grouped.Count > 0)
        {
            var products = await LoadProductMetadataAsync(
                account,
                marketplace,
                grouped.Select(item => item.ProductExternalId),
                cancellationToken);
            var externalIds = grouped.Select(item => item.ExternalId).Distinct(StringComparer.Ordinal).ToArray();
            var existing = await dbContext.FinanceOperations
                .Where(row => row.AccountId == account.Id && externalIds.Contains(row.ExternalId))
                .ToListAsync(cancellationToken);
            var byExternalId = existing.ToDictionary(row => row.ExternalId, StringComparer.Ordinal);
            foreach (var item in grouped)
            {
                ProductMetadata? product = null;
                if (!string.IsNullOrWhiteSpace(item.ProductExternalId))
                {
                    products.TryGetValue(item.ProductExternalId, out product);
                }

                if (byExternalId.TryGetValue(item.ExternalId, out var stored))
                {
                    stored.Update(
                        item.OperationDate,
                        item.OperationType,
                        item.OrderNumber,
                        product?.Id,
                        item.ProductExternalId,
                        item.VendorCode ?? product?.VendorCode,
                        product?.Title,
                        product?.Category,
                        item.Amount,
                        item.Description,
                        now);
                }
                else
                {
                    stored = FinanceOperation.Create(
                        account.Id,
                        marketplace,
                        item.ExternalId,
                        item.OperationDate,
                        item.OperationType,
                        item.OrderNumber,
                        product?.Id,
                        item.ProductExternalId,
                        item.VendorCode ?? product?.VendorCode,
                        product?.Title,
                        product?.Category,
                        item.Amount,
                        item.Description,
                        now);
                    dbContext.FinanceOperations.Add(stored);
                    byExternalId[item.ExternalId] = stored;
                }
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
        return grouped.Count;
    }

    public async Task<int> UpsertSuppliesAsync(
        Account account,
        Marketplace marketplace,
        IReadOnlyList<SupplyRecord> supplies,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var grouped = supplies
            .Select(record => record with
            {
                ExternalId = NormalizeRequired(record.ExternalId, 128, "-"),
                Number = NormalizeRequired(record.Number, 64, "-"),
                WarehouseName = NormalizeOptional(record.WarehouseName, 256),
            })
            .GroupBy(record => record.ExternalId, StringComparer.Ordinal)
            .Select(group => group.Last())
            .ToList();
        if (grouped.Count > 0)
        {
            var externalIds = grouped.Select(item => item.ExternalId).Distinct(StringComparer.Ordinal).ToArray();
            var existing = await dbContext.Supplies
                .Where(row => row.AccountId == account.Id
                    && row.Marketplace == marketplace
                    && externalIds.Contains(row.ExternalId))
                .ToListAsync(cancellationToken);
            var byExternalId = existing.ToDictionary(row => row.ExternalId, StringComparer.Ordinal);
            foreach (var item in grouped)
            {
                if (byExternalId.TryGetValue(item.ExternalId, out var stored))
                {
                    stored.Update(
                        item.Number,
                        item.Status,
                        item.WarehouseName,
                        item.PlannedAt,
                        item.ShippedAt,
                        item.AcceptedAt,
                        item.PlannedUnits,
                        item.AcceptedUnits,
                        item.RejectedUnits,
                        now);
                }
                else
                {
                    stored = Supply.Create(
                        account.Id,
                        marketplace,
                        item.ExternalId,
                        item.Number,
                        item.Status,
                        item.WarehouseName,
                        item.PlannedAt,
                        item.ShippedAt,
                        item.AcceptedAt,
                        item.PlannedUnits,
                        item.AcceptedUnits,
                        item.RejectedUnits,
                        now);
                    dbContext.Supplies.Add(stored);
                    byExternalId[item.ExternalId] = stored;
                }
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
        return grouped.Count;
    }

    public async Task<int> UpsertCompetitorPricesAsync(
        Account account,
        Marketplace marketplace,
        IReadOnlyList<CompetitorPriceRecord> prices,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var grouped = prices
            .Select(record => record with
            {
                ProductExternalId = NormalizeRequired(record.ProductExternalId, 64, "-"),
                VendorCode = NormalizeOptional(record.VendorCode, 128),
                Category = NormalizeOptional(record.Category, 256),
                CompetitorName = NormalizeRequired(record.CompetitorName, 128, "Конкурент"),
            })
            .GroupBy(record => (record.ObservedDate, record.ProductExternalId, record.CompetitorName))
            .Select(group => group.Last())
            .ToList();
        if (grouped.Count > 0)
        {
            var products = await LoadProductMetadataAsync(
                account,
                marketplace,
                grouped.Select(item => item.ProductExternalId),
                cancellationToken);
            var dates = grouped.Select(item => item.ObservedDate).Distinct().ToArray();
            var externalIds = grouped.Select(item => item.ProductExternalId).Distinct(StringComparer.Ordinal).ToArray();
            var existing = await dbContext.CompetitorPrices
                .Where(row => row.AccountId == account.Id
                    && dates.Contains(row.ObservedDate)
                    && externalIds.Contains(row.ProductExternalId))
                .ToListAsync(cancellationToken);
            var byKey = existing.ToDictionary(row => (row.ObservedDate, row.ProductExternalId, row.CompetitorName));
            foreach (var item in grouped)
            {
                products.TryGetValue(item.ProductExternalId, out var product);
                var key = (item.ObservedDate, item.ProductExternalId, item.CompetitorName);
                if (byKey.TryGetValue(key, out var stored))
                {
                    stored.Update(
                        product?.Id,
                        item.VendorCode ?? product?.VendorCode,
                        product?.Title,
                        item.Category ?? product?.Category,
                        item.OwnPrice,
                        item.CompetitorPrice,
                        now);
                }
                else
                {
                    stored = CompetitorPrice.Create(
                        account.Id,
                        marketplace,
                        item.ObservedDate,
                        product?.Id,
                        item.ProductExternalId,
                        item.VendorCode ?? product?.VendorCode,
                        product?.Title,
                        item.Category ?? product?.Category,
                        item.CompetitorName,
                        item.OwnPrice,
                        item.CompetitorPrice,
                        now);
                    dbContext.CompetitorPrices.Add(stored);
                    byKey[key] = stored;
                }
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
        return grouped.Count;
    }

    private async Task<Dictionary<string, ProductMetadata>> LoadProductMetadataAsync(
        Account account,
        Marketplace marketplace,
        IEnumerable<string?> externalIds,
        CancellationToken cancellationToken)
    {
        var ids = externalIds
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value!.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (ids.Length == 0)
        {
            return new Dictionary<string, ProductMetadata>(StringComparer.Ordinal);
        }

        var rows = await dbContext.Products
            .AsNoTracking()
            .Where(product => product.AccountId == account.Id
                && product.Marketplace == marketplace
                && ids.Contains(product.ExternalId))
            .Select(product => new
            {
                product.ExternalId,
                product.Id,
                product.VendorCode,
                product.Title,
                product.Category,
            })
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(
            row => row.ExternalId,
            row => new ProductMetadata(row.Id, row.VendorCode, row.Title, row.Category),
            StringComparer.Ordinal);
    }

    private static string NormalizeRequired(string? value, int maxLength, string fallback)
    {
        var normalized = NormalizeOptional(value, maxLength);
        return normalized ?? fallback;
    }

    private static string? NormalizeOptional(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }

    private sealed record ProductMetadata(
        Guid Id,
        string? VendorCode,
        string? Title,
        string? Category);

    private async Task<Dictionary<string, Product>> LoadOrCreateProductsAsync(
        Account account,
        Marketplace marketplace,
        IEnumerable<ProductRef> refs,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var distinctRefs = refs
            .Where(item => !string.IsNullOrWhiteSpace(item.ExternalId))
            .GroupBy(item => item.ExternalId, StringComparer.Ordinal)
            .Select(group => group.First())
            .ToList();
        var externalIds = distinctRefs.Select(item => item.ExternalId).ToArray();
        var existing = await dbContext.Products
            .Where(product => product.AccountId == account.Id
                && product.Marketplace == marketplace
                && externalIds.Contains(product.ExternalId))
            .ToListAsync(cancellationToken);
        var byExternalId = existing.ToDictionary(product => product.ExternalId, StringComparer.Ordinal);
        var result = new Dictionary<string, Product>(StringComparer.Ordinal);

        foreach (var item in distinctRefs)
        {
            if (!byExternalId.TryGetValue(item.ExternalId, out var product))
            {
                string[] barcodes = string.IsNullOrWhiteSpace(item.Barcode) ? [] : [item.Barcode];
                product = Product.Create(
                    account.Id,
                    marketplace,
                    item.ExternalId,
                    item.VendorCode,
                    barcodes,
                    title: null,
                    brand: null,
                    category: null,
                    now);
                dbContext.Products.Add(product);
                byExternalId[item.ExternalId] = product;
            }
            else if (product.VendorCode is null && !string.IsNullOrWhiteSpace(item.VendorCode))
            {
                product.UpdateDetails(
                    item.VendorCode,
                    product.Barcodes,
                    product.Title,
                    product.Brand,
                    product.Category,
                    now);
            }

            result[item.ExternalId] = product;
        }

        return result;
    }

    private sealed class AdStatAccumulator
    {
        public string? CampaignName { get; private set; }

        public Guid? ProductId { get; private set; }

        public int Impressions { get; private set; }

        public int Clicks { get; private set; }

        public decimal Spend { get; private set; }

        public decimal AttributedRevenue { get; private set; }

        public int Orders { get; private set; }

        public void Add(
            string? campaignName,
            Guid? productId,
            int impressions,
            int clicks,
            decimal spend,
            decimal attributedRevenue,
            int orders)
        {
            CampaignName ??= campaignName;
            ProductId ??= productId;
            Impressions += impressions;
            Clicks += clicks;
            Spend += spend;
            AttributedRevenue += attributedRevenue;
            Orders += orders;
        }
    }
}

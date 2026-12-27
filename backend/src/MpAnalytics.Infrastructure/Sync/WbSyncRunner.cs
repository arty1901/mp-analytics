using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Catalog;
using MpAnalytics.Core.Orders;
using MpAnalytics.Core.Raw;
using MpAnalytics.Core.Sales;
using MpAnalytics.Core.Sync;
using MpAnalytics.Core.Wb;
using MpAnalytics.Infrastructure.Persistence;

namespace MpAnalytics.Infrastructure.Sync;

public sealed partial class WbSyncRunner(
    AppDbContext dbContext,
    IAccountRepository accountRepository,
    ISyncRunRepository syncRunRepository,
    ISecretProtector secretProtector,
    IWbClient wbClient,
    IOptions<WbOptions> wbOptions,
    IOptions<SyncOptions> syncOptions,
    TimeProvider timeProvider,
    ILogger<WbSyncRunner> logger) : IWbSyncRunner
{
    public async Task<SyncStartResult> StartAsync(
        SyncRunType type,
        SyncTrigger trigger,
        CancellationToken cancellationToken)
    {
        var account = await accountRepository.FindDefaultAsync(Marketplace.Wb, cancellationToken);
        if (account is null || !account.IsActive || !account.HasCredentials)
        {
            return new SyncStartResult(SyncStartStatus.NotConfigured, null, null);
        }

        var now = timeProvider.GetUtcNow();
        var run = await syncRunRepository.TryStartAsync(
            account.Id,
            type,
            trigger,
            now,
            cancellationToken);
        if (run is null)
        {
            var activeRun = await syncRunRepository.GetActiveAsync(account.Id, cancellationToken);
            return new SyncStartResult(SyncStartStatus.AlreadyRunning, null, activeRun);
        }

        return new SyncStartResult(SyncStartStatus.Started, run, null);
    }

    public async Task<SyncStartResult> RunNowAsync(
        SyncRunType type,
        SyncTrigger trigger,
        CancellationToken cancellationToken)
    {
        var startResult = await StartAsync(type, trigger, cancellationToken);
        if (startResult.Status == SyncStartStatus.Started && startResult.Run is not null)
        {
            await ExecuteAsync(startResult.Run.Id, cancellationToken);
        }

        return startResult;
    }

    public async Task ExecuteAsync(Guid runId, CancellationToken cancellationToken)
    {
        var run = await syncRunRepository.GetAsync(runId, cancellationToken);
        if (run is null)
        {
            throw new InvalidOperationException($"Sync run '{runId}' was not found.");
        }

        if (run.Status != SyncRunStatus.Running)
        {
            return;
        }

        var account = await accountRepository.FindByIdAsync(run.AccountId, cancellationToken);
        if (account is null || !account.HasCredentials)
        {
            await TryFailRunAsync(run, "WB account credentials are not configured.", SyncCounts.Zero);
            return;
        }

        if (!TryDecryptToken(account, out var token))
        {
            await TryFailRunAsync(run, "WB credentials cannot be decrypted.", SyncCounts.Zero);
            return;
        }

        var now = timeProvider.GetUtcNow();
        var lastSuccessfulFinishedAt = await syncRunRepository.GetLastSuccessfulFinishedAtAsync(
            account.Id,
            cancellationToken);
        var ordersFrom = WbSyncWindow.ComputeOrdersFrom(
            now,
            lastSuccessfulFinishedAt,
            syncOptions.Value);
        var counts = SyncCounts.Zero;
        LogSyncStarted(logger, run.Id, account.Id, run.Type, run.Trigger);

        try
        {
            if (run.Type == SyncRunType.Full)
            {
                counts = counts with
                {
                    Products = await SyncCardsAsync(run, account, token, now, cancellationToken),
                };
                counts = counts with
                {
                    Prices = await SyncPricesAsync(run, account, token, now, cancellationToken),
                };
            }

            counts = counts with
            {
                Stocks = await SyncStocksAsync(run, account, token, now, cancellationToken),
            };
            counts = counts with
            {
                Orders = await SyncOrdersAsync(run, account, token, ordersFrom, now, cancellationToken),
            };
            counts = counts with
            {
                Sales = await SyncSalesAsync(run, account, token, ordersFrom, now, cancellationToken),
            };

            var finishedAt = timeProvider.GetUtcNow();
            run.Complete(counts, finishedAt);
            await dbContext.SaveChangesAsync(cancellationToken);
            LogSyncSucceeded(
                logger,
                run.Id,
                counts.Products,
                counts.Prices,
                counts.Stocks,
                counts.Orders,
                counts.Sales,
                (long)(finishedAt - run.StartedAt).TotalMilliseconds);
        }
        catch (Exception exception)
        {
            var errorMessage = DescribeError(exception, cancellationToken);
            LogSyncFailed(logger, exception, run.Id, errorMessage);
            await HandleFailureAsync(run.Id, errorMessage, counts);
        }
    }

    private async Task TryFailRunAsync(SyncRun run, string errorMessage, SyncCounts counts)
    {
        LogSyncCannotStart(logger, run.Id, errorMessage);
        try
        {
            run.Fail(errorMessage, counts, timeProvider.GetUtcNow());
            await dbContext.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception exception)
        {
            LogSyncFailureUpdateFailed(logger, exception, run.Id);
        }
    }

    private async Task HandleFailureAsync(Guid runId, string errorMessage, SyncCounts counts)
    {
        try
        {
            dbContext.ChangeTracker.Clear();
            var run = await syncRunRepository.GetAsync(runId, CancellationToken.None);
            if (run is null || run.Status != SyncRunStatus.Running)
            {
                return;
            }

            run.Fail(errorMessage, counts, timeProvider.GetUtcNow());
            await dbContext.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception exception)
        {
            LogSyncFailureUpdateFailed(logger, exception, runId);
        }
    }

    private bool TryDecryptToken(Account account, out string token)
    {
        token = string.Empty;
        if (account.EncryptedCredentials is null
            || !secretProtector.TryUnprotect(account.EncryptedCredentials, out var credentialsJson))
        {
            return false;
        }

        var parsedToken = WbCredentialsCodec.TryParseToken(credentialsJson);
        if (parsedToken is null)
        {
            return false;
        }

        token = parsedToken;
        return true;
    }

    private async Task<int> SyncCardsAsync(
        SyncRun run,
        Account account,
        string token,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var total = 0;
        WbCardsCursor? cursor = null;

        do
        {
            var page = await wbClient.GetCardsAsync(
                token,
                cursor,
                wbOptions.Value.CardsPageSize,
                cancellationToken);
            var requestKey = cursor is null
                ? "start"
                : string.Create(CultureInfo.InvariantCulture, $"{cursor.UpdatedAt}:{cursor.NmId}");
            StoreRawPayload(run, account, "wb.cards", requestKey, page.RawJson);
            total += await UpsertCardsAsync(account, page.Items, now, cancellationToken);
            cursor = page.NextCursor;
        }
        while (cursor is not null);

        return total;
    }

    private async Task<int> SyncPricesAsync(
        SyncRun run,
        Account account,
        string token,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var total = 0;
        int? offset = 0;

        while (offset is not null)
        {
            var page = await wbClient.GetPricesAsync(
                token,
                offset.Value,
                wbOptions.Value.PricesPageSize,
                cancellationToken);
            StoreRawPayload(
                run,
                account,
                "wb.prices",
                string.Create(CultureInfo.InvariantCulture, $"offset:{offset.Value}"),
                page.RawJson);
            total += await UpsertPricesAsync(run, account, page.Items, now, cancellationToken);
            offset = page.NextOffset;
        }

        return total;
    }

    private async Task<int> SyncStocksAsync(
        SyncRun run,
        Account account,
        string token,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var dateFrom = run.StartedAt - TimeSpan.FromDays(syncOptions.Value.InitialBackfillDays);
        var page = await wbClient.GetStocksAsync(token, dateFrom, cancellationToken);
        StoreRawPayload(run, account, "wb.stocks", FormatDateKey(dateFrom), page.RawJson);
        return await UpsertStocksAsync(run, account, page.Items, now, cancellationToken);
    }

    private async Task<int> SyncOrdersAsync(
        SyncRun run,
        Account account,
        string token,
        DateTimeOffset ordersFrom,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var page = await wbClient.GetOrdersAsync(token, ordersFrom, cancellationToken);
        StoreRawPayload(run, account, "wb.orders", FormatDateKey(ordersFrom), page.RawJson);
        return await UpsertOrdersAsync(account, page.Items, now, cancellationToken);
    }

    private async Task<int> SyncSalesAsync(
        SyncRun run,
        Account account,
        string token,
        DateTimeOffset ordersFrom,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var page = await wbClient.GetSalesAsync(token, ordersFrom, cancellationToken);
        StoreRawPayload(run, account, "wb.sales", FormatDateKey(ordersFrom), page.RawJson);
        return await UpsertSalesAsync(account, page.Items, now, cancellationToken);
    }

    private async Task<int> UpsertCardsAsync(
        Account account,
        IReadOnlyList<WbCard> cards,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (cards.Count == 0)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return 0;
        }

        var externalIds = cards
            .Select(card => FormatId(card.NmId))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var existing = await dbContext.Products
            .Where(product => product.AccountId == account.Id
                && product.Marketplace == Marketplace.Wb
                && externalIds.Contains(product.ExternalId))
            .ToListAsync(cancellationToken);
        var byExternalId = existing.ToDictionary(product => product.ExternalId, StringComparer.Ordinal);

        foreach (var card in cards)
        {
            var externalId = FormatId(card.NmId);
            if (!byExternalId.TryGetValue(externalId, out var product))
            {
                product = Product.Create(
                    account.Id,
                    Marketplace.Wb,
                    externalId,
                    card.VendorCode,
                    card.Barcodes,
                    card.Title,
                    card.Brand,
                    card.Category,
                    now);
                dbContext.Products.Add(product);
                byExternalId[externalId] = product;
            }
            else
            {
                product.UpdateDetails(
                    card.VendorCode,
                    card.Barcodes,
                    card.Title,
                    card.Brand,
                    card.Category,
                    now);
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return cards.Count;
    }

    private async Task<int> UpsertPricesAsync(
        SyncRun run,
        Account account,
        IReadOnlyList<WbPrice> prices,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (prices.Count == 0)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return 0;
        }

        var products = await LoadOrCreateProductsAsync(
            account,
            prices.Select(price => (price.NmId, price.VendorCode, (string?)null)),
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
            if (!products.TryGetValue(price.NmId, out var product))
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

        await dbContext.SaveChangesAsync(cancellationToken);
        return prices.Count;
    }

    private async Task<int> UpsertStocksAsync(
        SyncRun run,
        Account account,
        IReadOnlyList<WbStock> stocks,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (stocks.Count == 0)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return 0;
        }

        var products = await LoadOrCreateProductsAsync(
            account,
            stocks.Select(stock => (stock.NmId, stock.VendorCode, stock.Barcode)),
            now,
            cancellationToken);
        var capturedAt = run.StartedAt;
        var productIds = products.Values.Select(product => product.Id).Distinct().ToArray();
        var existing = await dbContext.StockSnapshots
            .Where(snapshot => snapshot.AccountId == account.Id
                && snapshot.CapturedAt == capturedAt
                && productIds.Contains(snapshot.ProductId))
            .ToListAsync(cancellationToken);
        var byKey = existing.ToDictionary(snapshot => (snapshot.ProductId, snapshot.WarehouseName));

        foreach (var stock in stocks)
        {
            if (!products.TryGetValue(stock.NmId, out var product))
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

        await dbContext.SaveChangesAsync(cancellationToken);
        return stocks.Count;
    }

    private async Task<int> UpsertOrdersAsync(
        Account account,
        IReadOnlyList<WbOrder> orders,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (orders.Count == 0)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return 0;
        }

        var products = await LoadOrCreateProductsAsync(
            account,
            orders.Select(order => (order.NmId, order.VendorCode, order.Barcode)),
            now,
            cancellationToken);

        var srids = orders
            .Select(order => order.ExternalId)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var existingItems = await dbContext.OrderItems
            .Where(item => item.AccountId == account.Id && srids.Contains(item.ExternalId))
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

        foreach (var wbOrder in orders)
        {
            if (!products.TryGetValue(wbOrder.NmId, out var product))
            {
                continue;
            }

            if (!ordersByNumber.TryGetValue(wbOrder.OrderNumber, out var order))
            {
                order = Order.Create(
                    account.Id,
                    wbOrder.OrderNumber,
                    wbOrder.OrderedAt,
                    wbOrder.LastChangeAt,
                    totalPrice: 0m,
                    now);
                dbContext.Orders.Add(order);
                ordersByNumber[wbOrder.OrderNumber] = order;
                itemsByOrderId[order.Id] = [];
            }

            var details = new OrderItemDetails(
                product.Id,
                wbOrder.VendorCode,
                wbOrder.Barcode,
                wbOrder.OrderedAt,
                wbOrder.LastChangeAt,
                wbOrder.IsCanceled,
                wbOrder.CanceledAt,
                wbOrder.TotalPrice,
                wbOrder.DiscountPercent,
                wbOrder.Spp,
                wbOrder.FinishedPrice,
                wbOrder.PriceWithDiscount,
                wbOrder.OrderType,
                wbOrder.Sticker,
                wbOrder.WarehouseName);

            if (itemsByExternalId.TryGetValue(wbOrder.ExternalId, out var item))
            {
                item.UpdateDetails(details, now);
            }
            else
            {
                item = OrderItem.Create(order.Id, account.Id, wbOrder.ExternalId, details, now);
                dbContext.OrderItems.Add(item);
                itemsByExternalId[wbOrder.ExternalId] = item;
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

        await dbContext.SaveChangesAsync(cancellationToken);
        return orders.Count;
    }

    private async Task<int> UpsertSalesAsync(
        Account account,
        IReadOnlyList<WbSale> sales,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (sales.Count == 0)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return 0;
        }

        var products = await LoadOrCreateProductsAsync(
            account,
            sales.Select(sale => (sale.NmId, sale.VendorCode, sale.Barcode)),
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
            if (!products.TryGetValue(sale.NmId, out var product))
            {
                continue;
            }

            var details = new SaleDetails(
                sale.OrderNumber,
                sale.OrderItemExternalId,
                product.Id,
                sale.VendorCode,
                sale.Barcode,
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

        await dbContext.SaveChangesAsync(cancellationToken);
        return sales.Count;
    }

    private async Task<Dictionary<long, Product>> LoadOrCreateProductsAsync(
        Account account,
        IEnumerable<(long NmId, string? VendorCode, string? Barcode)> refs,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var distinctRefs = refs
            .Where(item => item.NmId > 0)
            .GroupBy(item => item.NmId)
            .Select(group => group.First())
            .ToList();
        var externalIds = distinctRefs.Select(item => FormatId(item.NmId)).ToArray();
        var existing = await dbContext.Products
            .Where(product => product.AccountId == account.Id
                && product.Marketplace == Marketplace.Wb
                && externalIds.Contains(product.ExternalId))
            .ToListAsync(cancellationToken);
        var byExternalId = existing.ToDictionary(product => product.ExternalId, StringComparer.Ordinal);
        var result = new Dictionary<long, Product>();

        foreach (var item in distinctRefs)
        {
            var externalId = FormatId(item.NmId);
            if (!byExternalId.TryGetValue(externalId, out var product))
            {
                string[] barcodes = string.IsNullOrWhiteSpace(item.Barcode) ? [] : [item.Barcode];
                product = Product.Create(
                    account.Id,
                    Marketplace.Wb,
                    externalId,
                    item.VendorCode,
                    barcodes,
                    title: null,
                    brand: null,
                    category: null,
                    now);
                dbContext.Products.Add(product);
                byExternalId[externalId] = product;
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

            result[item.NmId] = product;
        }

        return result;
    }

    private void StoreRawPayload(
        SyncRun run,
        Account account,
        string endpoint,
        string? requestKey,
        string payload)
    {
        var fetchedAt = timeProvider.GetUtcNow();
        var expiresAt = fetchedAt.AddDays(syncOptions.Value.RawRetentionDays);
        dbContext.RawPayloads.Add(RawPayload.Create(
            account.Id,
            run.Id,
            endpoint,
            requestKey,
            payload,
            fetchedAt,
            expiresAt));
    }

    private static string DescribeError(Exception exception, CancellationToken cancellationToken)
        => exception switch
        {
            OperationCanceledException when cancellationToken.IsCancellationRequested =>
                "Sync run was cancelled.",
            WbApiException wbException => wbException.Message,
            _ => $"{exception.GetType().Name}: {exception.Message}",
        };

    private static string FormatId(long nmId)
        => nmId.ToString(CultureInfo.InvariantCulture);

    private static string FormatDateKey(DateTimeOffset value)
        => string.Create(
            CultureInfo.InvariantCulture,
            $"dateFrom:{value.UtcDateTime:yyyy-MM-ddTHH:mm:ss}");

    [LoggerMessage(EventId = 2010, Level = LogLevel.Information,
        Message = "WB sync run {RunId} started for account {AccountId}: type={SyncType}, trigger={Trigger}")]
    private static partial void LogSyncStarted(
        ILogger logger,
        Guid runId,
        Guid accountId,
        SyncRunType syncType,
        SyncTrigger trigger);

    [LoggerMessage(EventId = 2011, Level = LogLevel.Information,
        Message = "WB sync run {RunId} succeeded: products={Products}, prices={Prices}, stocks={Stocks}, orders={Orders}, sales={Sales}, durationMs={DurationMs}")]
    private static partial void LogSyncSucceeded(
        ILogger logger,
        Guid runId,
        int products,
        int prices,
        int stocks,
        int orders,
        int sales,
        long durationMs);

    [LoggerMessage(EventId = 2012, Level = LogLevel.Error,
        Message = "WB sync run {RunId} failed: {Error}")]
    private static partial void LogSyncFailed(
        ILogger logger,
        Exception exception,
        Guid runId,
        string error);

    [LoggerMessage(EventId = 2013, Level = LogLevel.Warning,
        Message = "WB sync run {RunId} cannot start: {Error}")]
    private static partial void LogSyncCannotStart(ILogger logger, Guid runId, string error);

    [LoggerMessage(EventId = 2014, Level = LogLevel.Error,
        Message = "Failed to persist failed status for WB sync run {RunId}")]
    private static partial void LogSyncFailureUpdateFailed(
        ILogger logger,
        Exception exception,
        Guid runId);
}

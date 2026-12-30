using System.Globalization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Catalog;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Sync;
using MpAnalytics.Core.Wb;
using MpAnalytics.Infrastructure.Persistence;

namespace MpAnalytics.Infrastructure.Sync;

internal sealed class WbSyncRunner(
    AppDbContext dbContext,
    IAccountRepository accountRepository,
    ISyncRunRepository syncRunRepository,
    IAccountCredentialProtector credentialProtector,
    SyncUpsertStore upsertStore,
    ProductCatalogService catalogService,
    IWbClient wbClient,
    IOptions<WbOptions> wbOptions,
    IOptions<SyncOptions> syncOptions,
    TimeProvider timeProvider,
    ILogger<WbSyncRunner> logger)
    : MarketplaceSyncRunner(
        dbContext,
        accountRepository,
        syncRunRepository,
        credentialProtector,
        upsertStore,
        catalogService,
        syncOptions,
        timeProvider,
        logger), IWbSyncRunner
{
    public override Marketplace Marketplace => Marketplace.Wb;

    protected override string DisplayName => "WB";

    protected override bool TryValidateCredentialsJson(string credentialsJson)
        => WbCredentialsCodec.TryParseToken(credentialsJson) is not null;

    protected override async Task ExecuteStagesAsync(
        SyncRun run,
        Account account,
        string credentialsJson,
        IReadOnlyDictionary<string, DateTimeOffset> orderWindows,
        SyncProgress progress,
        CancellationToken cancellationToken)
    {
        var token = WbCredentialsCodec.TryParseToken(credentialsJson)
            ?? throw new InvalidOperationException("WB credentials are invalid.");
        var now = Time.GetUtcNow();
        if (ShouldRunBlock(run, "cards"))
        {
            progress.Set(progress.Counts with
            {
                Products = await SyncCardsAsync(run, account, token, now, cancellationToken),
            });
        }

        if (ShouldRunBlock(run, "prices"))
        {
            progress.Set(progress.Counts with
            {
                Prices = await SyncPricesAsync(run, account, token, now, cancellationToken),
            });
        }

        if (ShouldRunBlock(run, "ads"))
        {
            progress.Set(progress.Counts with
            {
                Ads = await SyncAdsAsync(run, account, token, now, progress, cancellationToken),
            });
        }

        await SyncAnalyticsAsync(
            run,
            account,
            token,
            now,
            progress,
            cancellationToken);
        if (run.Type == SyncRunType.Full)
        {
            await BackfillStockHistoryAsync(run, account, token, now, cancellationToken);
        }

        if (ShouldRunBlock(run, "stocks"))
        {
            progress.Set(progress.Counts with
            {
                Stocks = await SyncStocksAsync(run, account, token, now, cancellationToken),
            });
        }

        if (ShouldRunBlock(run, "orders"))
        {
            progress.Set(progress.Counts with
            {
                Orders = await SyncOrdersAsync(
                    run,
                    account,
                    token,
                    OrderFrom(orderWindows, "orders", now),
                    now,
                    progress,
                    cancellationToken),
            });
        }

        if (ShouldRunBlock(run, "sales"))
        {
            progress.Set(progress.Counts with
            {
                Sales = await SyncSalesAsync(
                    run,
                    account,
                    token,
                    OrderFrom(orderWindows, "sales", now),
                    now,
                    progress,
                    cancellationToken),
            });
        }
    }

    private DateTimeOffset OrderFrom(
        IReadOnlyDictionary<string, DateTimeOffset> orderWindows,
        string blockKey,
        DateTimeOffset now)
        => orderWindows.TryGetValue(blockKey, out var from)
            ? from
            : SyncWindow.ComputeOrdersFrom(now, lastSuccessfulFinishedAt: null, Options);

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
            total += await Store.UpsertProductsAsync(
                account,
                Marketplace.Wb,
                page.Items
                    .Select(card => new ProductSyncData(
                        FormatId(card.NmId),
                        card.VendorCode,
                        card.Barcodes,
                        card.Title,
                        card.Brand,
                        card.Category))
                    .ToList(),
                now,
                cancellationToken);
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
            total += await Store.UpsertPricesAsync(
                run,
                account,
                Marketplace.Wb,
                page.Items
                    .Select(price => new PriceSyncData(
                        FormatId(price.NmId),
                        price.VendorCode,
                        price.Price,
                        price.DiscountPercent,
                        price.FinalPrice,
                        price.Currency))
                    .ToList(),
                now,
                cancellationToken);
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
        var dateFrom = run.StartedAt - TimeSpan.FromDays(Options.InitialBackfillDays);
        var page = await wbClient.GetStocksAsync(token, dateFrom, cancellationToken);
        StoreRawPayload(run, account, "wb.stocks", FormatDateKey(dateFrom), page.RawJson);
        return await Store.UpsertStocksAsync(
            run,
            account,
            Marketplace.Wb,
            page.Items
                .Select(stock => new StockSyncData(
                    FormatId(stock.NmId),
                    stock.VendorCode,
                    stock.Barcode,
                    stock.WarehouseName,
                    stock.Quantity))
                .ToList(),
            now,
            cancellationToken);
    }

    private async Task<int> SyncOrdersAsync(
        SyncRun run,
        Account account,
        string token,
        DateTimeOffset ordersFrom,
        DateTimeOffset now,
        SyncProgress progress,
        CancellationToken cancellationToken)
    {
        var page = await wbClient.GetOrdersAsync(token, ordersFrom, cancellationToken);
        AddWarnings(progress, "orders", page.Warnings);
        StoreRawPayload(run, account, "wb.orders", FormatDateKey(ordersFrom), page.RawJson);
        return await Store.UpsertOrdersAsync(
            account,
            Marketplace.Wb,
            page.Items
                .Select(order => new OrderSyncData(
                    order.ExternalId,
                    order.OrderNumber,
                    FormatId(order.NmId),
                    order.VendorCode,
                    order.Barcode,
                    1,
                    order.OrderedAt,
                    order.LastChangeAt,
                    order.IsCanceled,
                    order.CanceledAt,
                    order.TotalPrice,
                    order.DiscountPercent,
                    order.Spp,
                    order.FinishedPrice,
                    order.PriceWithDiscount,
                    order.OrderType,
                    order.Sticker,
                    order.WarehouseName))
                .ToList(),
            now,
            cancellationToken);
    }

    private async Task<int> SyncSalesAsync(
        SyncRun run,
        Account account,
        string token,
        DateTimeOffset ordersFrom,
        DateTimeOffset now,
        SyncProgress progress,
        CancellationToken cancellationToken)
    {
        var page = await wbClient.GetSalesAsync(token, ordersFrom, cancellationToken);
        AddWarnings(progress, "sales", page.Warnings);
        StoreRawPayload(run, account, "wb.sales", FormatDateKey(ordersFrom), page.RawJson);
        return await Store.UpsertSalesAsync(
            account,
            Marketplace.Wb,
            page.Items
                .Select(sale => new SaleSyncData(
                    sale.ExternalId,
                    sale.OrderNumber,
                    sale.OrderItemExternalId,
                    FormatId(sale.NmId),
                    sale.VendorCode,
                    sale.Barcode,
                    sale.IsStorno ? -1 : 1,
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
                    sale.WarehouseName))
                .ToList(),
            now,
            cancellationToken);
    }

    private async Task<int> SyncAdsAsync(
        SyncRun run,
        Account account,
        string token,
        DateTimeOffset now,
        SyncProgress progress,
        CancellationToken cancellationToken)
    {
        var from = run.StartedAt - TimeSpan.FromDays(Options.InitialBackfillDays);
        try
        {
            var page = await wbClient.GetAdStatsAsync(token, from, now, cancellationToken);
            AddWarnings(progress, "ads", page.Warnings);
            StoreRawPayload(run, account, "wb.ads", FormatDateKey(from), page.RawJson);
            return await Store.UpsertAdStatsAsync(
                account,
                Marketplace.Wb,
                page.Items
                    .Select(stat => new AdStatSyncData(
                        stat.Date,
                        stat.CampaignExternalId,
                        stat.CampaignName,
                        stat.ProductExternalId,
                        stat.Impressions,
                        stat.Clicks,
                        stat.Spend,
                        stat.AttributedRevenue,
                        stat.Orders))
                    .ToList(),
                now,
                cancellationToken);
        }
        catch (WbApiException exception) when (exception.StatusCode is 401 or 403)
        {
            LogAdsAccessDenied(run.Id, exception.StatusCode ?? 0);
            AddWarning(
                progress,
                "ads",
                $"Блок пропущен: WB вернул HTTP {exception.StatusCode ?? 0}. Проверьте категорию токена «Продвижение».");
            return 0;
        }
    }

    private async Task SyncAnalyticsAsync(
        SyncRun run,
        Account account,
        string token,
        DateTimeOffset now,
        SyncProgress progress,
        CancellationToken cancellationToken)
    {
        var from = run.StartedAt - TimeSpan.FromDays(Options.InitialBackfillDays);
        var fromDate = MoscowTime.ToDate(from);
        var toDate = MoscowTime.ToDate(now);

        progress.Set(progress.Counts with
        {
            Funnel = ShouldRunBlock(run, "funnel")
                ? await RunAnalyticsStageAsync(run, "funnel", progress, async () =>
                {
                    var page = await wbClient.GetFunnelAsync(
                        token,
                        fromDate,
                        toDate,
                        cancellationToken);
                    AddWarnings(progress, "funnel", page.Warnings);
                    StoreRawPayload(run, account, "wb.funnel", FormatDateKey(from), page.RawJson);
                    return await Store.UpsertFunnelAsync(
                        account,
                        Marketplace.Wb,
                        page.Items,
                        now,
                        cancellationToken);
                })
                : progress.Counts.Funnel,
        });
        progress.Set(progress.Counts with
        {
            Reviews = ShouldRunBlock(run, "reviews")
                ? await RunAnalyticsStageAsync(run, "reviews", progress, async () =>
                {
                    var page = await wbClient.GetReviewsAsync(token, from, cancellationToken);
                    AddWarnings(progress, "reviews", page.Warnings);
                    StoreRawPayload(run, account, "wb.reviews", FormatDateKey(from), page.RawJson);
                    return await Store.UpsertReviewsAsync(
                        account,
                        Marketplace.Wb,
                        page.Items,
                        now,
                        cancellationToken);
                })
                : progress.Counts.Reviews,
        });
        progress.Set(progress.Counts with
        {
            Questions = ShouldRunBlock(run, "questions")
                ? await RunAnalyticsStageAsync(run, "questions", progress, async () =>
                {
                    var page = await wbClient.GetQuestionsAsync(token, from, cancellationToken);
                    AddWarnings(progress, "questions", page.Warnings);
                    StoreRawPayload(run, account, "wb.questions", FormatDateKey(from), page.RawJson);
                    return await Store.UpsertQuestionsAsync(
                        account,
                        Marketplace.Wb,
                        page.Items,
                        now,
                        cancellationToken);
                })
                : progress.Counts.Questions,
        });
        progress.Set(progress.Counts with
        {
            SearchQueries = ShouldRunBlock(run, "search")
                ? await RunAnalyticsStageAsync(run, "search", progress, async () =>
                {
                    var page = await wbClient.GetSearchQueriesAsync(
                        token,
                        fromDate,
                        toDate,
                        cancellationToken);
                    AddWarnings(progress, "search", page.Warnings);
                    StoreRawPayload(run, account, "wb.search", FormatDateKey(from), page.RawJson);
                    return await Store.UpsertSearchQueriesAsync(
                        account,
                        Marketplace.Wb,
                        page.Items,
                        now,
                        cancellationToken);
                })
                : progress.Counts.SearchQueries,
        });
        progress.Set(progress.Counts with
        {
            FinanceOperations = ShouldRunBlock(run, "finance")
                ? await RunAnalyticsStageAsync(run, "finance", progress, async () =>
                {
                    var page = await wbClient.GetFinanceOperationsAsync(
                        token,
                        from,
                        now,
                        cancellationToken);
                    AddWarnings(progress, "finance", page.Warnings);
                    StoreRawPayload(run, account, "wb.finance", FormatDateKey(from), page.RawJson);
                    return await Store.UpsertFinanceOperationsAsync(
                        account,
                        Marketplace.Wb,
                        page.Items,
                        now,
                        cancellationToken);
                })
                : progress.Counts.FinanceOperations,
        });
        progress.Set(progress.Counts with
        {
            Supplies = ShouldRunBlock(run, "supplies")
                ? await RunAnalyticsStageAsync(run, "supplies", progress, async () =>
                {
                    var page = await wbClient.GetSuppliesAsync(token, from, now, cancellationToken);
                    AddWarnings(progress, "supplies", page.Warnings);
                    StoreRawPayload(run, account, "wb.supplies", FormatDateKey(from), page.RawJson);
                    return await Store.UpsertSuppliesAsync(
                        account,
                        Marketplace.Wb,
                        page.Items,
                        now,
                        cancellationToken);
                })
                : progress.Counts.Supplies,
        });
    }

    private async Task<int> RunAnalyticsStageAsync(
        SyncRun run,
        string blockKey,
        SyncProgress progress,
        Func<Task<int>> action)
    {
        try
        {
            return await action();
        }
        catch (WbApiException exception) when (exception.StatusCode is 401 or 403 or 404)
        {
            LogAnalyticsSkipped(run.Id, blockKey, exception.StatusCode ?? 0);
            AddWarning(
                progress,
                blockKey,
                $"Блок пропущен: WB вернул HTTP {exception.StatusCode ?? 0}. Проверьте категорию токена и доступ к методу.");
            return 0;
        }
    }

    private async Task BackfillStockHistoryAsync(
        SyncRun run,
        Account account,
        string token,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (wbClient is not IWbStockHistoryProvider provider)
        {
            return;
        }

        var today = MoscowTime.ToDate(now);
        var from = today.AddDays(-Options.InitialBackfillDays);
        var to = today.AddDays(-1);
        if (to < from)
        {
            return;
        }

        var history = await provider.GetStockHistoryAsync(token, from, to, cancellationToken);
        var days = 0;
        var snapshots = 0;
        foreach (var day in history)
        {
            if (day.Date < from || day.Date > to || day.Items.Count == 0)
            {
                continue;
            }

            var capturedAt = MoscowTime.DayEndUtcExclusive(day.Date).AddSeconds(-1);
            snapshots += await Store.UpsertStockHistoryAsync(
                account,
                Marketplace.Wb,
                day.Items
                    .Select(stock => new StockSyncData(
                        FormatId(stock.NmId),
                        stock.VendorCode,
                        stock.Barcode,
                        stock.WarehouseName,
                        stock.Quantity))
                    .ToList(),
                capturedAt,
                now,
                cancellationToken);
            days++;
        }

        if (days > 0)
        {
            LogStockHistoryBackfilled(run.Id, days, snapshots);
        }
    }

    private static string FormatId(long nmId)
        => nmId.ToString(CultureInfo.InvariantCulture);

    private static string FormatDateKey(DateTimeOffset value)
        => string.Create(
            CultureInfo.InvariantCulture,
            $"dateFrom:{value.UtcDateTime:yyyy-MM-ddTHH:mm:ss}");
}

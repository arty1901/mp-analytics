using System.Globalization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Catalog;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Ozon;
using MpAnalytics.Core.Sync;
using MpAnalytics.Infrastructure.Persistence;

namespace MpAnalytics.Infrastructure.Sync;

internal sealed class OzonSyncRunner(
    AppDbContext dbContext,
    IAccountRepository accountRepository,
    ISyncRunRepository syncRunRepository,
    IAccountCredentialProtector credentialProtector,
    SyncUpsertStore upsertStore,
    ProductCatalogService catalogService,
    IOzonClient ozonClient,
    IOptions<OzonOptions> ozonOptions,
    IOptions<SyncOptions> syncOptions,
    TimeProvider timeProvider,
    ILogger<OzonSyncRunner> logger)
    : MarketplaceSyncRunner(
        dbContext,
        accountRepository,
        syncRunRepository,
        credentialProtector,
        upsertStore,
        catalogService,
        syncOptions,
        timeProvider,
        logger), IOzonSyncRunner
{
    private static readonly OzonPostingType[] PostingTypes = [OzonPostingType.Fbo, OzonPostingType.Fbs];

    public override Marketplace Marketplace => Marketplace.Ozon;

    protected override string DisplayName => "Ozon";

    protected override bool TryValidateCredentialsJson(string credentialsJson)
        => OzonCredentialsCodec.TryParse(credentialsJson) is not null;

    protected override async Task ExecuteStagesAsync(
        SyncRun run,
        Account account,
        string credentialsJson,
        DateTimeOffset ordersFrom,
        SyncProgress progress,
        CancellationToken cancellationToken)
    {
        var credentials = OzonCredentialsCodec.TryParse(credentialsJson)
            ?? throw new InvalidOperationException("Ozon credentials are invalid.");
        var now = Time.GetUtcNow();
        if (run.Type == SyncRunType.Full)
        {
            progress.Set(progress.Counts with
            {
                Products = await SyncProductsAsync(run, account, credentials, now, cancellationToken),
            });
            progress.Set(progress.Counts with
            {
                Prices = await SyncPricesAsync(run, account, credentials, now, cancellationToken),
            });
            progress.Set(progress.Counts with
            {
                Ads = await SyncAdsAsync(run, account, credentials, now, cancellationToken),
            });
            await SyncAnalyticsAsync(
                run,
                account,
                credentials,
                now,
                progress,
                cancellationToken);
            await BackfillStockHistoryAsync(run, account, credentials, now, cancellationToken);
        }

        progress.Set(progress.Counts with
        {
            Stocks = await SyncStocksAsync(run, account, credentials, now, cancellationToken),
        });
        await SyncPostingsAsync(
            run,
            account,
            credentials,
            ordersFrom,
            now,
            progress,
            cancellationToken);
    }

    private async Task<int> SyncProductsAsync(
        SyncRun run,
        Account account,
        OzonCredentials credentials,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var total = 0;
        string? lastId = null;
        var pageSize = ozonOptions.Value.ProductsPageSize;
        var infoBatchSize = ozonOptions.Value.InfoBatchSize;

        while (true)
        {
            var page = await ozonClient.GetProductsAsync(credentials, lastId, pageSize, cancellationToken);
            var requestKey = lastId is null ? "start" : $"lastId:{lastId}";
            StoreRawPayload(run, account, "ozon.products", requestKey, page.RawJson);
            if (page.Items.Count == 0)
            {
                break;
            }

            var infoById = new Dictionary<long, OzonProductInfo>();
            for (var offset = 0; offset < page.Items.Count; offset += infoBatchSize)
            {
                var batch = page.Items
                    .Skip(offset)
                    .Take(infoBatchSize)
                    .Select(item => item.ProductId)
                    .ToList();
                var infoPage = await ozonClient.GetProductInfoAsync(credentials, batch, cancellationToken);
                StoreRawPayload(
                    run,
                    account,
                    "ozon.product_info",
                    string.Create(CultureInfo.InvariantCulture, $"ids:{batch[0]}:{batch.Count}"),
                    infoPage.RawJson);
                foreach (var info in infoPage.Items)
                {
                    infoById[info.ProductId] = info;
                }
            }

            var products = new List<ProductSyncData>(page.Items.Count);
            foreach (var item in page.Items)
            {
                infoById.TryGetValue(item.ProductId, out var info);
                var offerId = string.IsNullOrWhiteSpace(info?.OfferId) ? item.OfferId : info!.OfferId;
                products.Add(new ProductSyncData(
                    FormatId(item.ProductId),
                    offerId,
                    info?.Barcodes ?? [],
                    info?.Name,
                    info?.Brand,
                    info?.Category));
            }

            total += await Store.UpsertProductsAsync(
                account,
                Marketplace.Ozon,
                products,
                now,
                cancellationToken);
            lastId = page.NextLastId;
            if (lastId is null)
            {
                break;
            }
        }

        return total;
    }

    private async Task<int> SyncPricesAsync(
        SyncRun run,
        Account account,
        OzonCredentials credentials,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var total = 0;
        string? cursor = null;

        while (true)
        {
            var page = await ozonClient.GetPricesAsync(
                credentials,
                cursor,
                ozonOptions.Value.PricesPageSize,
                cancellationToken);
            StoreRawPayload(run, account, "ozon.prices", FormatCursorKey(cursor), page.RawJson);
            total += await Store.UpsertPricesAsync(
                run,
                account,
                Marketplace.Ozon,
                page.Items
                    .Select(price => new PriceSyncData(
                        FormatId(price.ProductId),
                        price.OfferId,
                        price.Price,
                        price.DiscountPercent,
                        price.FinalPrice,
                        price.Currency))
                    .ToList(),
                now,
                cancellationToken);
            cursor = page.NextCursor;
            if (cursor is null)
            {
                break;
            }
        }

        return total;
    }

    private async Task<int> SyncStocksAsync(
        SyncRun run,
        Account account,
        OzonCredentials credentials,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var total = 0;
        string? cursor = null;

        while (true)
        {
            var page = await ozonClient.GetStocksAsync(
                credentials,
                cursor,
                ozonOptions.Value.StocksPageSize,
                cancellationToken);
            StoreRawPayload(run, account, "ozon.stocks", FormatCursorKey(cursor), page.RawJson);
            total += await Store.UpsertStocksAsync(
                run,
                account,
                Marketplace.Ozon,
                page.Items
                    .Select(stock => new StockSyncData(
                        FormatId(stock.ProductId),
                        stock.OfferId,
                        Barcode: null,
                        stock.WarehouseName,
                        stock.Quantity))
                    .ToList(),
                now,
                cancellationToken);
            cursor = page.NextCursor;
            if (cursor is null)
            {
                break;
            }
        }

        return total;
    }

    private async Task SyncPostingsAsync(
        SyncRun run,
        Account account,
        OzonCredentials credentials,
        DateTimeOffset ordersFrom,
        DateTimeOffset now,
        SyncProgress progress,
        CancellationToken cancellationToken)
    {
        var ordersSynced = 0;
        var salesSynced = 0;
        foreach (var type in PostingTypes)
        {
            string? cursor = null;
            while (true)
            {
                var page = await ozonClient.GetPostingsAsync(
                    credentials,
                    type,
                    ordersFrom,
                    now,
                    cursor,
                    ozonOptions.Value.PostingsPageSize,
                    cancellationToken);
                var endpoint = type == OzonPostingType.Fbo
                    ? "ozon.postings.fbo"
                    : "ozon.postings.fbs";
                var requestKey = string.Create(
                    CultureInfo.InvariantCulture,
                    $"cursor:{cursor ?? "start"}:from:{ordersFrom.UtcDateTime:yyyy-MM-ddTHH:mm:ss}");
                StoreRawPayload(run, account, endpoint, requestKey, page.RawJson);

                var orders = page.Items
                    .SelectMany(posting => BuildOrderItems(type, posting))
                    .ToList();
                ordersSynced += await Store.UpsertOrdersAsync(
                    account,
                    Marketplace.Ozon,
                    orders,
                    now,
                    cancellationToken);
                progress.Set(progress.Counts with { Orders = ordersSynced });

                var sales = page.Items
                    .Where(posting => IsDelivered(posting.Status))
                    .SelectMany(posting => BuildSales(type, posting))
                    .ToList();
                if (sales.Count > 0)
                {
                    salesSynced += await Store.UpsertSalesAsync(
                        account,
                        Marketplace.Ozon,
                        sales,
                        now,
                        cancellationToken);
                    progress.Set(progress.Counts with { Sales = salesSynced });
                }

                if (page.NextCursor is null || page.Items.Count == 0)
                {
                    break;
                }

                cursor = page.NextCursor;
            }
        }
    }

    private async Task<int> SyncAdsAsync(
        SyncRun run,
        Account account,
        OzonCredentials credentials,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(credentials.PerformanceApiKey))
        {
            LogAdsKeyMissing(run.Id);
            return 0;
        }

        var from = run.StartedAt - TimeSpan.FromDays(Options.InitialBackfillDays);
        try
        {
            var page = await ozonClient.GetAdStatsAsync(credentials, from, now, cancellationToken);
            StoreRawPayload(run, account, "ozon.ads", FormatDateKey(from), page.RawJson);
            return await Store.UpsertAdStatsAsync(
                account,
                Marketplace.Ozon,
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
        catch (OzonApiException exception) when (exception.StatusCode is 401 or 403)
        {
            LogAdsAccessDenied(run.Id, exception.StatusCode ?? 0);
            return 0;
        }
    }

    private async Task SyncAnalyticsAsync(
        SyncRun run,
        Account account,
        OzonCredentials credentials,
        DateTimeOffset now,
        SyncProgress progress,
        CancellationToken cancellationToken)
    {
        var from = run.StartedAt - TimeSpan.FromDays(Options.InitialBackfillDays);
        var fromDate = MoscowTime.ToDate(from);
        var toDate = MoscowTime.ToDate(now);

        progress.Set(progress.Counts with
        {
            Funnel = await RunAnalyticsStageAsync(run, "funnel", async () =>
            {
                var page = await ozonClient.GetFunnelAsync(
                    credentials,
                    fromDate,
                    toDate,
                    cancellationToken);
                StoreRawPayload(run, account, "ozon.funnel", FormatDateKey(from), page.RawJson);
                return await Store.UpsertFunnelAsync(
                    account,
                    Marketplace.Ozon,
                    page.Items,
                    now,
                    cancellationToken);
            }),
        });
        progress.Set(progress.Counts with
        {
            Reviews = await RunAnalyticsStageAsync(run, "reviews", async () =>
            {
                var page = await ozonClient.GetReviewsAsync(credentials, from, cancellationToken);
                StoreRawPayload(run, account, "ozon.reviews", FormatDateKey(from), page.RawJson);
                return await Store.UpsertReviewsAsync(
                    account,
                    Marketplace.Ozon,
                    page.Items,
                    now,
                    cancellationToken);
            }),
        });
        progress.Set(progress.Counts with
        {
            Questions = await RunAnalyticsStageAsync(run, "questions", async () =>
            {
                var page = await ozonClient.GetQuestionsAsync(credentials, from, cancellationToken);
                StoreRawPayload(run, account, "ozon.questions", FormatDateKey(from), page.RawJson);
                return await Store.UpsertQuestionsAsync(
                    account,
                    Marketplace.Ozon,
                    page.Items,
                    now,
                    cancellationToken);
            }),
        });
        progress.Set(progress.Counts with
        {
            SearchQueries = await RunAnalyticsStageAsync(run, "search", async () =>
            {
                var page = await ozonClient.GetSearchQueriesAsync(
                    credentials,
                    fromDate,
                    toDate,
                    cancellationToken);
                StoreRawPayload(run, account, "ozon.search", FormatDateKey(from), page.RawJson);
                return await Store.UpsertSearchQueriesAsync(
                    account,
                    Marketplace.Ozon,
                    page.Items,
                    now,
                    cancellationToken);
            }),
        });
        progress.Set(progress.Counts with
        {
            FinanceOperations = await RunAnalyticsStageAsync(run, "finance", async () =>
            {
                var page = await ozonClient.GetFinanceOperationsAsync(
                    credentials,
                    from,
                    now,
                    cancellationToken);
                StoreRawPayload(run, account, "ozon.finance", FormatDateKey(from), page.RawJson);
                return await Store.UpsertFinanceOperationsAsync(
                    account,
                    Marketplace.Ozon,
                    page.Items,
                    now,
                    cancellationToken);
            }),
        });
        progress.Set(progress.Counts with
        {
            Supplies = await RunAnalyticsStageAsync(run, "supplies", async () =>
            {
                var page = await ozonClient.GetSuppliesAsync(
                    credentials,
                    from,
                    now,
                    cancellationToken);
                StoreRawPayload(run, account, "ozon.supplies", FormatDateKey(from), page.RawJson);
                return await Store.UpsertSuppliesAsync(
                    account,
                    Marketplace.Ozon,
                    page.Items,
                    now,
                    cancellationToken);
            }),
        });
        progress.Set(progress.Counts with
        {
            CompetitorPrices = await RunAnalyticsStageAsync(run, "competitors", async () =>
            {
                var page = await ozonClient.GetCompetitorPricesAsync(
                    credentials,
                    fromDate,
                    toDate,
                    cancellationToken);
                StoreRawPayload(run, account, "ozon.competitors", FormatDateKey(from), page.RawJson);
                return await Store.UpsertCompetitorPricesAsync(
                    account,
                    Marketplace.Ozon,
                    page.Items,
                    now,
                    cancellationToken);
            }),
        });
    }

    private async Task<int> RunAnalyticsStageAsync(
        SyncRun run,
        string stage,
        Func<Task<int>> action)
    {
        try
        {
            return await action();
        }
        catch (OzonApiException exception) when (exception.StatusCode is 401 or 403 or 404)
        {
            LogAnalyticsSkipped(run.Id, stage, exception.StatusCode ?? 0);
            return 0;
        }
    }

    private async Task BackfillStockHistoryAsync(
        SyncRun run,
        Account account,
        OzonCredentials credentials,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (ozonClient is not IOzonStockHistoryProvider provider)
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

        var history = await provider.GetStockHistoryAsync(credentials, from, to, cancellationToken);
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
                Marketplace.Ozon,
                day.Items
                    .Select(stock => new StockSyncData(
                        FormatId(stock.ProductId),
                        stock.OfferId,
                        Barcode: null,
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

    private static IEnumerable<OrderSyncData> BuildOrderItems(
        OzonPostingType type,
        OzonPosting posting)
    {
        var orderType = type == OzonPostingType.Fbo ? "FBO" : "FBS";
        var lastChangeAt = posting.DeliveringDate ?? posting.ShipmentDate ?? posting.InProcessAt;
        var isCanceled = IsCanceledStatus(posting.Status);

        foreach (var item in posting.Items)
        {
            var itemExternalId = BuildItemExternalId(posting.PostingNumber, item);
            var totalPrice = RoundMoney(item.Price * item.Quantity);
            yield return new OrderSyncData(
                itemExternalId,
                posting.PostingNumber,
                FormatId(item.ProductId),
                item.OfferId,
                Barcode: null,
                Quantity: item.Quantity,
                posting.InProcessAt,
                lastChangeAt,
                isCanceled,
                isCanceled ? lastChangeAt : null,
                totalPrice,
                DiscountPercent: 0m,
                Spp: 0m,
                FinishedPrice: totalPrice,
                PriceWithDiscount: totalPrice,
                orderType,
                Sticker: null,
                WarehouseName: null);
        }
    }

    private static IEnumerable<SaleSyncData> BuildSales(
        OzonPostingType type,
        OzonPosting posting)
    {
        var orderType = type == OzonPostingType.Fbo ? "FBO" : "FBS";
        var soldAt = posting.DeliveringDate ?? posting.InProcessAt;

        foreach (var item in posting.Items)
        {
            var itemExternalId = BuildItemExternalId(posting.PostingNumber, item);
            var totalPrice = RoundMoney(item.Price * item.Quantity);
            yield return new SaleSyncData(
                itemExternalId,
                posting.PostingNumber,
                itemExternalId,
                FormatId(item.ProductId),
                item.OfferId,
                Barcode: null,
                Quantity: item.Quantity,
                soldAt,
                soldAt,
                totalPrice,
                DiscountPercent: 0m,
                Spp: 0m,
                FinishedPrice: totalPrice,
                PriceWithDiscount: totalPrice,
                ForPay: totalPrice,
                IsStorno: false,
                orderType,
                Sticker: null,
                WarehouseName: null);
        }
    }

    private static bool IsCanceledStatus(string status)
        => string.Equals(status, "cancelled", StringComparison.OrdinalIgnoreCase)
            || string.Equals(status, "not_accepted", StringComparison.OrdinalIgnoreCase);

    private static bool IsDelivered(string status)
        => string.Equals(status, "delivered", StringComparison.OrdinalIgnoreCase);

    private static string BuildItemExternalId(string postingNumber, OzonPostingItem item)
        => string.Create(CultureInfo.InvariantCulture, $"{postingNumber}:{item.ProductId}");

    private static string FormatCursorKey(string? cursor)
        => $"cursor:{cursor ?? "start"}";

    private static string FormatDateKey(DateTimeOffset value)
        => string.Create(
            CultureInfo.InvariantCulture,
            $"dateFrom:{value.UtcDateTime:yyyy-MM-ddTHH:mm:ss}");

    private static string FormatId(long id)
        => id.ToString(CultureInfo.InvariantCulture);

    private static decimal RoundMoney(decimal value)
        => decimal.Round(value, 2, MidpointRounding.AwayFromZero);
}

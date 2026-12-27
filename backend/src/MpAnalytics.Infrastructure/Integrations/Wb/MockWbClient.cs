using System.Globalization;
using System.Text.Json;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Wb;
using MpAnalytics.Infrastructure.Integrations.Common;

namespace MpAnalytics.Infrastructure.Integrations.Wb;

public sealed class MockWbClient(TimeProvider timeProvider) : IWbClient, IWbStockHistoryProvider
{
    public const int HistoryDays = 30;
    public const int AdHistoryDays = 30;

    private static readonly MockProduct[] Products =
    [
        new(100001, "TSH-BASIC-01", "Футболка Oversize Basic", "Vladawa", "Футболки", "2000000000001", 1290m, 10m),
        new(100002, "TSH-GRAPHIC-02", "Футболка с принтом Графика", "Vladawa", "Футболки", "2000000000002", 1490m, 15m),
        new(100003, "TSH-LONGSLEEVE-03", "Лонгслив Хлопок", "Vladawa", "Футболки", "2000000000003", 1690m, 0m),
        new(100004, "HD-BASIC-01", "Худи Oversize Basic", "Vladawa", "Худи", "2000000000004", 3290m, 20m),
        new(100005, "HD-ZIP-02", "Зип-худи Тёплый", "Vladawa", "Худи", "2000000000005", 3990m, 10m),
        new(100006, "MUG-CERAMIC-01", "Кружка керамическая 350 мл", "Vladawa Home", "Кружки", "2000000000006", 590m, 5m),
        new(100007, "MUG-COLOR-02", "Кружка цветная 450 мл", "Vladawa Home", "Кружки", "2000000000007", 690m, 0m),
        new(100008, "THERMO-500-01", "Термокружка 500 мл", "Vladawa Home", "Термокружки", "2000000000008", 1890m, 15m),
        new(100009, "THERMO-350-02", "Термокружка компакт 350 мл", "Vladawa Home", "Термокружки", "2000000000009", 1490m, 10m),
        new(100010, "BAG-CANVAS-01", "Шоппер из хлопка", "Vladawa", "Шопперы", "2000000000010", 490m, 0m),
        new(100011, "CAP-BASE-01", "Кепка бейсболка", "Vladawa", "Кепки", "2000000000011", 990m, 5m),
        new(100012, "CAP-WINTER-02", "Кепка утеплённая", "Vladawa", "Кепки", "2000000000012", 1290m, 20m),
    ];

    private static readonly MockAdCampaign[] AdCampaigns =
    [
        new(701001, "Поиск: футболки и худи", [100001, 100004, 100005]),
        new(701002, "Каталог: кружки и термокружки", [100006, 100007, 100008]),
        new(701003, "Авто: кепки и шопперы", [100010, 100011, 100012]),
    ];

    private static readonly string[] Warehouses = ["Коледино", "Казань", "Электросталь"];
    private static readonly string[] OrderTypes = ["Курьер", "ПВЗ", "Самовывоз"];
    private static readonly JsonSerializerOptions RawJsonOptions = new(JsonSerializerDefaults.Web);

    public Task<bool> ValidateTokenAsync(string token, CancellationToken cancellationToken)
        => Task.FromResult(!string.IsNullOrWhiteSpace(token));

    public Task<WbCardsPage> GetCardsAsync(
        string token,
        WbCardsCursor? cursor,
        int limit,
        CancellationToken cancellationToken)
    {
        if (limit <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(limit), limit, "Limit must be positive.");
        }

        var startIndex = cursor is null ? 0 : checked((int)cursor.NmId);
        if (startIndex < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(cursor), cursor, "Invalid mock cursor.");
        }

        var pageProducts = Products
            .Skip(startIndex)
            .Take(limit)
            .ToArray();
        var items = pageProducts
            .Select(product => new WbCard(
                product.NmId,
                product.VendorCode,
                product.Title,
                product.Brand,
                product.Category,
                [product.Barcode]))
            .ToArray();
        var nextIndex = startIndex + items.Length;
        var nextCursor = items.Length > 0 && nextIndex < Products.Length
            ? new WbCardsCursor("mock", nextIndex)
            : null;
        var rawJson = JsonSerializer.Serialize(
            new
            {
                cards = pageProducts.Select(product => new
                {
                    nmID = product.NmId,
                    vendorCode = product.VendorCode,
                    brand = product.Brand,
                    subjectName = product.Category,
                    sizes = new[]
                    {
                        new
                        {
                            title = product.Title,
                            skus = new[] { product.Barcode },
                        },
                    },
                }),
                cursor = nextCursor is null
                    ? null
                    : new
                    {
                        updatedAt = nextCursor.UpdatedAt,
                        nmID = nextCursor.NmId,
                    },
            },
            RawJsonOptions);

        return Task.FromResult(new WbCardsPage(items, nextCursor, rawJson));
    }

    public Task<WbPricesPage> GetPricesAsync(
        string token,
        int offset,
        int limit,
        CancellationToken cancellationToken)
    {
        if (offset < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(offset), offset, "Offset must not be negative.");
        }

        if (limit <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(limit), limit, "Limit must be positive.");
        }

        var pageProducts = Products
            .Skip(offset)
            .Take(limit)
            .ToArray();
        var items = pageProducts
            .Select(product => new WbPrice(
                product.NmId,
                product.VendorCode,
                product.Price,
                product.DiscountPercent,
                product.FinalPrice,
                "RUB"))
            .ToArray();
        var nextOffset = items.Length > 0 && offset + items.Length < Products.Length
            ? offset + items.Length
            : (int?)null;
        var rawJson = JsonSerializer.Serialize(
            new
            {
                data = new
                {
                    goods = pageProducts.Select(product => new
                    {
                        nmID = product.NmId,
                        vendorCode = product.VendorCode,
                        discount = product.DiscountPercent,
                        currencyIsoCode4217 = "RUB",
                        sizes = new[]
                        {
                            new
                            {
                                price = product.Price,
                                discountedPrice = product.FinalPrice,
                                skus = new[] { product.Barcode },
                            },
                        },
                    }),
                },
            },
            RawJsonOptions);

        return Task.FromResult(new WbPricesPage(items, nextOffset, rawJson));
    }

    public Task<WbDataPage<WbStock>> GetStocksAsync(
        string token,
        DateTimeOffset dateFrom,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var day = now.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var items = Products
            .SelectMany(product => Warehouses.Select(warehouse => new WbStock(
                product.NmId,
                product.VendorCode,
                product.Barcode,
                warehouse,
                QuantityFor(product.NmId, warehouse, day))))
            .ToArray();
        var rawJson = JsonSerializer.Serialize(
            items.Select(stock => new
            {
                nmId = stock.NmId,
                supplierArticle = stock.VendorCode,
                barcode = stock.Barcode,
                warehouseName = stock.WarehouseName,
                quantity = stock.Quantity,
            }),
            RawJsonOptions);

        return Task.FromResult(new WbDataPage<WbStock>(items, rawJson));
    }

    public Task<WbDataPage<WbOrder>> GetOrdersAsync(
        string token,
        DateTimeOffset dateFrom,
        CancellationToken cancellationToken)
    {
        var universe = GenerateHistory(timeProvider.GetUtcNow());
        var items = universe.Orders
            .Where(order => order.LastChangeAt >= dateFrom)
            .OrderBy(order => order.LastChangeAt)
            .ThenBy(order => order.ExternalId, StringComparer.Ordinal)
            .ToArray();
        var rawJson = JsonSerializer.Serialize(
            items.Select(order => new
            {
                srid = order.ExternalId,
                gNumber = order.OrderNumber,
                nmId = order.NmId,
                supplierArticle = order.VendorCode,
                barcode = order.Barcode,
                date = order.OrderedAt,
                lastChangeDate = order.LastChangeAt,
                isCancel = order.IsCanceled,
                cancelDt = order.CanceledAt,
                totalPrice = order.TotalPrice,
                discountPercent = order.DiscountPercent,
                spp = order.Spp,
                finishedPrice = order.FinishedPrice,
                priceWithDisc = order.PriceWithDiscount,
                orderType = order.OrderType,
                sticker = order.Sticker,
                warehouseName = order.WarehouseName,
            }),
            RawJsonOptions);

        return Task.FromResult(new WbDataPage<WbOrder>(items, rawJson));
    }

    public Task<WbDataPage<WbSale>> GetSalesAsync(
        string token,
        DateTimeOffset dateFrom,
        CancellationToken cancellationToken)
    {
        var universe = GenerateHistory(timeProvider.GetUtcNow());
        var items = universe.Sales
            .Where(sale => sale.LastChangeAt >= dateFrom)
            .OrderBy(sale => sale.LastChangeAt)
            .ThenBy(sale => sale.ExternalId, StringComparer.Ordinal)
            .ToArray();
        var rawJson = JsonSerializer.Serialize(
            items.Select(sale => new
            {
                saleID = sale.ExternalId,
                gNumber = sale.OrderNumber,
                srid = sale.OrderItemExternalId,
                nmId = sale.NmId,
                supplierArticle = sale.VendorCode,
                barcode = sale.Barcode,
                date = sale.SoldAt,
                lastChangeDate = sale.LastChangeAt,
                totalPrice = sale.TotalPrice,
                discountPercent = sale.DiscountPercent,
                spp = sale.Spp,
                finishedPrice = sale.FinishedPrice,
                priceWithDisc = sale.PriceWithDiscount,
                forPay = sale.ForPay,
                isStorno = sale.IsStorno,
                orderType = sale.OrderType,
                sticker = sale.Sticker,
                warehouseName = sale.WarehouseName,
            }),
            RawJsonOptions);

        return Task.FromResult(new WbDataPage<WbSale>(items, rawJson));
    }

    public Task<WbDataPage<WbAdStat>> GetAdStatsAsync(
        string token,
        DateTimeOffset fromDate,
        DateTimeOffset toDate,
        CancellationToken cancellationToken)
    {
        var today = MoscowTime.ToDate(timeProvider.GetUtcNow());
        var firstAvailable = today.AddDays(-(AdHistoryDays - 1));
        var requestedStart = MoscowTime.ToDate(fromDate);
        var requestedEnd = MoscowTime.ToDate(toDate);
        var start = requestedStart < firstAvailable ? firstAvailable : requestedStart;
        var end = requestedEnd > today ? today : requestedEnd;
        if (end < start)
        {
            return Task.FromResult(new WbDataPage<WbAdStat>([], "[]"));
        }

        var dates = Enumerable
            .Range(0, end.DayNumber - start.DayNumber + 1)
            .Select(offset => start.AddDays(offset))
            .ToArray();
        var items = new List<WbAdStat>();
        var rawCampaigns = new List<object>();

        foreach (var campaign in AdCampaigns)
        {
            var campaignItems = new List<WbAdStat>();
            var rawDays = new List<object>();
            foreach (var date in dates)
            {
                var dayItems = campaign.ProductNmIds
                    .Select(nmId => BuildAdStat(campaign, Products.Single(product => product.NmId == nmId), date))
                    .ToList();
                campaignItems.AddRange(dayItems);
                rawDays.Add(new
                {
                    date = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    apps = new[]
                    {
                        new
                        {
                            appType = 32,
                            nm = dayItems.Select(item => new
                            {
                                nmId = long.Parse(item.ProductExternalId!, CultureInfo.InvariantCulture),
                                views = item.Impressions,
                                clicks = item.Clicks,
                                spend = item.Spend,
                                orders = item.Orders,
                                sum = item.AttributedRevenue,
                            }).ToArray(),
                        },
                    },
                });
            }

            items.AddRange(campaignItems);
            rawCampaigns.Add(new
            {
                advertId = campaign.CampaignId,
                campaignName = campaign.Name,
                days = rawDays,
            });
        }

        var rawJson = JsonSerializer.Serialize(rawCampaigns, RawJsonOptions);
        return Task.FromResult(new WbDataPage<WbAdStat>(items, rawJson));
    }

    public Task<WbDataPage<FunnelStatRecord>> GetFunnelAsync(
        string token,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken)
    {
        var today = MoscowTime.ToDate(timeProvider.GetUtcNow());
        var items = MockAnalyticsData.Funnel("wb", AnalyticsProducts(), fromDate, toDate, today);
        return Task.FromResult(Page(items));
    }

    public Task<WbDataPage<ReviewRecord>> GetReviewsAsync(
        string token,
        DateTimeOffset fromDate,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var items = MockAnalyticsData.Reviews("wb", AnalyticsProducts(), fromDate, now);
        return Task.FromResult(Page(items));
    }

    public Task<WbDataPage<QuestionRecord>> GetQuestionsAsync(
        string token,
        DateTimeOffset fromDate,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var items = MockAnalyticsData.Questions("wb", AnalyticsProducts(), fromDate, now);
        return Task.FromResult(Page(items));
    }

    public Task<WbDataPage<SearchQueryRecord>> GetSearchQueriesAsync(
        string token,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken)
    {
        var today = MoscowTime.ToDate(timeProvider.GetUtcNow());
        var items = MockAnalyticsData.SearchQueries("wb", AnalyticsProducts(), fromDate, toDate, today);
        return Task.FromResult(Page(items));
    }

    public Task<WbDataPage<FinanceOperationRecord>> GetFinanceOperationsAsync(
        string token,
        DateTimeOffset fromDate,
        DateTimeOffset toDate,
        CancellationToken cancellationToken)
    {
        var history = GenerateHistory(timeProvider.GetUtcNow());
        var sales = history.Sales
            .Where(sale => !sale.IsStorno)
            .Select(sale =>
            {
                var product = Products.Single(candidate => candidate.NmId == sale.NmId);
                return new MockFinanceSale(
                    sale.ExternalId,
                    sale.OrderNumber,
                    FormatId(product.NmId),
                    sale.VendorCode ?? product.VendorCode,
                    product.Title,
                    product.Category,
                    sale.SoldAt,
                    sale.FinishedPrice,
                    1);
            })
            .ToList();
        var items = MockAnalyticsData.FinanceOperations(
            "wb",
            sales,
            fromDate,
            toDate,
            commissionRate: 0.20m);
        return Task.FromResult(Page(items));
    }

    public Task<WbDataPage<SupplyRecord>> GetSuppliesAsync(
        string token,
        DateTimeOffset fromDate,
        DateTimeOffset toDate,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var items = MockAnalyticsData.Supplies("wb", Warehouses, now)
            .Where(supply => supply.PlannedAt >= fromDate && supply.PlannedAt <= toDate)
            .ToList();
        return Task.FromResult(Page(items));
    }

    private static List<MockAnalyticsProduct> AnalyticsProducts()
        => Products
            .Select(product => new MockAnalyticsProduct(
                FormatId(product.NmId),
                product.VendorCode,
                product.Title,
                product.Category,
                product.FinalPrice))
            .ToList();

    private static WbDataPage<T> Page<T>(IReadOnlyList<T> items)
        => new(items, JsonSerializer.Serialize(new { items }, RawJsonOptions));

    private static string FormatId(long nmId)
        => nmId.ToString(CultureInfo.InvariantCulture);

    public Task<IReadOnlyList<WbStockHistoryDay>> GetStockHistoryAsync(
        string token,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken)
    {
        var today = MoscowTime.ToDate(timeProvider.GetUtcNow());
        var lastPastDay = today.AddDays(-1);
        var end = toDate > lastPastDay ? lastPastDay : toDate;
        if (end < fromDate)
        {
            return Task.FromResult<IReadOnlyList<WbStockHistoryDay>>([]);
        }

        var days = new List<WbStockHistoryDay>();
        for (var date = fromDate; date <= end; date = date.AddDays(1))
        {
            var day = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var items = Products
                .SelectMany(product => Warehouses.Select(warehouse => new WbStock(
                    product.NmId,
                    product.VendorCode,
                    product.Barcode,
                    warehouse,
                    QuantityFor(product.NmId, warehouse, day))))
                .ToArray();
            days.Add(new WbStockHistoryDay(date, items));
        }

        return Task.FromResult<IReadOnlyList<WbStockHistoryDay>>(days);
    }

    private static WbAdStat BuildAdStat(MockAdCampaign campaign, MockProduct product, DateOnly date)
    {
        var rng = new DeterministicRng(Fnv1a(
            string.Create(
                CultureInfo.InvariantCulture,
                $"wb-mock-ads:{date:yyyy-MM-dd}:{campaign.CampaignId}:{product.NmId}")));
        var impressions = rng.Next(150, 1500);
        var clicks = Math.Min(impressions, Math.Max(1, impressions / rng.Next(20, 45)));
        var orders = rng.Next(0, 100) < 55 ? 0 : Math.Min(clicks, rng.Next(1, 5));
        var spend = RoundMoney(clicks * (7m + rng.Next(0, 18)));
        var revenue = RoundMoney(orders * product.FinalPrice);
        return new WbAdStat(
            date,
            campaign.CampaignId.ToString(CultureInfo.InvariantCulture),
            campaign.Name,
            product.NmId.ToString(CultureInfo.InvariantCulture),
            impressions,
            clicks,
            spend,
            revenue,
            orders);
    }

    private static int QuantityFor(long nmId, string warehouse, string day)
    {
        var hash = Fnv1a($"{nmId}:{warehouse}:{day}");
        if (hash % 100 < 8)
        {
            return 0;
        }

        return 3 + (int)((hash >> 8) % 120);
    }

    private static MockHistory GenerateHistory(DateTimeOffset now)
    {
        var currentHourIndex = now.ToUnixTimeSeconds() / 3600;
        var startHourIndex = currentHourIndex - (HistoryDays * 24);
        var orders = new List<WbOrder>();
        var sales = new List<WbSale>();

        for (var hourIndex = startHourIndex; hourIndex <= currentHourIndex; hourIndex++)
        {
            var hourStart = DateTimeOffset.FromUnixTimeSeconds(hourIndex * 3600);
            var rng = new DeterministicRng(Fnv1a($"wb-mock-orders:{hourIndex}"));
            var countRoll = rng.Next(0, 100);
            var orderCount = countRoll < 52 ? 0 : countRoll < 86 ? 1 : 2;

            for (var orderIndex = 0; orderIndex < orderCount; orderIndex++)
            {
                var product = Products[rng.Next(0, Products.Length)];
                var secondsInHour = rng.Next(0, 3600);
                var spp = rng.Next(0, 6);
                var orderType = OrderTypes[rng.Next(0, OrderTypes.Length)];
                var warehouse = Warehouses[rng.Next(0, Warehouses.Length)];
                var cancelCandidate = rng.Next(0, 100) < 12;
                var cancelAfterSeconds = rng.Next(300, 7200);
                var saleDelayHours = rng.Next(24, 73);
                var commissionPercent = rng.Next(15, 26);
                var returnCandidate = rng.Next(0, 100) < 7;
                var returnDelayHours = rng.Next(24, 121);

                var orderedAt = hourStart.AddSeconds(secondsInHour);
                if (orderedAt > now)
                {
                    continue;
                }

                var canceledAtCandidate = orderedAt.AddSeconds(cancelAfterSeconds);
                var isCanceled = cancelCandidate && canceledAtCandidate <= now;
                var canceledAt = isCanceled ? canceledAtCandidate : (DateTimeOffset?)null;
                var lastChangeAt = isCanceled ? canceledAtCandidate : orderedAt;

                var orderNumber = (5_000_000_000L + (hourIndex * 10L) + orderIndex)
                    .ToString(CultureInfo.InvariantCulture);
                var srid = $"srid-{orderNumber}";
                var totalPrice = product.Price;
                var priceWithDiscount = product.FinalPrice;
                var finishedPrice = RoundMoney(priceWithDiscount * (1 - (spp / 100m)));
                var sticker = $"STK-{hourIndex}-{orderIndex}";

                orders.Add(new WbOrder(
                    srid,
                    orderNumber,
                    product.NmId,
                    product.VendorCode,
                    product.Barcode,
                    orderedAt,
                    lastChangeAt,
                    isCanceled,
                    canceledAt,
                    totalPrice,
                    product.DiscountPercent,
                    spp,
                    finishedPrice,
                    priceWithDiscount,
                    orderType,
                    sticker,
                    warehouse));

                if (isCanceled)
                {
                    continue;
                }

                var soldAt = orderedAt.AddHours(saleDelayHours);
                if (soldAt > now)
                {
                    continue;
                }

                var forPay = RoundMoney(finishedPrice * (1 - (commissionPercent / 100m)));
                sales.Add(new WbSale(
                    $"S-{orderNumber}",
                    orderNumber,
                    srid,
                    product.NmId,
                    product.VendorCode,
                    product.Barcode,
                    soldAt,
                    soldAt,
                    totalPrice,
                    product.DiscountPercent,
                    spp,
                    finishedPrice,
                    priceWithDiscount,
                    forPay,
                    IsStorno: false,
                    orderType,
                    sticker,
                    warehouse));

                if (!returnCandidate)
                {
                    continue;
                }

                var returnAt = soldAt.AddHours(returnDelayHours);
                if (returnAt > now)
                {
                    continue;
                }

                sales.Add(new WbSale(
                    $"R-{orderNumber}",
                    orderNumber,
                    srid,
                    product.NmId,
                    product.VendorCode,
                    product.Barcode,
                    returnAt,
                    returnAt,
                    -totalPrice,
                    product.DiscountPercent,
                    spp,
                    -finishedPrice,
                    -priceWithDiscount,
                    -forPay,
                    IsStorno: true,
                    orderType,
                    sticker,
                    warehouse));
            }
        }

        return new MockHistory(orders, sales);
    }

    private static decimal RoundMoney(decimal value)
        => decimal.Round(value, 2, MidpointRounding.AwayFromZero);

    private static ulong Fnv1a(string value)
    {
        const ulong offsetBasis = 14695981039346656037UL;
        const ulong prime = 1099511628211UL;

        var hash = offsetBasis;
        foreach (var character in value)
        {
            hash ^= character;
            hash *= prime;
        }

        return hash;
    }

    private sealed record MockProduct(
        long NmId,
        string VendorCode,
        string Title,
        string Brand,
        string Category,
        string Barcode,
        decimal Price,
        decimal DiscountPercent)
    {
        public decimal FinalPrice => RoundMoney(Price * (1 - (DiscountPercent / 100m)));
    }

    private sealed record MockHistory(List<WbOrder> Orders, List<WbSale> Sales);

    private sealed record MockAdCampaign(long CampaignId, string Name, long[] ProductNmIds);

    private struct DeterministicRng(ulong seed)
    {
        private ulong state = seed;

        public ulong NextUInt64()
        {
            state += 0x9E3779B97F4A7C15UL;
            var value = state;
            value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9UL;
            value = (value ^ (value >> 27)) * 0x94D049BB133111EBUL;
            return value ^ (value >> 31);
        }

        public int Next(int minInclusive, int maxExclusive)
            => minInclusive + (int)(NextUInt64() % (ulong)(maxExclusive - minInclusive));
    }
}

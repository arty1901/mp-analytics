using System.Globalization;
using System.Text.Json;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Ozon;
using MpAnalytics.Infrastructure.Integrations.Common;

namespace MpAnalytics.Infrastructure.Integrations.Ozon;

public sealed class MockOzonClient(TimeProvider timeProvider) : IOzonClient, IOzonStockHistoryProvider
{
    public const int HistoryDays = 30;
    public const int AdHistoryDays = 30;

    private static readonly MockProduct[] Products =
    [
        new(300001, "TSH-BASIC-01", "3000000000001", "Футболка Oversize Basic", "Vladawa", "Футболки", 1290m, 10m),
        new(300002, "TSH-GRAPHIC-02", "3000000000002", "Футболка с принтом Графика", "Vladawa", "Футболки", 1490m, 15m),
        new(300003, "tsh-longsleeve-03", "3000000000003", "Лонгслив Хлопок", "Vladawa", "Футболки", 1690m, 0m),
        new(300004, "HD-BASIC-01", "3000000000004", "Худи Oversize Basic", "Vladawa", "Худи", 3290m, 20m),
        new(300005, "HD-ZIP-02", "3000000000005", "Зип-худи Тёплый", "Vladawa", "Худи", 3990m, 10m),
        new(300006, "MUG-CERAMIC-01", "3000000000006", "Кружка керамическая 350 мл", "Vladawa Home", "Кружки", 590m, 5m),
        new(300007, "OZON-MUG-COLOR-450", "2000000000007", "Кружка цветная 450 мл", "Vladawa Home", "Кружки", 690m, 0m),
        new(300008, "THERMO-500-01", "3000000000008", "Термокружка 500 мл", "Vladawa Home", "Термокружки", 1890m, 15m),
        new(300009, "THERMO-350-02", "3000000000009", "Термокружка компакт 350 мл", "Vladawa Home", "Термокружки", 1490m, 10m),
        new(300010, "BAG-CANVAS-01", "3000000000010", "Шоппер из хлопка", "Vladawa", "Шопперы", 490m, 0m),
        new(300011, "CAP-BASE-01", "3000000000011", "Кепка бейсболка", "Vladawa", "Кепки", 990m, 5m),
        new(300012, "OZON-EXCLUSIVE-01", "3000000000012", "Кружка Ozon Exclusive", "Vladawa Home", "Кружки", 750m, 0m),
    ];

    private static readonly MockAdCampaign[] AdCampaigns =
    [
        new(901, "Ozon Поиск: футболки и худи", [300001, 300002, 300004]),
        new(902, "Ozon Трафареты: кружки", [300006, 300007, 300008]),
    ];

    private static readonly JsonSerializerOptions RawJsonOptions = new(JsonSerializerDefaults.Web);

    public Task<bool> ValidateCredentialsAsync(
        OzonCredentials credentials,
        CancellationToken cancellationToken)
        => Task.FromResult(
            !string.IsNullOrWhiteSpace(credentials.ClientId)
            && !string.IsNullOrWhiteSpace(credentials.ApiKey));

    public Task<OzonProductsPage> GetProductsAsync(
        OzonCredentials credentials,
        string? lastId,
        int limit,
        CancellationToken cancellationToken)
    {
        if (limit <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(limit), limit, "Limit must be positive.");
        }

        var startIndex = ParseOffset(lastId, nameof(lastId));
        var pageProducts = Products
            .Skip(startIndex)
            .Take(limit)
            .ToArray();
        var nextIndex = startIndex + pageProducts.Length;
        var nextLastId = pageProducts.Length > 0 && nextIndex < Products.Length
            ? nextIndex.ToString(CultureInfo.InvariantCulture)
            : null;
        var items = pageProducts
            .Select(product => new OzonProductListItem(product.ProductId, product.OfferId, Archived: false))
            .ToArray();
        var rawJson = JsonSerializer.Serialize(
            new
            {
                result = new
                {
                    items = pageProducts.Select(product => new
                    {
                        product_id = product.ProductId,
                        offer_id = product.OfferId,
                        archived = false,
                    }),
                    total = Products.Length,
                    last_id = nextLastId ?? string.Empty,
                },
            },
            RawJsonOptions);

        return Task.FromResult(new OzonProductsPage(items, nextLastId, rawJson));
    }

    public Task<OzonProductInfoPage> GetProductInfoAsync(
        OzonCredentials credentials,
        IReadOnlyList<long> productIds,
        CancellationToken cancellationToken)
    {
        var requested = productIds.ToHashSet();
        var matched = Products
            .Where(product => requested.Contains(product.ProductId))
            .ToArray();
        var items = matched
            .Select(product => new OzonProductInfo(
                product.ProductId,
                product.OfferId,
                product.Sku,
                product.Title,
                product.Brand,
                [product.Barcode],
                product.Category))
            .ToArray();
        var rawJson = JsonSerializer.Serialize(
            new
            {
                items = matched.Select(product => new
                {
                    id = product.ProductId,
                    offer_id = product.OfferId,
                    sku = product.Sku,
                    name = product.Title,
                    barcode = product.Barcode,
                    barcodes = new[] { product.Barcode },
                    brand = product.Brand,
                    category_name = product.Category,
                    category_id = CategoryIdFor(product.Category),
                }),
            },
            RawJsonOptions);

        return Task.FromResult(new OzonProductInfoPage(items, rawJson));
    }

    public Task<OzonPricesPage> GetPricesAsync(
        OzonCredentials credentials,
        string? cursor,
        int limit,
        CancellationToken cancellationToken)
    {
        if (limit <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(limit), limit, "Limit must be positive.");
        }

        var offset = ParseOffset(cursor, nameof(cursor));
        var pageProducts = Products
            .Skip(offset)
            .Take(limit)
            .ToArray();
        var nextIndex = offset + pageProducts.Length;
        var nextCursor = pageProducts.Length > 0 && nextIndex < Products.Length
            ? nextIndex.ToString(CultureInfo.InvariantCulture)
            : null;
        var items = pageProducts
            .Select(product => new OzonPrice(
                product.ProductId,
                product.OfferId,
                product.Price,
                product.DiscountPercent,
                product.FinalPrice,
                "RUB"))
            .ToArray();
        var rawJson = JsonSerializer.Serialize(
            new
            {
                cursor = nextCursor ?? string.Empty,
                items = pageProducts.Select(product => new
                {
                    product_id = product.ProductId,
                    offer_id = product.OfferId,
                    price = new
                    {
                        price = FormatMoney(product.FinalPrice),
                        old_price = FormatMoney(product.Price),
                        currency_code = "RUB",
                    },
                }),
                total = Products.Length,
            },
            RawJsonOptions);

        return Task.FromResult(new OzonPricesPage(items, nextCursor, rawJson));
    }

    public Task<OzonStocksPage> GetStocksAsync(
        OzonCredentials credentials,
        string? cursor,
        int limit,
        CancellationToken cancellationToken)
    {
        if (limit <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(limit), limit, "Limit must be positive.");
        }

        var offset = ParseOffset(cursor, nameof(cursor));
        var day = timeProvider.GetUtcNow().UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var pageProducts = Products
            .Skip(offset)
            .Take(limit)
            .ToArray();
        var nextIndex = offset + pageProducts.Length;
        var nextCursor = pageProducts.Length > 0 && nextIndex < Products.Length
            ? nextIndex.ToString(CultureInfo.InvariantCulture)
            : null;
        var items = pageProducts
            .SelectMany(product => new[]
            {
                new OzonProductStock(
                    product.ProductId,
                    product.OfferId,
                    "FBO",
                    QuantityFor(product.ProductId, "fbo", day)),
                new OzonProductStock(
                    product.ProductId,
                    product.OfferId,
                    "FBS",
                    QuantityFor(product.ProductId, "fbs", day)),
            })
            .ToArray();
        var rawJson = JsonSerializer.Serialize(
            new
            {
                cursor = nextCursor ?? string.Empty,
                items = pageProducts.Select(product => new
                {
                    product_id = product.ProductId,
                    offer_id = product.OfferId,
                    stocks = new[]
                    {
                        new
                        {
                            type = "fbo",
                            present = QuantityFor(product.ProductId, "fbo", day),
                            reserved = 0,
                        },
                        new
                        {
                            type = "fbs",
                            present = QuantityFor(product.ProductId, "fbs", day),
                            reserved = 0,
                        },
                    },
                }),
                total = Products.Length,
            },
            RawJsonOptions);

        return Task.FromResult(new OzonStocksPage(items, nextCursor, rawJson));
    }

    public Task<OzonPostingsPage> GetPostingsAsync(
        OzonCredentials credentials,
        OzonPostingType type,
        DateTimeOffset dateFrom,
        DateTimeOffset dateTo,
        string? cursor,
        int limit,
        CancellationToken cancellationToken)
    {
        var offset = 0;
        if (!string.IsNullOrEmpty(cursor)
            && (!int.TryParse(cursor, NumberStyles.None, CultureInfo.InvariantCulture, out offset) || offset < 0))
        {
            throw new ArgumentException("Cursor must be empty or a non-negative offset.", nameof(cursor));
        }

        if (limit <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(limit), limit, "Limit must be positive.");
        }

        var history = GenerateHistory(timeProvider.GetUtcNow());
        var filtered = history
            .Where(entry => entry.Type == type
                && entry.Posting.InProcessAt >= dateFrom
                && entry.Posting.InProcessAt <= dateTo)
            .OrderBy(entry => entry.Posting.InProcessAt)
            .ThenBy(entry => entry.Posting.PostingNumber, StringComparer.Ordinal)
            .Select(entry => entry.Posting)
            .ToArray();
        var page = filtered
            .Skip(offset)
            .Take(limit)
            .ToArray();
        var hasMore = offset + page.Length < filtered.Length;
        var nextCursor = hasMore
            ? (offset + page.Length).ToString(CultureInfo.InvariantCulture)
            : null;
        var rawJson = SerializePostings(type, page, hasMore);

        return Task.FromResult(new OzonPostingsPage(page, hasMore, nextCursor, rawJson));
    }

    public Task<OzonAdStatsPage> GetAdStatsAsync(
        OzonCredentials credentials,
        DateTimeOffset fromDate,
        DateTimeOffset toDate,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(credentials.PerformanceApiKey))
        {
            return Task.FromResult(new OzonAdStatsPage([], """{"rows":[]}"""));
        }

        var today = MoscowTime.ToDate(timeProvider.GetUtcNow());
        var firstAvailable = today.AddDays(-(AdHistoryDays - 1));
        var requestedStart = MoscowTime.ToDate(fromDate);
        var requestedEnd = MoscowTime.ToDate(toDate);
        var start = requestedStart < firstAvailable ? firstAvailable : requestedStart;
        var end = requestedEnd > today ? today : requestedEnd;
        if (end < start)
        {
            return Task.FromResult(new OzonAdStatsPage([], """{"rows":[]}"""));
        }

        var items = new List<OzonAdStat>();
        foreach (var campaign in AdCampaigns)
        {
            for (var date = start; date <= end; date = date.AddDays(1))
            {
                foreach (var productId in campaign.ProductIds)
                {
                    var product = Products.Single(candidate => candidate.ProductId == productId);
                    items.Add(BuildAdStat(campaign, product, date));
                }
            }
        }

        var rawJson = JsonSerializer.Serialize(
            new
            {
                campaigns = AdCampaigns.Select(campaign => new
                {
                    campaignId = campaign.CampaignId,
                    name = campaign.Name,
                }).ToArray(),
                rows = items.Select(item => new
                {
                    campaignId = long.Parse(item.CampaignExternalId, CultureInfo.InvariantCulture),
                    date = item.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    sku = item.ProductExternalId,
                    views = item.Impressions,
                    clicks = item.Clicks,
                    expense = item.Spend,
                    sum = item.AttributedRevenue,
                    orders = item.Orders,
                }).ToArray(),
            },
            RawJsonOptions);
        return Task.FromResult(new OzonAdStatsPage(items, rawJson));
    }

    public Task<OzonDataPage<FunnelStatRecord>> GetFunnelAsync(
        OzonCredentials credentials,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken)
    {
        var today = MoscowTime.ToDate(timeProvider.GetUtcNow());
        var items = MockAnalyticsData.Funnel("ozon", AnalyticsProducts(), fromDate, toDate, today);
        return Task.FromResult(Page(items));
    }

    public Task<OzonDataPage<ReviewRecord>> GetReviewsAsync(
        OzonCredentials credentials,
        DateTimeOffset fromDate,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var items = MockAnalyticsData.Reviews("ozon", AnalyticsProducts(), fromDate, now);
        return Task.FromResult(Page(items));
    }

    public Task<OzonDataPage<QuestionRecord>> GetQuestionsAsync(
        OzonCredentials credentials,
        DateTimeOffset fromDate,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var items = MockAnalyticsData.Questions("ozon", AnalyticsProducts(), fromDate, now);
        return Task.FromResult(Page(items));
    }

    public Task<OzonDataPage<SearchQueryRecord>> GetSearchQueriesAsync(
        OzonCredentials credentials,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken)
    {
        var today = MoscowTime.ToDate(timeProvider.GetUtcNow());
        var items = MockAnalyticsData.SearchQueries("ozon", AnalyticsProducts(), fromDate, toDate, today);
        return Task.FromResult(Page(items));
    }

    public Task<OzonDataPage<FinanceOperationRecord>> GetFinanceOperationsAsync(
        OzonCredentials credentials,
        DateTimeOffset fromDate,
        DateTimeOffset toDate,
        CancellationToken cancellationToken)
    {
        var history = GenerateHistory(timeProvider.GetUtcNow());
        var sales = new List<MockFinanceSale>();
        foreach (var entry in history.Where(entry =>
            string.Equals(entry.Posting.Status, "delivered", StringComparison.OrdinalIgnoreCase)))
        {
            var soldAt = entry.Posting.DeliveringDate ?? entry.Posting.InProcessAt;
            foreach (var item in entry.Posting.Items)
            {
                var product = Products.Single(candidate => candidate.ProductId == item.ProductId);
                sales.Add(new MockFinanceSale(
                    $"{entry.Posting.PostingNumber}:{item.ProductId}",
                    entry.Posting.PostingNumber,
                    FormatId(item.ProductId),
                    item.OfferId ?? product.OfferId,
                    product.Title,
                    product.Category,
                    soldAt,
                    RoundMoney(item.Price * item.Quantity),
                    item.Quantity));
            }
        }

        var operations = MockAnalyticsData.FinanceOperations(
            "ozon",
            sales,
            fromDate,
            toDate,
            commissionRate: 0.15m);
        return Task.FromResult(Page(operations));
    }

    public Task<OzonDataPage<SupplyRecord>> GetSuppliesAsync(
        OzonCredentials credentials,
        DateTimeOffset fromDate,
        DateTimeOffset toDate,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var items = MockAnalyticsData.Supplies("ozon", ["Хоргос", "Тула", "Электросталь"], now)
            .Where(supply => supply.PlannedAt >= fromDate && supply.PlannedAt <= toDate)
            .ToList();
        return Task.FromResult(Page(items));
    }

    public Task<OzonDataPage<CompetitorPriceRecord>> GetCompetitorPricesAsync(
        OzonCredentials credentials,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken)
    {
        var today = MoscowTime.ToDate(timeProvider.GetUtcNow());
        var items = MockAnalyticsData.CompetitorPrices(
            "ozon",
            AnalyticsProducts(),
            ["Конкурент A", "Конкурент B"],
            fromDate,
            toDate,
            today);
        return Task.FromResult(Page(items));
    }

    private static List<MockAnalyticsProduct> AnalyticsProducts()
        => Products
            .Select(product => new MockAnalyticsProduct(
                FormatId(product.ProductId),
                product.OfferId,
                product.Title,
                product.Category,
                product.FinalPrice))
            .ToList();

    private static OzonDataPage<T> Page<T>(IReadOnlyList<T> items)
        => new(items, JsonSerializer.Serialize(new { items }, RawJsonOptions));

    private static string FormatId(long productId)
        => productId.ToString(CultureInfo.InvariantCulture);

    public Task<IReadOnlyList<OzonStockHistoryDay>> GetStockHistoryAsync(
        OzonCredentials credentials,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken)
    {
        var today = MoscowTime.ToDate(timeProvider.GetUtcNow());
        var lastPastDay = today.AddDays(-1);
        var end = toDate > lastPastDay ? lastPastDay : toDate;
        if (end < fromDate)
        {
            return Task.FromResult<IReadOnlyList<OzonStockHistoryDay>>([]);
        }

        var days = new List<OzonStockHistoryDay>();
        for (var date = fromDate; date <= end; date = date.AddDays(1))
        {
            var day = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var items = Products
                .SelectMany(product => new[]
                {
                    new OzonProductStock(
                        product.ProductId,
                        product.OfferId,
                        "FBO",
                        QuantityFor(product.ProductId, "fbo", day)),
                    new OzonProductStock(
                        product.ProductId,
                        product.OfferId,
                        "FBS",
                        QuantityFor(product.ProductId, "fbs", day)),
                })
                .ToArray();
            days.Add(new OzonStockHistoryDay(date, items));
        }

        return Task.FromResult<IReadOnlyList<OzonStockHistoryDay>>(days);
    }

    private static OzonAdStat BuildAdStat(MockAdCampaign campaign, MockProduct product, DateOnly date)
    {
        var rng = new DeterministicRng(Fnv1a(
            string.Create(
                CultureInfo.InvariantCulture,
                $"ozon-mock-ads:{date:yyyy-MM-dd}:{campaign.CampaignId}:{product.ProductId}")));
        var impressions = rng.Next(120, 1200);
        var clicks = Math.Min(impressions, Math.Max(1, impressions / rng.Next(18, 42)));
        var orders = rng.Next(0, 100) < 58 ? 0 : Math.Min(clicks, rng.Next(1, 5));
        var spend = RoundMoney(clicks * (6m + rng.Next(0, 16)));
        var revenue = RoundMoney(orders * product.FinalPrice);
        return new OzonAdStat(
            date,
            campaign.CampaignId.ToString(CultureInfo.InvariantCulture),
            campaign.Name,
            product.ProductId.ToString(CultureInfo.InvariantCulture),
            impressions,
            clicks,
            spend,
            revenue,
            orders);
    }

    private static string SerializePostings(
        OzonPostingType type,
        IReadOnlyList<OzonPosting> postings,
        bool hasMore)
    {
        var payload = postings
            .Select(posting => new
            {
                posting_number = posting.PostingNumber,
                status = posting.Status,
                in_process_at = posting.InProcessAt,
                shipment_date = posting.ShipmentDate,
                delivering_date = posting.DeliveringDate,
                products = posting.Items.Select(item => new
                {
                    product_id = item.ProductId,
                    offer_id = item.OfferId,
                    sku = item.Sku,
                    name = item.Name,
                    quantity = item.Quantity,
                    price = FormatMoney(item.Price),
                }).ToArray(),
            })
            .ToArray();
        object raw = type == OzonPostingType.Fbo
            ? (object)new { result = payload }
            : new { result = new { postings = payload, has_next = hasMore } };
        return JsonSerializer.Serialize(raw, RawJsonOptions);
    }

    private static int ParseOffset(string? cursor, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(cursor))
        {
            return 0;
        }

        if (!int.TryParse(cursor, NumberStyles.Integer, CultureInfo.InvariantCulture, out var offset)
            || offset < 0)
        {
            throw new ArgumentException("Mock cursor must be a non-negative integer.", parameterName);
        }

        return offset;
    }

    private static int QuantityFor(long productId, string warehouse, string day)
    {
        if (productId == 300012 && warehouse == "fbo")
        {
            return 0;
        }

        if (productId == 300007 && warehouse == "fbs")
        {
            return 0;
        }

        var hash = Fnv1a($"ozon:{productId}:{warehouse}:{day}");
        if (hash % 100 < 10)
        {
            return 0;
        }

        return 2 + (int)((hash >> 8) % 60);
    }

    private static List<MockPosting> GenerateHistory(DateTimeOffset now)
    {
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var startDate = today.AddDays(-(HistoryDays - 1));
        var postings = new List<MockPosting>();

        for (var dayIndex = 0; dayIndex < HistoryDays; dayIndex++)
        {
            var day = startDate.AddDays(dayIndex);
            var dayStart = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            var rng = new DeterministicRng(Fnv1a($"ozon-mock-postings:{day:yyyy-MM-dd}"));
            var count = rng.Next(11, 17);

            for (var index = 0; index < count; index++)
            {
                var product = Products[rng.Next(0, Products.Length)];
                var isFbo = rng.Next(0, 100) < 45;
                var quantity = rng.Next(0, 100) < 82 ? 1 : 2;
                var secondsInDay = rng.Next(0, 86400);
                var statusRoll = rng.Next(0, 100);
                var deliveryDelayHours = rng.Next(24, 72);
                var shipmentDelayHours = rng.Next(2, 8);

                var inProcessAt = dayStart.AddSeconds(secondsInDay);
                if (inProcessAt > now)
                {
                    continue;
                }

                var (status, shipmentDate, deliveringDate) = ResolveStatus(
                    inProcessAt,
                    statusRoll,
                    shipmentDelayHours,
                    deliveryDelayHours,
                    now);
                var postingType = isFbo ? OzonPostingType.Fbo : OzonPostingType.Fbs;
                var prefix = isFbo ? "FBO" : "FBS";
                var postingNumber = string.Create(
                    CultureInfo.InvariantCulture,
                    $"{prefix}-{dayIndex + 1:D3}-{index + 1:D3}");
                var item = new OzonPostingItem(
                    product.ProductId,
                    product.OfferId,
                    product.Sku,
                    product.Title,
                    quantity,
                    product.FinalPrice);

                postings.Add(new MockPosting(
                    postingType,
                    new OzonPosting(
                        postingNumber,
                        status,
                        inProcessAt,
                        shipmentDate,
                        deliveringDate,
                        [item])));
            }
        }

        return postings;
    }

    private static (string Status, DateTimeOffset? ShipmentDate, DateTimeOffset? DeliveringDate)
        ResolveStatus(
            DateTimeOffset inProcessAt,
            int statusRoll,
            int shipmentDelayHours,
            int deliveryDelayHours,
            DateTimeOffset now)
    {
        var candidateShipment = inProcessAt.AddHours(shipmentDelayHours);
        if (statusRoll < 78)
        {
            var candidateDelivering = inProcessAt.AddHours(deliveryDelayHours);
            if (candidateDelivering <= now)
            {
                return ("delivered", candidateShipment, candidateDelivering);
            }

            return ("delivering", candidateShipment <= now ? candidateShipment : null, null);
        }

        if (statusRoll < 90)
        {
            return ("cancelled", null, null);
        }

        return ("delivering", candidateShipment <= now ? candidateShipment : null, null);
    }

    private static string FormatMoney(decimal value)
        => value.ToString("0.00", CultureInfo.InvariantCulture);

    private static int CategoryIdFor(string category)
        => category switch
        {
            "Футболки" => 1701,
            "Худи" => 1702,
            "Кружки" => 1703,
            "Термокружки" => 1704,
            "Шопперы" => 1705,
            "Кепки" => 1706,
            _ => 1700,
        };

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
        long ProductId,
        string OfferId,
        string Barcode,
        string Title,
        string Brand,
        string Category,
        decimal Price,
        decimal DiscountPercent)
    {
        public long Sku => 170_000_000L + ProductId;

        public decimal FinalPrice => RoundMoney(Price * (1 - (DiscountPercent / 100m)));
    }

    private sealed record MockPosting(OzonPostingType Type, OzonPosting Posting);

    private sealed record MockAdCampaign(long CampaignId, string Name, long[] ProductIds);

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

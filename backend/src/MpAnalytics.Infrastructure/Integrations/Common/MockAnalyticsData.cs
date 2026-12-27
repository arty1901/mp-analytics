using System.Globalization;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Metrics;

namespace MpAnalytics.Infrastructure.Integrations.Common;

internal sealed record MockAnalyticsProduct(
    string ExternalId,
    string VendorCode,
    string Title,
    string Category,
    decimal FinalPrice);

internal sealed record MockFinanceSale(
    string ExternalId,
    string? OrderNumber,
    string ProductExternalId,
    string? VendorCode,
    string Title,
    string Category,
    DateTimeOffset SoldAt,
    decimal Revenue,
    int Quantity);

internal static class MockAnalyticsData
{
    public const int HistoryDays = 30;

    private static readonly string[] ReviewTexts =
    [
        "Отличное качество, всё понравилось, рекомендую.",
        "Товар соответствует описанию, доставка быстрая.",
        "Хорошая вещь за свои деньги, упаковка аккуратная.",
        "Качество порадовало, размер совпадает.",
        "Пришло быстро, но упаковка была немного помята.",
        "Нормально, но цвет чуть темнее, чем на фото.",
        "Не подошёл размер, пришлось возвращать.",
        "Брак: шов разошёлся после первой стирки.",
        "Доставка задержалась на неделю, продавец не отвечал.",
        "Товар хороший. Вопросы: seller@example.test, +7 (999) 000-00-11",
        "Отличный выбор! Подробности на https://example.test/item",
        "Ожидал большего, материал тонкий.",
    ];

    private static readonly string[] QuestionTexts =
    [
        "Когда товар снова будет в наличии?",
        "Подскажите размеры в наличии.",
        "Можно ли забрать сегодня?",
        "Какая гарантия на товар?",
        "Будет ли другой цвет?",
    ];

    public static List<FunnelStatRecord> Funnel(
        string prefix,
        IReadOnlyList<MockAnalyticsProduct> products,
        DateOnly fromDate,
        DateOnly toDate,
        DateOnly today)
    {
        var (start, end) = ClampDays(fromDate, toDate, today);
        var result = new List<FunnelStatRecord>();
        for (var date = start; date <= end; date = date.AddDays(1))
        {
            foreach (var product in products)
            {
                var rng = new Rng(Fnv1a($"{prefix}-funnel:{date:yyyy-MM-dd}:{product.ExternalId}"));
                var views = rng.Next(40, 520);
                var addToCart = views > 0 ? Math.Max(1, views * rng.Next(8, 21) / 100) : 0;
                var orders = addToCart > 0 ? Math.Max(1, addToCart * rng.Next(35, 66) / 100) : 0;
                var buyouts = orders > 0 ? Math.Max(0, orders * rng.Next(75, 97) / 100) : 0;
                result.Add(new FunnelStatRecord(
                    date,
                    product.ExternalId,
                    product.VendorCode,
                    product.Category,
                    views,
                    addToCart,
                    orders,
                    buyouts));
            }
        }

        return result;
    }

    public static List<ReviewRecord> Reviews(
        string prefix,
        IReadOnlyList<MockAnalyticsProduct> products,
        DateTimeOffset fromDate,
        DateTimeOffset now)
    {
        var today = MoscowTime.ToDate(now);
        var result = new List<ReviewRecord>();
        for (var offset = HistoryDays - 1; offset >= 0; offset--)
        {
            var day = today.AddDays(-offset);
            for (var index = 0; index < 2; index++)
            {
                var product = products[(offset * 2 + index) % products.Count];
                var rng = new Rng(Fnv1a($"{prefix}-review:{day:yyyy-MM-dd}:{product.ExternalId}:{index}"));
                var ratingRoll = rng.Next(0, 100);
                var rating = ratingRoll < 45 ? 5 : ratingRoll < 70 ? 4 : ratingRoll < 85 ? 3 : ratingRoll < 93 ? 2 : 1;
                var createdAt = MoscowTime.DayStartUtc(day).AddHours(9 + index * 6 + rng.Next(0, 4));
                if (createdAt < fromDate || createdAt > now)
                {
                    continue;
                }

                var textIndex = (offset + index + product.ExternalId.GetHashCode(StringComparison.Ordinal)) % ReviewTexts.Length;
                if (textIndex < 0)
                {
                    textIndex = -textIndex;
                }

                var text = rating <= 2
                    ? ReviewTexts[5 + textIndex % (ReviewTexts.Length - 5)]
                    : ReviewTexts[textIndex % 5];
                DateTimeOffset? respondedAt = null;
                if (rng.Next(0, 100) < 68)
                {
                    var candidate = createdAt.AddHours(rng.Next(1, 49));
                    if (candidate <= now)
                    {
                        respondedAt = candidate;
                    }
                }

                result.Add(new ReviewRecord(
                    string.Create(CultureInfo.InvariantCulture, $"{prefix}-review-{day:yyyyMMdd}-{index}-{product.ExternalId}"),
                    product.ExternalId,
                    product.VendorCode,
                    product.Title,
                    rating,
                    text,
                    createdAt,
                    respondedAt));
            }
        }

        return result;
    }

    public static List<QuestionRecord> Questions(
        string prefix,
        IReadOnlyList<MockAnalyticsProduct> products,
        DateTimeOffset fromDate,
        DateTimeOffset now)
    {
        var today = MoscowTime.ToDate(now);
        var result = new List<QuestionRecord>();
        for (var offset = HistoryDays - 1; offset >= 0; offset--)
        {
            var day = today.AddDays(-offset);
            var product = products[offset % products.Count];
            var rng = new Rng(Fnv1a($"{prefix}-question:{day:yyyy-MM-dd}:{product.ExternalId}"));
            var createdAt = MoscowTime.DayStartUtc(day).AddHours(10 + rng.Next(0, 6));
            if (createdAt < fromDate || createdAt > now)
            {
                continue;
            }

            DateTimeOffset? answeredAt = null;
            if (rng.Next(0, 100) < 55)
            {
                var candidate = createdAt.AddHours(rng.Next(1, 25));
                if (candidate <= now)
                {
                    answeredAt = candidate;
                }
            }

            result.Add(new QuestionRecord(
                string.Create(CultureInfo.InvariantCulture, $"{prefix}-question-{day:yyyyMMdd}-{product.ExternalId}"),
                product.ExternalId,
                product.VendorCode,
                product.Title,
                QuestionTexts[rng.Next(0, QuestionTexts.Length)],
                createdAt,
                answeredAt));
        }

        return result;
    }

    public static List<SearchQueryRecord> SearchQueries(
        string prefix,
        IReadOnlyList<MockAnalyticsProduct> products,
        DateOnly fromDate,
        DateOnly toDate,
        DateOnly today)
    {
        var (start, end) = ClampDays(fromDate, toDate, today);
        var result = new List<SearchQueryRecord>();
        for (var date = start; date <= end; date = date.AddDays(1))
        {
            foreach (var product in products)
            {
                var queries = BuildQueries(product);
                for (var index = 0; index < queries.Count; index++)
                {
                    var query = queries[index];
                    var rng = new Rng(Fnv1a($"{prefix}-search:{date:yyyy-MM-dd}:{product.ExternalId}:{index}"));
                    var position = rng.Next(0, 100) < 12 ? (int?)null : rng.Next(1, 41);
                    var impressions = rng.Next(30, 520);
                    var clicks = Math.Max(0, impressions * rng.Next(2, 13) / 100);
                    var orders = clicks > 0 && rng.Next(0, 100) < 42
                        ? Math.Min(clicks, rng.Next(1, Math.Max(2, clicks / 5 + 1)))
                        : 0;
                    result.Add(new SearchQueryRecord(
                        date,
                        query,
                        product.ExternalId,
                        product.VendorCode,
                        product.Category,
                        position,
                        impressions,
                        clicks,
                        orders,
                        RoundMoney(orders * product.FinalPrice)));
                }
            }
        }

        return result;
    }

    public static List<SupplyRecord> Supplies(
        string prefix,
        IReadOnlyList<string> warehouses,
        DateTimeOffset now)
    {
        var today = MoscowTime.ToDate(now);
        var result = new List<SupplyRecord>();
        for (var index = 0; index < 7; index++)
        {
            var day = today.AddDays(-(index * 4 + 1));
            var rng = new Rng(Fnv1a($"{prefix}-supply:{index}"));
            var plannedAt = MoscowTime.DayStartUtc(day).AddHours(18);
            DateTimeOffset? shippedAt = plannedAt.AddDays(-1).AddHours(-rng.Next(1, 5));
            var statusRoll = rng.Next(0, 100);
            var plannedUnits = rng.Next(80, 420);
            string status;
            DateTimeOffset? acceptedAt = null;
            var acceptedUnits = 0;
            var rejectedUnits = 0;
            if (statusRoll < 70)
            {
                status = SupplyStatuses.Accepted;
                var onTime = rng.Next(0, 100) < 72;
                acceptedAt = onTime
                    ? plannedAt.AddHours(-rng.Next(1, 6))
                    : plannedAt.AddHours(rng.Next(6, 50));
                if (acceptedAt > now)
                {
                    acceptedAt = now;
                }

                var discrepancy = rng.Next(0, 100) < 35 ? rng.Next(1, 9) : 0;
                acceptedUnits = Math.Max(0, plannedUnits - discrepancy);
                rejectedUnits = Math.Min(discrepancy, rng.Next(0, 3));
            }
            else if (statusRoll < 88)
            {
                status = SupplyStatuses.InTransit;
            }
            else
            {
                status = SupplyStatuses.Planned;
                shippedAt = null;
            }

            result.Add(new SupplyRecord(
                string.Create(CultureInfo.InvariantCulture, $"{prefix}-supply-{index + 1:D2}"),
                string.Create(CultureInfo.InvariantCulture, $"{prefix.ToUpperInvariant()}-{index + 1:D4}"),
                status,
                warehouses[index % warehouses.Count],
                plannedAt,
                shippedAt,
                acceptedAt,
                plannedUnits,
                acceptedUnits,
                rejectedUnits));
        }

        return result;
    }

    public static List<FinanceOperationRecord> FinanceOperations(
        string prefix,
        IReadOnlyList<MockFinanceSale> sales,
        DateTimeOffset fromDate,
        DateTimeOffset toDate,
        decimal commissionRate)
    {
        var result = new List<FinanceOperationRecord>();
        foreach (var sale in sales)
        {
            if (sale.SoldAt < fromDate || sale.SoldAt > toDate)
            {
                continue;
            }

            var revenue = RoundMoney(sale.Revenue);
            var commission = RoundMoney(revenue * commissionRate);
            var logistics = RoundMoney(revenue * 0.05m + 50m * sale.Quantity);
            var acquiring = RoundMoney(revenue * 0.015m);
            var payout = RoundMoney(revenue - commission - logistics - acquiring);
            var baseId = $"{prefix}-fin-{sale.ExternalId}";
            result.Add(Operation(baseId + "-sale", sale, FinanceOperationTypes.Sale, revenue));
            result.Add(Operation(baseId + "-commission", sale, FinanceOperationTypes.Commission, commission));
            result.Add(Operation(baseId + "-logistics", sale, FinanceOperationTypes.Logistics, logistics));
            result.Add(Operation(baseId + "-acquiring", sale, FinanceOperationTypes.Acquiring, acquiring));
            result.Add(Operation(baseId + "-payout", sale, FinanceOperationTypes.Payout, payout));

            var hash = Fnv1a($"{prefix}-finance:{sale.ExternalId}");
            if (hash % 100 < 22)
            {
                result.Add(Operation(
                    baseId + "-storage",
                    sale,
                    FinanceOperationTypes.Storage,
                    RoundMoney(20m + hash % 180)));
            }

            if (hash % 100 < 7)
            {
                result.Add(Operation(
                    baseId + "-penalty",
                    sale,
                    FinanceOperationTypes.Penalty,
                    RoundMoney(200m + hash % 1300)));
            }

            if (hash % 100 < 11)
            {
                result.Add(Operation(
                    baseId + "-deduction",
                    sale,
                    FinanceOperationTypes.Deduction,
                    RoundMoney(50m + hash % 250)));
            }
        }

        return result;
    }

    public static List<CompetitorPriceRecord> CompetitorPrices(
        string prefix,
        IReadOnlyList<MockAnalyticsProduct> products,
        IReadOnlyList<string> competitors,
        DateOnly fromDate,
        DateOnly toDate,
        DateOnly today)
    {
        var (start, end) = ClampDays(fromDate, toDate, today);
        var result = new List<CompetitorPriceRecord>();
        for (var date = start; date <= end; date = date.AddDays(1))
        {
            foreach (var product in products)
            {
                foreach (var competitor in competitors)
                {
                    var rng = new Rng(Fnv1a($"{prefix}-competitor:{date:yyyy-MM-dd}:{product.ExternalId}:{competitor}"));
                    var factor = rng.Next(85, 116) / 100m;
                    result.Add(new CompetitorPriceRecord(
                        date,
                        product.ExternalId,
                        product.VendorCode,
                        product.Category,
                        competitor,
                        product.FinalPrice,
                        RoundMoney(product.FinalPrice * factor)));
                }
            }
        }

        return result;
    }

    public static decimal RoundMoney(decimal value)
        => decimal.Round(value, 2, MidpointRounding.AwayFromZero);

    public static ulong Fnv1a(string value)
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

    private static (DateOnly Start, DateOnly End) ClampDays(
        DateOnly fromDate,
        DateOnly toDate,
        DateOnly today)
    {
        var firstAvailable = today.AddDays(-(HistoryDays - 1));
        var start = fromDate < firstAvailable ? firstAvailable : fromDate;
        var end = toDate > today ? today : toDate;
        return (start, end);
    }

    private static List<string> BuildQueries(MockAnalyticsProduct product)
    {
        var words = product.Title.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var firstWord = words.Length > 0 ? words[0].ToLowerInvariant() : product.Category.ToLowerInvariant();
        var shortTitle = words.Length > 1
            ? $"{firstWord} {words[1].ToLowerInvariant()}"
            : firstWord;
        var queries = new List<string> { shortTitle };
        var full = product.Title.ToLowerInvariant();
        if (!string.Equals(full, shortTitle, StringComparison.Ordinal))
        {
            queries.Add(full);
        }

        return queries;
    }

    private static FinanceOperationRecord Operation(
        string externalId,
        MockFinanceSale sale,
        string type,
        decimal amount)
        => new(
            externalId,
            sale.SoldAt,
            type,
            sale.OrderNumber,
            sale.ProductExternalId,
            sale.VendorCode,
            RoundMoney(amount),
            null);

    private struct Rng(ulong seed)
    {
        private ulong state = seed;

        public int Next(int minInclusive, int maxExclusive)
        {
            state += 0x9E3779B97F4A7C15UL;
            var value = state;
            value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9UL;
            value = (value ^ (value >> 27)) * 0x94D049BB133111EBUL;
            value ^= value >> 31;
            return minInclusive + (int)(value % (ulong)(maxExclusive - minInclusive));
        }
    }
}

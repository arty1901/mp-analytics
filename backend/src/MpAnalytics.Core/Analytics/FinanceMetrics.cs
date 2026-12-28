using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Metrics;

namespace MpAnalytics.Core.Analytics;

public static class FinanceReconciliationStatus
{
    public const string Matched = "matched";
    public const string Mismatch = "mismatch";
    public const string Unavailable = "unavailable";
}

public sealed record FinanceQuery(
    DateOnly From,
    DateOnly To,
    Marketplace? Marketplace,
    string? Category,
    string? Sku);

public sealed record FinanceOperationFact(
    Guid? ProductId,
    Marketplace Marketplace,
    string ExternalId,
    DateTimeOffset OperationDate,
    string OperationType,
    string? OrderNumber,
    string? ProductExternalId,
    string? VendorCode,
    string? Title,
    string? Category,
    decimal Amount,
    string? Description,
    Guid? AccountId = null)
{
    public string OrderDedupeKey => AccountId is { } id
        ? $"account:{id}:{OrderNumber?.Trim()}"
        : $"market:{Marketplace}:{OrderNumber?.Trim()}";
}

public sealed record FinanceFacts(IReadOnlyList<FinanceOperationFact> Operations);

public interface IFinanceRepository
{
    Task<FinanceFacts> GetFactsAsync(
        DateOnly fromDate,
        DateOnly toDate,
        Marketplace? marketplace,
        CancellationToken cancellationToken);
}

public sealed record FinanceTotals(
    decimal Revenue,
    decimal Commission,
    decimal Logistics,
    decimal Storage,
    decimal Acquiring,
    decimal Penalties,
    decimal Deductions,
    decimal OtherDeductions,
    decimal TotalDeductions,
    decimal NetRevenue,
    decimal Payouts,
    decimal Cogs,
    decimal Ads,
    decimal ContributionMargin,
    decimal? ContributionMarginPercent,
    decimal GmvOrdered,
    decimal GmvBought,
    int OrdersCount,
    int Buyouts,
    int UnitsBought,
    int UnitsWithoutCost,
    int OperationsCount);

public sealed record ReconciliationResult(
    int OrdersCount,
    decimal OrdersGmv,
    int Buyouts,
    decimal SalesGmv,
    decimal FinanceRevenue,
    int FinanceSalesOperationsCount,
    int? FinanceOrdersCount,
    decimal Difference,
    decimal? DifferencePercent,
    string Status);

public sealed record FinanceDailyPoint(
    DateOnly Date,
    decimal Revenue,
    decimal TotalDeductions,
    decimal NetRevenue,
    decimal Cogs,
    decimal Ads,
    decimal ContributionMargin,
    int OperationsCount);

public sealed record FinanceOperationTypeTotal(
    string OperationType,
    string Label,
    int Count,
    decimal Amount);

public sealed record FinanceOperationRow(
    DateTimeOffset OperationDate,
    Marketplace Marketplace,
    string OperationType,
    string OperationTypeLabel,
    string? OrderNumber,
    string? VendorCode,
    decimal Amount);

public sealed record FinanceSkuRow(
    Guid? ProductId,
    Marketplace Marketplace,
    string? VendorCode,
    string? ProductExternalId,
    string? Title,
    string? Category,
    decimal Revenue,
    decimal SalesRevenue,
    decimal Commission,
    decimal Logistics,
    decimal Storage,
    decimal Acquiring,
    decimal Penalties,
    decimal Deductions,
    decimal OtherDeductions,
    decimal TotalDeductions,
    decimal NetRevenue,
    decimal Cogs,
    decimal Ads,
    decimal ContributionMargin,
    decimal? ContributionMarginPercent,
    int UnitsBought,
    int UnitsWithoutCost,
    decimal? ContributionPerUnit);

public sealed record FinanceMetricsResult(
    DateOnly From,
    DateOnly To,
    DateOnly PreviousFrom,
    DateOnly PreviousTo,
    Marketplace? Marketplace,
    string? Category,
    string? Sku,
    FinanceTotals Current,
    FinanceTotals Previous,
    ReconciliationResult Reconciliation,
    ReconciliationResult PreviousReconciliation,
    IReadOnlyList<string> Categories,
    IReadOnlyList<FinanceDailyPoint> Series,
    IReadOnlyList<FinanceOperationTypeTotal> ByOperationType,
    IReadOnlyList<FinanceSkuRow> BySku,
    IReadOnlyList<FinanceOperationRow> Operations);

public sealed class FinanceMetricsService(
    IFinanceRepository repository,
    IMetricsRepository metricsRepository,
    IAdsRepository adsRepository)
{
    public const int MaxOperations = 50;

    public async Task<FinanceMetricsResult> GetAsync(
        FinanceQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        AssortmentMetricsService.ValidatePeriod(query.From, query.To);
        var (previousFrom, previousTo) = AnalyticsPeriod.Previous(query.From, query.To);
        var financeFacts = await repository.GetFactsAsync(
            previousFrom,
            query.To,
            query.Marketplace,
            cancellationToken);
        var metricsFacts = await metricsRepository.GetFactsAsync(
            previousFrom,
            query.To,
            query.Marketplace,
            cancellationToken);
        var adsFacts = await adsRepository.GetFactsAsync(
            previousFrom,
            query.To,
            query.Marketplace,
            cancellationToken);
        return Calculate(
            financeFacts,
            metricsFacts,
            adsFacts,
            query.From,
            query.To,
            previousFrom,
            previousTo,
            query.Marketplace,
            query.Category,
            query.Sku);
    }

    internal static FinanceMetricsResult Calculate(
        FinanceFacts financeFacts,
        MetricsFacts metricsFacts,
        AdsFacts adsFacts,
        DateOnly from,
        DateOnly to,
        DateOnly previousFrom,
        DateOnly previousTo,
        Marketplace? marketplace,
        string? category,
        string? sku)
    {
        ArgumentNullException.ThrowIfNull(financeFacts);
        ArgumentNullException.ThrowIfNull(metricsFacts);
        ArgumentNullException.ThrowIfNull(adsFacts);

        var products = metricsFacts.Products.ToDictionary(product => product.Id);
        var costs = new CostLookup(metricsFacts.Costs);
        var filteredOperations = financeFacts.Operations
            .Where(operation => marketplace is null || operation.Marketplace == marketplace)
            .Where(operation => AnalyticsFilters.MatchesCategory(operation.Category, category))
            .Where(operation => AnalyticsFilters.MatchesSku(
                operation.VendorCode,
                operation.ProductExternalId,
                sku))
            .ToList();
        var filteredOrderLines = metricsFacts.OrderLines
            .Where(line => MatchesLine(line.Marketplace, line.ProductId, line.VendorCode, products, marketplace, category, sku))
            .ToList();
        var filteredSaleLines = metricsFacts.SaleLines
            .Where(line => MatchesLine(line.Marketplace, line.ProductId, line.VendorCode, products, marketplace, category, sku))
            .ToList();
        var filteredAds = adsFacts.Rows
            .Where(ad => marketplace is null || ad.Marketplace == marketplace)
            .Where(ad => AnalyticsFilters.MatchesCategory(ad.Category, category))
            .Where(ad => AnalyticsFilters.MatchesSku(ad.VendorCode, null, sku))
            .ToList();

        var currentOperations = filteredOperations
            .Where(operation => InPeriod(MoscowTime.ToDate(operation.OperationDate), from, to))
            .ToList();
        var previousOperations = filteredOperations
            .Where(operation => InPeriod(MoscowTime.ToDate(operation.OperationDate), previousFrom, previousTo))
            .ToList();
        var current = BuildPeriod(
            currentOperations,
            filteredOrderLines,
            filteredSaleLines,
            filteredAds,
            costs,
            products,
            from,
            to);
        var previous = BuildPeriod(
            previousOperations,
            filteredOrderLines,
            filteredSaleLines,
            filteredAds,
            costs,
            products,
            previousFrom,
            previousTo);

        var series = AnalyticsPeriod.EnumerateDays(from, to)
            .Select(day => BuildDailyPoint(
                currentOperations,
                filteredSaleLines,
                filteredAds,
                costs,
                products,
                day))
            .ToList();
        var byOperationType = currentOperations
            .GroupBy(operation => FinanceOperationTypes.Normalize(operation.OperationType))
            .Select(group => new FinanceOperationTypeTotal(
                group.Key,
                FinanceOperationTypes.Label(group.Key),
                group.Count(),
                MetricMath.Round(group.Sum(operation => operation.Amount))))
            .OrderByDescending(row => row.Amount)
            .ThenBy(row => row.OperationType, StringComparer.Ordinal)
            .ToList();
        var operations = currentOperations
            .OrderByDescending(operation => operation.OperationDate)
            .ThenByDescending(operation => operation.ExternalId, StringComparer.Ordinal)
            .Take(MaxOperations)
            .Select(operation =>
            {
                var type = FinanceOperationTypes.Normalize(operation.OperationType);
                return new FinanceOperationRow(
                    operation.OperationDate,
                    operation.Marketplace,
                    type,
                    FinanceOperationTypes.Label(type),
                    operation.OrderNumber,
                    operation.VendorCode,
                    MetricMath.Round(operation.Amount));
            })
            .ToList();

        var currentPeriodOrderLines = filteredOrderLines
            .Where(line => InPeriod(MoscowTime.ToDate(line.OrderedAt), from, to))
            .ToList();
        var currentPeriodSaleLines = filteredSaleLines
            .Where(line => InPeriod(MoscowTime.ToDate(line.SoldAt), from, to))
            .ToList();
        var categories = AnalyticsFilters.Categories(
            currentOperations
                .Select(operation => operation.Category)
                .Concat(currentPeriodSaleLines.Select(line => ProductOf(products, line.ProductId)?.Category))
                .Concat(currentPeriodOrderLines.Select(line => ProductOf(products, line.ProductId)?.Category)));

        return new FinanceMetricsResult(
            from,
            to,
            previousFrom,
            previousTo,
            marketplace,
            category,
            sku,
            current.Totals,
            previous.Totals,
            current.Reconciliation,
            previous.Reconciliation,
            categories,
            series,
            byOperationType,
            BuildSkuRows(
                currentOperations,
                currentPeriodSaleLines,
                filteredAds.Where(ad => InPeriod(ad.Date, from, to)).ToList(),
                costs,
                products),
            operations);
    }

    private static bool MatchesLine(
        Marketplace lineMarketplace,
        Guid productId,
        string? lineVendorCode,
        IReadOnlyDictionary<Guid, ProductFact> products,
        Marketplace? marketplace,
        string? category,
        string? sku)
    {
        if (marketplace is not null && lineMarketplace != marketplace)
        {
            return false;
        }

        var product = products.GetValueOrDefault(productId);
        return AnalyticsFilters.MatchesCategory(product?.Category, category)
            && AnalyticsFilters.MatchesSku(
                lineVendorCode ?? product?.VendorCode,
                product?.ExternalId ?? productId.ToString(),
                sku);
    }

    private static ProductFact? ProductOf(
        IReadOnlyDictionary<Guid, ProductFact> products,
        Guid productId)
        => products.GetValueOrDefault(productId);

    private static PeriodResult BuildPeriod(
        List<FinanceOperationFact> operations,
        List<OrderLineFact> orderLines,
        List<SaleLineFact> saleLines,
        List<AdStatFact> ads,
        CostLookup costs,
        IReadOnlyDictionary<Guid, ProductFact> products,
        DateOnly from,
        DateOnly to)
    {
        var periodOrders = orderLines
            .Where(line => InPeriod(MoscowTime.ToDate(line.OrderedAt), from, to))
            .ToList();
        var periodSales = saleLines
            .Where(line => InPeriod(MoscowTime.ToDate(line.SoldAt), from, to))
            .ToList();
        var periodAds = ads.Where(ad => InPeriod(ad.Date, from, to)).ToList();

        var revenue = Round(operations
            .Where(operation => FinanceOperationTypes.Normalize(operation.OperationType) == FinanceOperationTypes.Sale)
            .Sum(operation => operation.Amount));
        var commission = SumType(operations, FinanceOperationTypes.Commission);
        var logistics = SumType(operations, FinanceOperationTypes.Logistics);
        var storage = SumType(operations, FinanceOperationTypes.Storage);
        var acquiring = SumType(operations, FinanceOperationTypes.Acquiring);
        var penalties = SumType(operations, FinanceOperationTypes.Penalty);
        var deductions = SumType(operations, FinanceOperationTypes.Deduction);
        var other = SumType(operations, FinanceOperationTypes.Other);
        var totalDeductions = Round(commission + logistics + storage + acquiring + penalties + deductions + other);
        var payouts = SumType(operations, FinanceOperationTypes.Payout);
        var netRevenue = Round(revenue - totalDeductions);
        var cogs = 0m;
        var unitsWithoutCost = 0;
        foreach (var sale in periodSales)
        {
            var vendorCode = sale.VendorCode ?? products.GetValueOrDefault(sale.ProductId)?.VendorCode;
            var unitCost = costs.Find(vendorCode, MoscowTime.ToDate(sale.SoldAt));
            if (unitCost is { } cost)
            {
                cogs += cost * sale.Quantity;
            }
            else if (!sale.IsStorno)
            {
                unitsWithoutCost += sale.Quantity;
            }
        }

        var roundedCogs = Round(cogs);
        var adsSpend = Round(periodAds.Sum(ad => ad.Spend));
        var contribution = Round(netRevenue - roundedCogs - adsSpend);
        var gmvOrdered = Round(periodOrders.Sum(line => line.FinishedPrice));
        var gmvBought = Round(periodSales.Sum(line => line.FinishedPrice));
        var ordersCount = periodOrders
            .Select(line => line.DedupeKey)
            .Distinct(StringComparer.Ordinal)
            .Count();
        var buyouts = periodSales.Count(line => !line.IsStorno);
        var unitsBought = periodSales.Sum(line => line.Quantity);
        var totals = new FinanceTotals(
            revenue,
            commission,
            logistics,
            storage,
            acquiring,
            penalties,
            deductions,
            other,
            totalDeductions,
            netRevenue,
            payouts,
            roundedCogs,
            adsSpend,
            contribution,
            revenue > 0m ? MetricMath.Percent(contribution, revenue) : null,
            gmvOrdered,
            gmvBought,
            ordersCount,
            buyouts,
            unitsBought,
            unitsWithoutCost,
            operations.Count);

        return new PeriodResult(
            totals,
            BuildReconciliation(operations, periodOrders, gmvBought, ordersCount, buyouts));
    }

    private static ReconciliationResult BuildReconciliation(
        IReadOnlyList<FinanceOperationFact> operations,
        IReadOnlyList<OrderLineFact> orderLines,
        decimal salesGmv,
        int ordersCount,
        int buyouts)
    {
        var saleOperations = operations
            .Where(operation => FinanceOperationTypes.Normalize(operation.OperationType) == FinanceOperationTypes.Sale)
            .ToList();
        var financeRevenue = Round(saleOperations.Sum(operation => operation.Amount));
        var orderNumbers = saleOperations
            .Where(operation => !string.IsNullOrWhiteSpace(operation.OrderNumber))
            .Select(operation => operation.OrderDedupeKey)
            .Distinct(StringComparer.Ordinal)
            .Count();
        int? financeOrdersCount = orderNumbers > 0 ? orderNumbers : null;
        var gmvOrdered = Round(orderLines.Sum(line => line.FinishedPrice));
        if (saleOperations.Count == 0)
        {
            return new ReconciliationResult(
                ordersCount,
                gmvOrdered,
                buyouts,
                salesGmv,
                financeRevenue,
                0,
                financeOrdersCount,
                salesGmv,
                null,
                FinanceReconciliationStatus.Unavailable);
        }

        var difference = Round(salesGmv - financeRevenue);
        var baseValue = Math.Max(Math.Abs(salesGmv), Math.Abs(financeRevenue));
        var differencePercent = baseValue > 0m
            ? MetricMath.Round(Math.Abs(difference) / baseValue * 100m)
            : 0m;
        var tolerance = Math.Max(1m, Math.Abs(financeRevenue) * 0.01m);
        var status = Math.Abs(difference) <= tolerance
            ? FinanceReconciliationStatus.Matched
            : FinanceReconciliationStatus.Mismatch;
        return new ReconciliationResult(
            ordersCount,
            gmvOrdered,
            buyouts,
            salesGmv,
            financeRevenue,
            saleOperations.Count,
            financeOrdersCount,
            difference,
            differencePercent,
            status);
    }

    private static FinanceDailyPoint BuildDailyPoint(
        IReadOnlyList<FinanceOperationFact> operations,
        IReadOnlyList<SaleLineFact> saleLines,
        IReadOnlyList<AdStatFact> ads,
        CostLookup costs,
        IReadOnlyDictionary<Guid, ProductFact> products,
        DateOnly day)
    {
        var dayOperations = operations
            .Where(operation => MoscowTime.ToDate(operation.OperationDate) == day)
            .ToList();
        var revenue = Round(dayOperations
            .Where(operation => FinanceOperationTypes.Normalize(operation.OperationType) == FinanceOperationTypes.Sale)
            .Sum(operation => operation.Amount));
        var deductions = Round(dayOperations
            .Where(operation => FinanceOperationTypes.IsDeduction(
                FinanceOperationTypes.Normalize(operation.OperationType)))
            .Sum(operation => operation.Amount));
        var netRevenue = Round(revenue - deductions);
        var daySales = saleLines
            .Where(sale => MoscowTime.ToDate(sale.SoldAt) == day)
            .ToList();
        var cogs = 0m;
        foreach (var sale in daySales)
        {
            var vendorCode = sale.VendorCode ?? products.GetValueOrDefault(sale.ProductId)?.VendorCode;
            var unitCost = costs.Find(vendorCode, day);
            if (unitCost is { } cost)
            {
                cogs += cost * sale.Quantity;
            }
        }

        var roundedCogs = Round(cogs);
        var adsSpend = Round(ads.Where(ad => ad.Date == day).Sum(ad => ad.Spend));
        return new FinanceDailyPoint(
            day,
            revenue,
            deductions,
            netRevenue,
            roundedCogs,
            adsSpend,
            Round(netRevenue - roundedCogs - adsSpend),
            dayOperations.Count);
    }

    private static List<FinanceSkuRow> BuildSkuRows(
        List<FinanceOperationFact> operations,
        List<SaleLineFact> saleLines,
        List<AdStatFact> ads,
        CostLookup costs,
        Dictionary<Guid, ProductFact> products)
    {
        var byId = products;
        var byVendor = new Dictionary<string, Guid>(StringComparer.Ordinal);
        foreach (var product in products.Values)
        {
            if (!string.IsNullOrWhiteSpace(product.VendorCode))
            {
                var normalized = product.VendorCode.Trim().ToUpperInvariant();
                byVendor.TryAdd($"{product.Marketplace}:{normalized}", product.Id);
            }
        }

        var rows = new Dictionary<string, SkuAccumulator>(StringComparer.Ordinal);
        foreach (var sale in saleLines)
        {
            var product = byId.GetValueOrDefault(sale.ProductId);
            var accumulator = GetAccumulator(
                rows,
                $"id:{sale.ProductId}",
                sale.ProductId,
                sale.Marketplace,
                sale.VendorCode ?? product?.VendorCode,
                product?.ExternalId,
                product?.Title,
                product?.Category);
            var day = MoscowTime.ToDate(sale.SoldAt);
            accumulator.SalesRevenue += sale.FinishedPrice;
            accumulator.UnitsBought += sale.Quantity;
            var unitCost = costs.Find(sale.VendorCode ?? product?.VendorCode, day);
            if (unitCost is { } cost)
            {
                accumulator.Cogs += cost * sale.Quantity;
            }
            else if (!sale.IsStorno)
            {
                accumulator.UnitsWithoutCost += sale.Quantity;
            }
        }

        foreach (var ad in ads)
        {
            var key = ResolveKey(ad.ProductId, ad.Marketplace, ad.VendorCode, null, byId, byVendor);
            if (key is null)
            {
                continue;
            }

            var product = ad.ProductId is { } adProductId ? byId.GetValueOrDefault(adProductId) : null;
            var accumulator = GetAccumulator(
                rows,
                key,
                ad.ProductId,
                ad.Marketplace,
                ad.VendorCode ?? product?.VendorCode,
                product?.ExternalId,
                ad.Title ?? product?.Title,
                ad.Category ?? product?.Category);
            accumulator.Ads += ad.Spend;
        }

        foreach (var operation in operations)
        {
            var type = FinanceOperationTypes.Normalize(operation.OperationType);
            var product = operation.ProductId is { } operationProductId
                ? byId.GetValueOrDefault(operationProductId)
                : null;
            var key = ResolveKey(
                operation.ProductId,
                operation.Marketplace,
                operation.VendorCode,
                operation.ProductExternalId,
                byId,
                byVendor) ?? $"unlinked:{operation.Marketplace}";
            var accumulator = GetAccumulator(
                rows,
                key,
                operation.ProductId,
                operation.Marketplace,
                operation.VendorCode ?? product?.VendorCode,
                operation.ProductExternalId ?? product?.ExternalId,
                operation.Title ?? product?.Title ?? (key.StartsWith("unlinked:", StringComparison.Ordinal)
                    ? "Без привязки к SKU"
                    : null),
                operation.Category ?? product?.Category);
            AddOperation(accumulator, type, operation.Amount);
        }

        return rows.Values
            .Where(accumulator => accumulator.SalesRevenue != 0m
                || accumulator.Revenue != 0m
                || accumulator.Commission != 0m
                || accumulator.Logistics != 0m
                || accumulator.Storage != 0m
                || accumulator.Acquiring != 0m
                || accumulator.Penalties != 0m
                || accumulator.Deductions != 0m
                || accumulator.OtherDeductions != 0m
                || accumulator.Ads != 0m)
            .Select(accumulator => accumulator.Build())
            .OrderByDescending(row => row.Revenue)
            .ThenByDescending(row => row.ContributionMargin)
            .ThenBy(row => row.VendorCode ?? string.Empty, StringComparer.Ordinal)
            .ToList();
    }

    private static string? ResolveKey(
        Guid? productId,
        Marketplace marketplace,
        string? vendorCode,
        string? externalId,
        Dictionary<Guid, ProductFact> byId,
        Dictionary<string, Guid> byVendor)
    {
        if (productId is { } id && byId.ContainsKey(id))
        {
            return $"id:{id}";
        }

        if (!string.IsNullOrWhiteSpace(vendorCode)
            && byVendor.TryGetValue($"{marketplace}:{vendorCode.Trim().ToUpperInvariant()}", out var vendorProductId))
        {
            return $"id:{vendorProductId}";
        }

        if (!string.IsNullOrWhiteSpace(vendorCode))
        {
            return $"ext:{marketplace}:{vendorCode.Trim().ToUpperInvariant()}";
        }

        if (!string.IsNullOrWhiteSpace(externalId))
        {
            return $"ext:{marketplace}:{externalId.Trim()}";
        }

        return productId is { } rawId ? $"ext:{marketplace}:{rawId}" : null;
    }

    private static SkuAccumulator GetAccumulator(
        Dictionary<string, SkuAccumulator> rows,
        string key,
        Guid? productId,
        Marketplace marketplace,
        string? vendorCode,
        string? externalId,
        string? title,
        string? category)
    {
        if (!rows.TryGetValue(key, out var accumulator))
        {
            accumulator = new SkuAccumulator(productId, marketplace, vendorCode, externalId, title, category);
            rows[key] = accumulator;
        }
        else
        {
            accumulator.Enrich(productId, vendorCode, externalId, title, category);
        }

        return accumulator;
    }

    private static void AddOperation(SkuAccumulator accumulator, string type, decimal amount)
    {
        switch (type)
        {
            case FinanceOperationTypes.Sale:
                accumulator.Revenue += amount;
                break;
            case FinanceOperationTypes.Commission:
                accumulator.Commission += amount;
                break;
            case FinanceOperationTypes.Logistics:
                accumulator.Logistics += amount;
                break;
            case FinanceOperationTypes.Storage:
                accumulator.Storage += amount;
                break;
            case FinanceOperationTypes.Acquiring:
                accumulator.Acquiring += amount;
                break;
            case FinanceOperationTypes.Penalty:
                accumulator.Penalties += amount;
                break;
            case FinanceOperationTypes.Deduction:
                accumulator.Deductions += amount;
                break;
            case FinanceOperationTypes.Other:
                accumulator.OtherDeductions += amount;
                break;
            default:
                break;
        }
    }

    private static decimal SumType(
        IReadOnlyList<FinanceOperationFact> operations,
        string operationType)
        => Round(operations
            .Where(operation => FinanceOperationTypes.Normalize(operation.OperationType) == operationType)
            .Sum(operation => operation.Amount));

    private static decimal Round(decimal value) => MetricMath.Round(value);

    private static bool InPeriod(DateOnly day, DateOnly from, DateOnly to)
        => day >= from && day <= to;

    private sealed record PeriodResult(FinanceTotals Totals, ReconciliationResult Reconciliation);

    private sealed class SkuAccumulator(
        Guid? productId,
        Marketplace marketplace,
        string? vendorCode,
        string? externalId,
        string? title,
        string? category)
    {
        public Guid? ProductId { get; private set; } = productId;

        public Marketplace Marketplace { get; } = marketplace;

        public string? VendorCode { get; private set; } = vendorCode;

        public string? ProductExternalId { get; private set; } = externalId;

        public string? Title { get; private set; } = title;

        public string? Category { get; private set; } = category;

        public decimal Revenue { get; set; }

        public decimal SalesRevenue { get; set; }

        public decimal Commission { get; set; }

        public decimal Logistics { get; set; }

        public decimal Storage { get; set; }

        public decimal Acquiring { get; set; }

        public decimal Penalties { get; set; }

        public decimal Deductions { get; set; }

        public decimal OtherDeductions { get; set; }

        public decimal Cogs { get; set; }

        public decimal Ads { get; set; }

        public int UnitsBought { get; set; }

        public int UnitsWithoutCost { get; set; }

        public void Enrich(
            Guid? productId,
            string? vendorCode,
            string? externalId,
            string? title,
            string? category)
        {
            ProductId ??= productId;
            VendorCode ??= vendorCode;
            ProductExternalId ??= externalId;
            Title ??= title;
            Category ??= category;
        }

        public FinanceSkuRow Build()
        {
            var revenue = Round(Revenue);
            var commission = Round(Commission);
            var logistics = Round(Logistics);
            var storage = Round(Storage);
            var acquiring = Round(Acquiring);
            var penalties = Round(Penalties);
            var deductions = Round(Deductions);
            var other = Round(OtherDeductions);
            var totalDeductions = Round(
                commission + logistics + storage + acquiring + penalties + deductions + other);
            var netRevenue = Round(revenue - totalDeductions);
            var cogs = Round(Cogs);
            var ads = Round(Ads);
            var contribution = Round(netRevenue - cogs - ads);
            return new FinanceSkuRow(
                ProductId,
                Marketplace,
                VendorCode,
                ProductExternalId,
                Title,
                Category,
                revenue,
                Round(SalesRevenue),
                commission,
                logistics,
                storage,
                acquiring,
                penalties,
                deductions,
                other,
                totalDeductions,
                netRevenue,
                cogs,
                ads,
                contribution,
                revenue > 0m ? MetricMath.Percent(contribution, revenue) : null,
                UnitsBought,
                UnitsWithoutCost,
                UnitsBought > 0 ? MetricMath.Round(contribution / UnitsBought) : null);
        }
    }
}

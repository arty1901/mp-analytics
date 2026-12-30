using System.Globalization;
using System.Text.Json;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Ozon;

namespace MpAnalytics.Infrastructure.Integrations.Ozon;

internal static class OzonJsonParser
{
    public static OzonProductsPage ParseProducts(string body, int limit)
    {
        using var document = ParseDocument(body);
        var root = document.RootElement;
        var result = TryGetProperty(root, "result", out var resultElement) ? resultElement : root;
        var items = new List<OzonProductListItem>();

        if (TryGetProperty(result, "items", out var itemsElement)
            && itemsElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in itemsElement.EnumerateArray())
            {
                var productId = ReadLong(item, "product_id", "id");
                if (productId <= 0)
                {
                    continue;
                }

                items.Add(new OzonProductListItem(
                    productId,
                    ReadString(item, "offer_id") ?? string.Empty,
                    ReadBool(item, "archived")));
            }
        }

        string? nextLastId = null;
        var lastId = ReadText(result, "last_id");
        if (items.Count > 0 && items.Count >= limit && !string.IsNullOrWhiteSpace(lastId))
        {
            nextLastId = lastId;
        }

        return new OzonProductsPage(items, nextLastId, body);
    }

    public static OzonProductInfoPage ParseProductInfo(string body)
    {
        using var document = ParseDocument(body);
        var root = document.RootElement;
        var container = TryGetProperty(root, "result", out var resultElement)
            && resultElement.ValueKind == JsonValueKind.Object
                ? resultElement
                : root;
        var items = new List<OzonProductInfo>();

        if (TryGetProperty(container, "items", out var itemsElement)
            && itemsElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in itemsElement.EnumerateArray())
            {
                var productId = ReadLong(item, "id", "product_id");
                if (productId <= 0)
                {
                    continue;
                }

                var barcodes = new List<string>();
                if (TryGetProperty(item, "barcodes", out var barcodesElement)
                    && barcodesElement.ValueKind == JsonValueKind.Array)
                {
                    foreach (var barcodeElement in barcodesElement.EnumerateArray())
                    {
                        var barcode = ReadTextValue(barcodeElement);
                        if (!string.IsNullOrWhiteSpace(barcode))
                        {
                            barcodes.Add(barcode.Trim());
                        }
                    }
                }

                if (barcodes.Count == 0)
                {
                    var barcode = ReadString(item, "barcode");
                    if (barcode is not null)
                    {
                        barcodes.Add(barcode);
                    }
                }

                var sku = ReadLong(item, "sku");
                items.Add(new OzonProductInfo(
                    productId,
                    ReadString(item, "offer_id") ?? string.Empty,
                    sku > 0 ? sku : null,
                    ReadString(item, "name"),
                    ReadString(item, "brand"),
                    barcodes.Distinct(StringComparer.Ordinal).ToArray(),
                    ReadString(item, "category_name", "category") ?? ReadText(item, "category_id")));
            }
        }

        return new OzonProductInfoPage(items, body);
    }

    public static OzonPricesPage ParsePrices(string body)
    {
        using var document = ParseDocument(body);
        var root = document.RootElement;
        var items = new List<OzonPrice>();

        if (TryGetProperty(root, "items", out var itemsElement)
            && itemsElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in itemsElement.EnumerateArray())
            {
                var productId = ReadLong(item, "product_id");
                if (productId <= 0)
                {
                    continue;
                }

                var finalPrice = 0m;
                var oldPrice = 0m;
                var currency = "RUB";
                if (TryGetProperty(item, "price", out var priceElement))
                {
                    if (priceElement.ValueKind == JsonValueKind.Object)
                    {
                        finalPrice = ReadDecimal(priceElement, "price");
                        oldPrice = ReadDecimal(priceElement, "old_price");
                        currency = ReadString(priceElement, "currency_code", "currency") ?? "RUB";
                    }
                    else
                    {
                        finalPrice = ReadDecimalValue(priceElement);
                        oldPrice = ReadDecimal(item, "old_price");
                        currency = ReadString(item, "currency_code", "currency") ?? "RUB";
                    }
                }

                if (finalPrice <= 0m && oldPrice > 0m)
                {
                    finalPrice = oldPrice;
                }

                var price = oldPrice > finalPrice ? oldPrice : finalPrice;
                var discount = price > 0m
                    ? decimal.Round(
                        (price - finalPrice) / price * 100m,
                        2,
                        MidpointRounding.AwayFromZero)
                    : 0m;
                items.Add(new OzonPrice(
                    productId,
                    ReadString(item, "offer_id"),
                    price,
                    discount,
                    finalPrice,
                    currency));
            }
        }

        var cursor = ReadText(root, "cursor");
        var nextCursor = items.Count > 0 && !string.IsNullOrWhiteSpace(cursor) ? cursor : null;
        return new OzonPricesPage(items, nextCursor, body);
    }

    public static OzonStocksPage ParseStocks(string body)
    {
        using var document = ParseDocument(body);
        var root = document.RootElement;
        var items = new List<OzonProductStock>();

        if (TryGetProperty(root, "items", out var itemsElement)
            && itemsElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in itemsElement.EnumerateArray())
            {
                var productId = ReadLong(item, "product_id");
                if (productId <= 0)
                {
                    continue;
                }

                var offerId = ReadString(item, "offer_id");
                if (!TryGetProperty(item, "stocks", out var stocksElement)
                    || stocksElement.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                foreach (var stock in stocksElement.EnumerateArray())
                {
                    var type = ReadString(stock, "type");
                    if (string.IsNullOrWhiteSpace(type))
                    {
                        continue;
                    }

                    var warehouse = type.ToUpperInvariant();
                    if (warehouse is not ("FBO" or "FBS"))
                    {
                        continue;
                    }

                    items.Add(new OzonProductStock(
                        productId,
                        offerId,
                        warehouse,
                        checked((int)ReadLong(stock, "present"))));
                }
            }
        }

        var cursor = ReadText(root, "cursor");
        var nextCursor = items.Count > 0 && !string.IsNullOrWhiteSpace(cursor) ? cursor : null;
        return new OzonStocksPage(items, nextCursor, body);
    }

    public static OzonPostingsPage ParsePostings(string body, int limit)
    {
        using var document = ParseDocument(body);
        var root = document.RootElement;
        var container = root;
        if (!TryGetProperty(root, "postings", out var topLevelPostings))
        {
            if (TryGetProperty(root, "result", out var resultElement)
                && resultElement.ValueKind == JsonValueKind.Object)
            {
                container = resultElement;
            }
            else
            {
                throw InvalidResponse();
            }
        }

        if (!TryGetProperty(container, "postings", out var postingsElement)
            || postingsElement.ValueKind != JsonValueKind.Array)
        {
            throw InvalidResponse();
        }

        var hasMore = TryGetProperty(container, "has_next", out var hasNextElement)
            ? ReadBoolValue(hasNextElement)
            : postingsElement.GetArrayLength() >= limit;
        var cursor = ReadText(container, "cursor");
        var nextCursor = hasMore && !string.IsNullOrWhiteSpace(cursor) ? cursor : null;

        var items = new List<OzonPosting>();
        foreach (var postingElement in postingsElement.EnumerateArray())
        {
            var postingNumber = ReadText(postingElement, "posting_number");
            var inProcessAt = ReadDate(postingElement, "in_process_at");
            if (string.IsNullOrWhiteSpace(postingNumber) || inProcessAt is null)
            {
                throw InvalidResponse();
            }

            var postingItems = new List<OzonPostingItem>();
            if (TryGetProperty(postingElement, "products", out var productsElement)
                && productsElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var product in productsElement.EnumerateArray())
                {
                    var productId = ReadLong(product, "product_id");
                    var sku = ReadLong(product, "sku");
                    if (productId <= 0)
                    {
                        productId = sku;
                    }

                    if (productId <= 0)
                    {
                        continue;
                    }

                    var quantityValue = ReadLong(product, "quantity");
                    postingItems.Add(new OzonPostingItem(
                        productId,
                        ReadString(product, "offer_id"),
                        sku > 0 ? sku : null,
                        ReadString(product, "name"),
                        quantityValue > 0 ? checked((int)quantityValue) : 1,
                        ReadMoney(product, "price")));
                }
            }

            items.Add(new OzonPosting(
                postingNumber,
                ReadString(postingElement, "status") ?? string.Empty,
                inProcessAt.Value,
                ReadDate(postingElement, "shipment_date"),
                ReadDate(postingElement, "delivering_date"),
                postingItems));
        }

        return new OzonPostingsPage(items, hasMore, nextCursor, body);
    }

    public static OzonReviewPage ParseReviewsPage(string body)
    {
        using var document = ParseDocument(body);
        var root = document.RootElement;
        var items = new List<ReviewRecord>();
        if (TryGetProperty(root, "reviews", out var reviews) && reviews.ValueKind == JsonValueKind.Array)
        {
            foreach (var review in reviews.EnumerateArray())
            {
                var externalId = ReadText(review, "id");
                var rating = ReadLong(review, "rating");
                var publishedAt = ReadDate(review, "published_at")
                    ?? ReadDate(review, "created_at")
                    ?? ReadDate(review, "date");
                if (string.IsNullOrWhiteSpace(externalId) || publishedAt is null || rating <= 0)
                {
                    continue;
                }

                items.Add(new ReviewRecord(
                    externalId,
                    ReadText(review, "sku", "product_id") ?? "-",
                    VendorCode: null,
                    ProductTitle: null,
                    rating > int.MaxValue ? int.MaxValue : (int)rating,
                    ReadString(review, "text"),
                    publishedAt.Value,
                    RespondedAt: null));
            }
        }

        return new OzonReviewPage(
            items,
            ReadBool(root, "has_next"),
            ReadText(root, "last_id"));
    }

    public static OzonQuestionPage ParseQuestionsPage(string body)
    {
        using var document = ParseDocument(body);
        var root = document.RootElement;
        var items = new List<QuestionRecord>();
        if (TryGetProperty(root, "questions", out var questions) && questions.ValueKind == JsonValueKind.Array)
        {
            foreach (var question in questions.EnumerateArray())
            {
                var externalId = ReadText(question, "id");
                var publishedAt = ReadDate(question, "published_at")
                    ?? ReadDate(question, "created_at")
                    ?? ReadDate(question, "date");
                if (string.IsNullOrWhiteSpace(externalId) || publishedAt is null)
                {
                    continue;
                }

                items.Add(new QuestionRecord(
                    externalId,
                    ReadText(question, "sku", "product_id") ?? "-",
                    VendorCode: null,
                    ProductTitle: null,
                    ReadString(question, "text"),
                    publishedAt.Value,
                    AnsweredAt: null));
            }
        }

        return new OzonQuestionPage(
            items,
            ReadBool(root, "has_next"),
            ReadText(root, "last_id"));
    }

    public static IReadOnlyList<FunnelStatRecord> ParseFunnelData(string body)
    {
        using var document = ParseDocument(body);
        var root = document.RootElement;
        var result = new List<FunnelStatRecord>();
        if (!TryGetProperty(root, "result", out var resultElement)
            || !TryGetProperty(resultElement, "data", out var data))
        {
            return result;
        }

        JsonElement items;
        if (data.ValueKind == JsonValueKind.Array)
        {
            items = data;
        }
        else if (!TryGetProperty(data, "items", out items) || items.ValueKind != JsonValueKind.Array)
        {
            return result;
        }

        foreach (var item in items.EnumerateArray())
        {
            DateOnly? date = null;
            string? productId = null;
            if (TryGetProperty(item, "dimensions", out var dimensions)
                && dimensions.ValueKind == JsonValueKind.Array)
            {
                foreach (var dimension in dimensions.EnumerateArray())
                {
                    var id = ReadText(dimension, "id");
                    var name = ReadText(dimension, "name");
                    if (date is null && TryParseDateOnly(id) is { } parsedDate)
                    {
                        date = parsedDate;
                    }
                    else if (string.IsNullOrWhiteSpace(productId) && !string.IsNullOrWhiteSpace(id))
                    {
                        productId = id;
                    }
                    else if (string.IsNullOrWhiteSpace(productId) && !string.IsNullOrWhiteSpace(name))
                    {
                        productId = name;
                    }
                }
            }

            if (date is null || string.IsNullOrWhiteSpace(productId))
            {
                continue;
            }

            var metrics = new List<double>();
            if (TryGetProperty(item, "metrics", out var metricsElement)
                && metricsElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var metric in metricsElement.EnumerateArray())
                {
                    metrics.Add(ReadDoubleValue(metric));
                }
            }

            result.Add(new FunnelStatRecord(
                date.Value,
                productId,
                VendorCode: null,
                Category: null,
                MetricInt(metrics, 0),
                MetricInt(metrics, 1),
                MetricInt(metrics, 2),
                MetricInt(metrics, 3)));
        }

        return result;
    }

    public static IReadOnlyList<SearchQueryRecord> ParseTopSearchQueries(
        string body,
        DateOnly observedDate)
    {
        using var document = ParseDocument(body);
        var root = document.RootElement;
        var items = new List<SearchQueryRecord>();
        if (!TryGetProperty(root, "search_queries", out var queries)
            || queries.ValueKind != JsonValueKind.Array)
        {
            return items;
        }

        foreach (var query in queries.EnumerateArray())
        {
            var text = ReadString(query, "query");
            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            var views = ReadDouble(query, "items_views");
            items.Add(new SearchQueryRecord(
                observedDate,
                text,
                ProductExternalId: null,
                VendorCode: null,
                Category: null,
                Position: null,
                ToInt(views),
                Clicks: 0,
                Orders: 0,
                Revenue: 0m));
        }

        return items;
    }

    public static IReadOnlyList<FinanceOperationRecord> ParseFinanceTransactions(string body)
    {
        using var document = ParseDocument(body);
        var root = document.RootElement;
        var items = new List<FinanceOperationRecord>();
        if (!TryGetProperty(root, "result", out var resultElement)
            || !TryGetProperty(resultElement, "operations", out var operations)
            || operations.ValueKind != JsonValueKind.Array)
        {
            return items;
        }

        foreach (var operation in operations.EnumerateArray())
        {
            var externalId = ReadText(operation, "operation_id");
            var operationDate = ReadDate(operation, "operation_date");
            if (string.IsNullOrWhiteSpace(externalId) || operationDate is null)
            {
                continue;
            }

            string? orderNumber = null;
            if (TryGetProperty(operation, "posting", out var posting)
                && posting.ValueKind == JsonValueKind.Object)
            {
                orderNumber = ReadText(posting, "posting_number");
            }

            string? productExternalId = null;
            if (TryGetProperty(operation, "items", out var operationItems)
                && operationItems.ValueKind == JsonValueKind.Array
                && operationItems.GetArrayLength() > 0)
            {
                productExternalId = ReadText(operationItems[0], "sku");
            }

            var description = ReadString(operation, "operation_type_name");
            items.Add(new FinanceOperationRecord(
                externalId,
                operationDate.Value,
                NormalizeFinanceType(ReadString(operation, "operation_type"), description),
                orderNumber,
                productExternalId,
                VendorCode: null,
                ReadDecimal(operation, "amount"),
                description));
        }

        return items;
    }

    public static IReadOnlyDictionary<int, OzonAccrualType> ParseAccrualTypes(string body)
    {
        using var document = ParseDocument(body);
        var root = document.RootElement;
        var types = new Dictionary<int, OzonAccrualType>();
        if (!TryGetProperty(root, "accrual_types", out var elements)
            || elements.ValueKind != JsonValueKind.Array)
        {
            return types;
        }

        foreach (var element in elements.EnumerateArray())
        {
            var id = ReadLong(element, "id");
            if (id is <= 0 or > int.MaxValue)
            {
                continue;
            }

            types[(int)id] = new OzonAccrualType(
                (int)id,
                ReadString(element, "name") ?? string.Empty,
                ReadString(element, "description"));
        }

        return types;
    }

    public static OzonFinanceAccrualPage ParseFinanceAccrualPage(
        string body,
        DateOnly fallbackDate,
        IReadOnlyDictionary<int, OzonAccrualType> types)
    {
        using var document = ParseDocument(body);
        var root = document.RootElement;
        var items = new List<FinanceOperationRecord>();
        if (TryGetProperty(root, "accruals", out var accruals)
            && accruals.ValueKind == JsonValueKind.Array)
        {
            foreach (var accrual in accruals.EnumerateArray())
            {
                var externalId = ReadText(accrual, "accrual_id");
                if (string.IsNullOrWhiteSpace(externalId))
                {
                    continue;
                }

                var date = TryParseDateOnly(ReadText(accrual, "date")) ?? fallbackDate;
                var category = ReadString(accrual, "accrued_category");
                var unitNumber = ReadText(accrual, "unit_number");
                var amount = 0m;
                if (TryGetProperty(accrual, "total_amount", out var totalAmount)
                    && totalAmount.ValueKind == JsonValueKind.Object)
                {
                    amount = ReadDecimal(totalAmount, "amount");
                }

                var typeId = FindAccrualTypeId(accrual);
                OzonAccrualType? type = null;
                if (typeId is { } id)
                {
                    types.TryGetValue(id, out type);
                }

                var operationType = type is null
                    ? category?.ToUpperInvariant() == "POSTING"
                        ? FinanceOperationTypes.Sale
                        : FinanceOperationTypes.Other
                    : NormalizeFinanceType(null, type.Name);
                var description = type?.Name ?? type?.Description ?? category;
                items.Add(new FinanceOperationRecord(
                    externalId,
                    new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
                    operationType,
                    unitNumber,
                    FindAccrualProductSku(accrual),
                    VendorCode: null,
                    amount,
                    description));
            }
        }

        return new OzonFinanceAccrualPage(items, ReadText(root, "last_id"));
    }

    public static OzonSupplyOrderIdsPage ParseSupplyOrderIdsPage(string body)
    {
        using var document = ParseDocument(body);
        var root = document.RootElement;
        var ids = new List<string>();
        if (TryGetProperty(root, "order_ids", out var orderIds)
            && orderIds.ValueKind == JsonValueKind.Array)
        {
            foreach (var id in orderIds.EnumerateArray())
            {
                var text = ReadTextValue(id);
                if (!string.IsNullOrWhiteSpace(text))
                {
                    ids.Add(text.Trim());
                }
            }
        }

        return new OzonSupplyOrderIdsPage(ids, ReadText(root, "last_id"));
    }

    public static IReadOnlyList<SupplyRecord> ParseSupplyOrders(string body)
    {
        using var document = ParseDocument(body);
        var root = document.RootElement;
        var items = new List<SupplyRecord>();
        if (!TryGetProperty(root, "orders", out var orders)
            || orders.ValueKind != JsonValueKind.Array)
        {
            return items;
        }

        foreach (var order in orders.EnumerateArray())
        {
            var externalId = ReadText(order, "order_id");
            var createdAt = ReadDate(order, "created_date");
            if (string.IsNullOrWhiteSpace(externalId) || createdAt is null)
            {
                continue;
            }

            var state = ReadString(order, "state");
            var stateUpdatedAt = ReadDate(order, "state_updated_date");
            string? warehouseName = null;
            if (TryGetProperty(order, "dropoff_warehouse", out var dropoff)
                && dropoff.ValueKind == JsonValueKind.Object)
            {
                warehouseName = ReadString(dropoff, "name");
            }

            if (string.IsNullOrWhiteSpace(warehouseName)
                && TryGetProperty(order, "supplies", out var supplies)
                && supplies.ValueKind == JsonValueKind.Array
                && supplies.GetArrayLength() > 0
                && TryGetProperty(supplies[0], "storage_warehouse", out var storage)
                && storage.ValueKind == JsonValueKind.Object)
            {
                warehouseName = ReadString(storage, "name");
            }

            DateTimeOffset? plannedAt = null;
            if (TryGetProperty(order, "timeslot", out var timeslot)
                && timeslot.ValueKind == JsonValueKind.Object
                && TryGetProperty(timeslot, "timeslot", out var interval)
                && interval.ValueKind == JsonValueKind.Object)
            {
                plannedAt = ReadDate(interval, "from");
            }

            var status = MapSupplyStatus(state);
            items.Add(new SupplyRecord(
                externalId,
                ReadString(order, "order_number") ?? externalId,
                status,
                warehouseName,
                plannedAt ?? createdAt.Value,
                status is SupplyStatuses.Shipped or SupplyStatuses.InTransit
                    ? stateUpdatedAt
                    : null,
                status == SupplyStatuses.Accepted ? stateUpdatedAt : null,
                PlannedUnits: 0,
                AcceptedUnits: 0,
                RejectedUnits: 0));
        }

        return items;
    }

    public static IReadOnlyList<CompetitorPriceRecord> ParseCompetitorPrices(
        string body,
        DateOnly observedDate)
    {
        using var document = ParseDocument(body);
        var root = document.RootElement;
        var items = new List<CompetitorPriceRecord>();
        if (!TryGetProperty(root, "items", out var elements)
            || elements.ValueKind != JsonValueKind.Array)
        {
            return items;
        }

        foreach (var element in elements.EnumerateArray())
        {
            var productId = ReadText(element, "product_id");
            var ownPrice = ReadMoney(element, "price");
            if (string.IsNullOrWhiteSpace(productId) || ownPrice <= 0m)
            {
                continue;
            }

            var competitorName = "Конкуренты Ozon";
            var competitorPrice = 0m;
            if (TryGetProperty(element, "price_indexes", out var indexes)
                && indexes.ValueKind == JsonValueKind.Object)
            {
                if (TryGetProperty(indexes, "competitor_index_data", out var competitorIndex)
                    && competitorIndex.ValueKind == JsonValueKind.Object)
                {
                    competitorPrice = ReadDecimal(competitorIndex, "min_price");
                }

                if (competitorPrice <= 0m
                    && TryGetProperty(indexes, "external_index_data", out var externalIndex)
                    && externalIndex.ValueKind == JsonValueKind.Object)
                {
                    competitorName = "Внешние площадки";
                    competitorPrice = ReadDecimal(externalIndex, "min_price");
                }
            }

            if (competitorPrice <= 0m)
            {
                continue;
            }

            items.Add(new CompetitorPriceRecord(
                observedDate,
                productId,
                ReadString(element, "offer_id"),
                Category: null,
                competitorName,
                ownPrice,
                competitorPrice));
        }

        return items;
    }

    public static IReadOnlyList<OzonAdCampaign> ParseAdCampaigns(string body)
    {
        using var document = ParseDocument(body);
        var root = document.RootElement;
        var campaigns = new List<OzonAdCampaign>();
        foreach (var element in EnumerateArrays(root, "campaigns", "items"))
        {
            if (element.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var campaignId = ReadLong(element, "campaignId", "campaign_id");
            if (campaignId <= 0)
            {
                continue;
            }

            campaigns.Add(new OzonAdCampaign(
                campaignId,
                ReadString(element, "name", "title") ?? ReadString(element, "campaignName")));
        }

        return campaigns
            .GroupBy(campaign => campaign.CampaignId)
            .Select(group => group.First())
            .ToList();
    }

    public static IReadOnlyList<OzonAdStat> ParseAdStats(
        string body,
        DateOnly fallbackDate,
        IReadOnlyDictionary<string, string?> campaignNames)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return [];
        }

        using var document = ParseDocument(body);
        var root = document.RootElement;
        var items = new List<OzonAdStat>();
        foreach (var row in EnumerateStatRows(root))
        {
            if (row.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var campaignId = ReadText(row, "campaignId", "campaign_id")
                ?? ReadText(row, "campaignID");
            if (string.IsNullOrWhiteSpace(campaignId))
            {
                continue;
            }

            var date = ReadDateOnly(row, "date") ?? ReadDateOnly(row, "statDate", "stat_date") ?? fallbackDate;
            var campaignName = ReadString(row, "campaignName", "campaign_name");
            if (campaignName is null)
            {
                campaignNames.TryGetValue(campaignId, out campaignName);
            }

            var productId = ReadText(row, "productId", "product_id")
                ?? ReadText(row, "offerId", "offer_id")
                ?? ReadText(row, "sku");
            items.Add(new OzonAdStat(
                date,
                campaignId,
                campaignName,
                string.IsNullOrWhiteSpace(productId) ? null : productId.Trim(),
                ToCount(ReadLong(row, "views", "impressions")),
                ToCount(ReadLong(row, "clicks")),
                Math.Max(0m, ReadDecimal(row, "expense", "moneySpent")),
                Math.Max(0m, ReadDecimal(row, "sum", "revenue")),
                ToCount(ReadLong(row, "orders"))));
        }

        return items;
    }

    private static JsonElement[] EnumerateArrays(JsonElement root, params string[] names)
    {
        if (root.ValueKind == JsonValueKind.Array)
        {
            return root.EnumerateArray().ToArray();
        }

        if (root.ValueKind != JsonValueKind.Object)
        {
            return [];
        }

        foreach (var name in names)
        {
            if (TryGetProperty(root, name, out var array) && array.ValueKind == JsonValueKind.Array)
            {
                return array.EnumerateArray().ToArray();
            }
        }

        if (TryGetProperty(root, "result", out var result))
        {
            if (result.ValueKind == JsonValueKind.Array)
            {
                return result.EnumerateArray().ToArray();
            }

            if (result.ValueKind == JsonValueKind.Object)
            {
                foreach (var name in names)
                {
                    if (TryGetProperty(result, name, out var array) && array.ValueKind == JsonValueKind.Array)
                    {
                        return array.EnumerateArray().ToArray();
                    }
                }
            }
        }

        return [];
    }

    private static JsonElement[] EnumerateStatRows(JsonElement root)
        => EnumerateArrays(root, "rows", "statistics", "data", "items");

    private static int ToCount(long value)
        => value <= 0 ? 0 : value >= int.MaxValue ? int.MaxValue : (int)value;

    private static DateOnly? ReadDateOnly(JsonElement element, string name, string? alternateName = null)
    {
        var text = ReadText(element, name, alternateName);
        if (text is null)
        {
            return null;
        }

        if (DateOnly.TryParseExact(
            text,
            "yyyy-MM-dd",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var date))
        {
            return date;
        }

        return DateTimeOffset.TryParse(
            text,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out var parsed)
            ? MoscowTime.ToDate(parsed)
            : null;
    }

    private static int? FindAccrualTypeId(JsonElement accrual)
    {
        if (TryGetProperty(accrual, "non_item_fee", out var nonItem)
            && nonItem.ValueKind == JsonValueKind.Object)
        {
            var id = ReadLong(nonItem, "type_id");
            if (id > 0 && id <= int.MaxValue)
            {
                return (int)id;
            }
        }

        if (TryGetProperty(accrual, "item_fees", out var itemFees)
            && itemFees.ValueKind == JsonValueKind.Object
            && TryGetProperty(itemFees, "fees", out var itemFeeProducts)
            && itemFeeProducts.ValueKind == JsonValueKind.Array)
        {
            foreach (var product in itemFeeProducts.EnumerateArray())
            {
                if (!TryGetProperty(product, "fees", out var fees)
                    || fees.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                foreach (var fee in fees.EnumerateArray())
                {
                    var id = ReadLong(fee, "type_id");
                    if (id > 0 && id <= int.MaxValue)
                    {
                        return (int)id;
                    }
                }
            }
        }

        if (TryGetProperty(accrual, "container_fees", out var containerFees)
            && containerFees.ValueKind == JsonValueKind.Object
            && TryGetProperty(containerFees, "fees", out var feesList)
            && feesList.ValueKind == JsonValueKind.Array)
        {
            foreach (var fee in feesList.EnumerateArray())
            {
                var id = ReadLong(fee, "type_id");
                if (id > 0 && id <= int.MaxValue)
                {
                    return (int)id;
                }
            }
        }

        return null;
    }

    private static string? FindAccrualProductSku(JsonElement accrual)
    {
        if (TryGetProperty(accrual, "posting", out var posting)
            && posting.ValueKind == JsonValueKind.Object
            && TryGetProperty(posting, "products", out var postingProducts)
            && postingProducts.ValueKind == JsonValueKind.Array
            && postingProducts.GetArrayLength() > 0)
        {
            return ReadText(postingProducts[0], "sku");
        }

        if (TryGetProperty(accrual, "item_fees", out var itemFees)
            && itemFees.ValueKind == JsonValueKind.Object
            && TryGetProperty(itemFees, "fees", out var itemFeeProducts)
            && itemFeeProducts.ValueKind == JsonValueKind.Array
            && itemFeeProducts.GetArrayLength() > 0)
        {
            return ReadText(itemFeeProducts[0], "sku");
        }

        return null;
    }

    private static string NormalizeFinanceType(string? code, string? name)
    {
        var normalizedCode = code?.ToLowerInvariant() ?? string.Empty;
        var lowerName = name?.ToLowerInvariant() ?? string.Empty;
        if (lowerName.Contains("штраф", StringComparison.Ordinal))
        {
            return FinanceOperationTypes.Penalty;
        }

        if (normalizedCode.Contains("storage", StringComparison.Ordinal)
            || lowerName.Contains("хранен", StringComparison.Ordinal))
        {
            return FinanceOperationTypes.Storage;
        }

        if (normalizedCode.Contains("acquiring", StringComparison.Ordinal)
            || lowerName.Contains("эквайр", StringComparison.Ordinal))
        {
            return FinanceOperationTypes.Acquiring;
        }

        if (normalizedCode.Contains("logistic", StringComparison.Ordinal)
            || normalizedCode.Contains("delivery", StringComparison.Ordinal)
            || lowerName.Contains("логист", StringComparison.Ordinal)
            || lowerName.Contains("доставк", StringComparison.Ordinal))
        {
            return FinanceOperationTypes.Logistics;
        }

        if (normalizedCode.Contains("commission", StringComparison.Ordinal)
            || lowerName.Contains("комисс", StringComparison.Ordinal)
            || lowerName.Contains("вознагражд", StringComparison.Ordinal))
        {
            return FinanceOperationTypes.Commission;
        }

        if (normalizedCode.Contains("withholding", StringComparison.Ordinal)
            || normalizedCode.Contains("hold", StringComparison.Ordinal)
            || lowerName.Contains("удерж", StringComparison.Ordinal))
        {
            return FinanceOperationTypes.Deduction;
        }

        if (normalizedCode.Contains("claim", StringComparison.Ordinal)
            || normalizedCode.Contains("penalty", StringComparison.Ordinal)
            || lowerName.Contains("штраф", StringComparison.Ordinal))
        {
            return FinanceOperationTypes.Penalty;
        }

        if (normalizedCode.Contains("transfer", StringComparison.Ordinal)
            || normalizedCode.Contains("payout", StringComparison.Ordinal)
            || lowerName.Contains("выплат", StringComparison.Ordinal))
        {
            return FinanceOperationTypes.Payout;
        }

        if (normalizedCode.Contains("sale", StringComparison.Ordinal)
            || lowerName.Contains("продаж", StringComparison.Ordinal))
        {
            return FinanceOperationTypes.Sale;
        }

        return FinanceOperationTypes.Normalize(name ?? code);
    }

    private static string MapSupplyStatus(string? state)
        => state?.Trim().ToUpperInvariant() switch
        {
            "DATA_FILLING" or "READY_TO_SUPPLY" => SupplyStatuses.Planned,
            "ACCEPTED_AT_SUPPLY_WAREHOUSE" => SupplyStatuses.Shipped,
            "IN_TRANSIT" => SupplyStatuses.InTransit,
            "ACCEPTANCE_AT_STORAGE_WAREHOUSE" or "COMPLETED" => SupplyStatuses.Accepted,
            "REPORT_REJECTED" or "REJECTED_AT_SUPPLY_WAREHOUSE" or "OVERDUE" => SupplyStatuses.Discrepancy,
            _ => SupplyStatuses.Other,
        };

    private static decimal ReadMoney(JsonElement element, string name, string? alternateName = null)
    {
        if (!TryGetProperty(element, name, out var value, alternateName))
        {
            return 0m;
        }

        if (value.ValueKind == JsonValueKind.Object)
        {
            foreach (var nestedName in new[] { "amount", "price", "value" })
            {
                if (TryGetProperty(value, nestedName, out var nested))
                {
                    var parsed = ReadDecimalValue(nested);
                    if (parsed != 0m)
                    {
                        return parsed;
                    }
                }
            }

            return 0m;
        }

        return ReadDecimalValue(value);
    }

    private static double ReadDouble(JsonElement element, string name, string? alternateName = null)
        => TryGetProperty(element, name, out var value, alternateName)
            ? ReadDoubleValue(value)
            : 0d;

    private static double ReadDoubleValue(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number))
        {
            return number;
        }

        if (value.ValueKind == JsonValueKind.String
            && double.TryParse(
                value.GetString(),
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out var parsed))
        {
            return parsed;
        }

        return 0d;
    }

    private static int MetricInt(List<double> metrics, int index)
        => index < metrics.Count ? ToInt(metrics[index]) : 0;

    private static int ToInt(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0d)
        {
            return 0;
        }

        var rounded = Math.Round(value, MidpointRounding.AwayFromZero);
        return rounded >= int.MaxValue ? int.MaxValue : (int)rounded;
    }

    private static DateOnly? TryParseDateOnly(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var trimmed = text.Trim();
        if (DateOnly.TryParseExact(
            trimmed,
            "yyyy-MM-dd",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var date))
        {
            return date;
        }

        return DateTimeOffset.TryParse(
            trimmed,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out var parsed)
            ? MoscowTime.ToDate(parsed)
            : null;
    }

    private static JsonDocument ParseDocument(string body)
    {
        try
        {
            return JsonDocument.Parse(body);
        }
        catch (JsonException exception)
        {
            throw new OzonApiException(null, "Ozon API returned invalid JSON.", exception);
        }
    }

    private static OzonApiException InvalidResponse()
        => new(null, "Ozon API returned an unexpected response format.");

    private static bool TryGetProperty(
        JsonElement element,
        string name,
        out JsonElement value,
        string? alternateName = null)
    {
        value = default;
        if (element.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        if (element.TryGetProperty(name, out value))
        {
            return true;
        }

        if (alternateName is not null && element.TryGetProperty(alternateName, out value))
        {
            return true;
        }

        foreach (var property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase)
                || (alternateName is not null
                    && string.Equals(property.Name, alternateName, StringComparison.OrdinalIgnoreCase)))
            {
                value = property.Value;
                return true;
            }
        }

        return false;
    }

    private static string? ReadString(JsonElement element, string name, string? alternateName = null)
    {
        if (!TryGetProperty(element, name, out var value, alternateName)
            || value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var text = value.GetString();
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    private static string? ReadText(JsonElement element, string name, string? alternateName = null)
    {
        if (!TryGetProperty(element, name, out var value, alternateName))
        {
            return null;
        }

        var text = ReadTextValue(value);
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    private static string? ReadTextValue(JsonElement value)
        => value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            _ => null,
        };

    private static long ReadLong(JsonElement element, string name, string? alternateName = null)
        => long.TryParse(
            ReadText(element, name, alternateName),
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out var parsed)
            ? parsed
            : 0L;

    private static decimal ReadDecimal(JsonElement element, string name, string? alternateName = null)
    {
        if (!TryGetProperty(element, name, out var value, alternateName))
        {
            return 0m;
        }

        return ReadDecimalValue(value);
    }

    private static decimal ReadDecimalValue(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Number)
        {
            return value.TryGetDecimal(out var number) ? number : 0m;
        }

        if (value.ValueKind == JsonValueKind.String
            && decimal.TryParse(
                value.GetString(),
                NumberStyles.Number,
                CultureInfo.InvariantCulture,
                out var parsed))
        {
            return parsed;
        }

        return 0m;
    }

    private static bool ReadBool(JsonElement element, string name)
        => TryGetProperty(element, name, out var value) && ReadBoolValue(value);

    private static bool ReadBoolValue(JsonElement value)
        => value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.String => bool.TryParse(value.GetString(), out var parsed) && parsed,
            _ => false,
        };

    private static DateTimeOffset? ReadDate(JsonElement element, string name)
    {
        var text = ReadText(element, name);
        if (text is null)
        {
            return null;
        }

        return DateTimeOffset.TryParse(
            text,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out var parsed)
            ? parsed
            : null;
    }
}

internal sealed record OzonAdCampaign(long CampaignId, string? Name);

internal sealed record OzonReviewPage(
    IReadOnlyList<ReviewRecord> Items,
    bool HasNext,
    string? LastId);

internal sealed record OzonQuestionPage(
    IReadOnlyList<QuestionRecord> Items,
    bool HasNext,
    string? LastId);

internal sealed record OzonSupplyOrderIdsPage(
    IReadOnlyList<string> OrderIds,
    string? LastId);

internal sealed record OzonAccrualType(
    int Id,
    string Name,
    string? Description);

internal sealed record OzonFinanceAccrualPage(
    IReadOnlyList<FinanceOperationRecord> Items,
    string? LastId);

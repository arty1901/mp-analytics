using System.Globalization;
using System.Text.Json;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Metrics;
using MpAnalytics.Core.Wb;

namespace MpAnalytics.Infrastructure.Integrations.Wb;

internal static class WbJsonParser
{
    public static WbCardsPage ParseCards(string body, int limit)
    {
        using var document = ParseDocument(body);
        var root = document.RootElement;
        var items = new List<WbCard>();

        if (TryGetProperty(root, "cards", out var cards) && cards.ValueKind == JsonValueKind.Array)
        {
            foreach (var card in cards.EnumerateArray())
            {
                var barcodes = new List<string>();
                string? title = ReadString(card, "title");

                if (TryGetProperty(card, "sizes", out var sizes) && sizes.ValueKind == JsonValueKind.Array)
                {
                    foreach (var size in sizes.EnumerateArray())
                    {
                        title ??= ReadString(size, "title");
                        if (!TryGetProperty(size, "skus", out var skus)
                            || skus.ValueKind != JsonValueKind.Array)
                        {
                            continue;
                        }

                        foreach (var sku in skus.EnumerateArray())
                        {
                            var barcode = sku.ValueKind == JsonValueKind.String
                                ? sku.GetString()
                                : sku.ValueKind == JsonValueKind.Number ? sku.GetRawText() : null;
                            if (!string.IsNullOrWhiteSpace(barcode))
                            {
                                barcodes.Add(barcode.Trim());
                            }
                        }
                    }
                }

                items.Add(new WbCard(
                    ReadLong(card, "nmID", "nmId"),
                    ReadString(card, "vendorCode"),
                    title,
                    ReadString(card, "brand"),
                    ReadString(card, "subjectName", "subject"),
                    barcodes.Distinct(StringComparer.Ordinal).ToArray()));
            }
        }

        WbCardsCursor? nextCursor = null;
        if (items.Count > 0
            && items.Count >= limit
            && TryGetProperty(root, "cursor", out var cursor)
            && cursor.ValueKind == JsonValueKind.Object)
        {
            var updatedAt = ReadString(cursor, "updatedAt");
            var nmId = ReadLong(cursor, "nmID", "nmId");
            if (!string.IsNullOrWhiteSpace(updatedAt) && nmId > 0)
            {
                nextCursor = new WbCardsCursor(updatedAt, nmId);
            }
        }

        return new WbCardsPage(items, nextCursor, body);
    }

    public static WbPricesPage ParsePrices(string body, int offset, int limit)
    {
        using var document = ParseDocument(body);
        var root = document.RootElement;
        var goodsContainer = root;
        int? total = null;

        if (TryGetProperty(root, "data", out var data) && data.ValueKind == JsonValueKind.Object)
        {
            goodsContainer = data;
            if (TryGetProperty(data, "cursor", out var cursor) && cursor.ValueKind == JsonValueKind.Object)
            {
                var totalText = ReadText(cursor, "total");
                if (int.TryParse(totalText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedTotal))
                {
                    total = parsedTotal;
                }
            }
        }

        var items = new List<WbPrice>();
        var hasGoods = TryGetProperty(goodsContainer, "listGoods", out var goods)
            || TryGetProperty(goodsContainer, "goods", out goods);
        if (hasGoods && goods.ValueKind == JsonValueKind.Array)
        {
            foreach (var good in goods.EnumerateArray())
            {
                var discount = ReadDecimal(good, "discount");
                var price = 0m;
                var finalPrice = 0m;

                if (TryGetProperty(good, "sizes", out var sizes)
                    && sizes.ValueKind == JsonValueKind.Array)
                {
                    foreach (var size in sizes.EnumerateArray())
                    {
                        ReadPrice(size, discount, out price, out finalPrice);
                        break;
                    }
                }

                if (price <= 0m)
                {
                    ReadPrice(good, discount, out price, out finalPrice);
                }

                items.Add(new WbPrice(
                    ReadLong(good, "nmID", "nmId"),
                    ReadString(good, "vendorCode"),
                    price,
                    discount,
                    finalPrice,
                    ReadString(good, "currencyIsoCode4217", "currency") ?? "RUB"));
            }
        }

        var nextOffset = items.Count == limit && (total is null || total.Value > offset + items.Count)
            ? offset + items.Count
            : (int?)null;
        return new WbPricesPage(items, nextOffset, body);
    }

    public static IReadOnlyList<WbStock> ParseStocks(string body)
    {
        using var document = ParseDocument(body);
        var items = new List<WbStock>();

        foreach (var item in EnumerateRootArray(document.RootElement))
        {
            items.Add(new WbStock(
                ReadLong(item, "nmId", "nmID"),
                ReadString(item, "supplierArticle", "vendorCode"),
                ReadString(item, "barcode"),
                ReadString(item, "warehouseName") ?? "Неизвестный склад",
                checked((int)ReadLong(item, "quantity"))));
        }

        return items;
    }

    public static IReadOnlyList<WbStock> ParseStocksReport(string body)
    {
        using var document = ParseDocument(body);
        var root = document.RootElement;
        var items = new List<WbStock>();
        if (!TryGetProperty(root, "data", out var data)
            || !TryGetProperty(data, "items", out var elements)
            || elements.ValueKind != JsonValueKind.Array)
        {
            return items;
        }

        foreach (var item in elements.EnumerateArray())
        {
            items.Add(new WbStock(
                ReadLong(item, "nmId", "nmID"),
                VendorCode: null,
                Barcode: null,
                ReadString(item, "warehouseName") ?? "Неизвестный склад",
                checked((int)ReadLong(item, "quantity"))));
        }

        return items;
    }

    public static IReadOnlyList<long> ParseSalesFunnelProductIds(string body)
    {
        using var document = ParseDocument(body);
        var root = document.RootElement;
        var ids = new List<long>();
        if (!TryGetProperty(root, "data", out var data)
            || !TryGetProperty(data, "products", out var products)
            || products.ValueKind != JsonValueKind.Array)
        {
            return ids;
        }

        foreach (var entry in products.EnumerateArray())
        {
            if (TryGetProperty(entry, "product", out var product)
                && product.ValueKind == JsonValueKind.Object)
            {
                var id = ReadLong(product, "nmId", "nmID");
                if (id > 0 && !ids.Contains(id))
                {
                    ids.Add(id);
                }
            }
        }

        return ids;
    }

    public static IReadOnlyList<FunnelStatRecord> ParseSalesFunnelHistory(string body)
    {
        using var document = ParseDocument(body);
        var items = new List<FunnelStatRecord>();
        foreach (var entry in EnumerateRootArray(document.RootElement))
        {
            if (!TryGetProperty(entry, "product", out var product)
                || product.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var nmId = ReadLong(product, "nmId", "nmID");
            if (nmId <= 0)
            {
                continue;
            }

            var vendorCode = ReadString(product, "vendorCode");
            var category = ReadString(product, "subjectName");
            if (!TryGetProperty(entry, "history", out var history)
                || history.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (var day in history.EnumerateArray())
            {
                var date = ReadDateOnly(day, "date");
                if (date is null)
                {
                    continue;
                }

                items.Add(new FunnelStatRecord(
                    date.Value,
                    nmId.ToString(CultureInfo.InvariantCulture),
                    vendorCode,
                    category,
                    checked((int)ReadLong(day, "openCount")),
                    checked((int)ReadLong(day, "cartCount")),
                    checked((int)ReadLong(day, "orderCount")),
                    checked((int)ReadLong(day, "buyoutCount"))));
            }
        }

        return items;
    }

    public static IReadOnlyList<ReviewRecord> ParseFeedbacks(string body)
    {
        using var document = ParseDocument(body);
        var root = document.RootElement;
        var items = new List<ReviewRecord>();
        if (!TryGetProperty(root, "data", out var data)
            || !TryGetProperty(data, "feedbacks", out var feedbacks)
            || feedbacks.ValueKind != JsonValueKind.Array)
        {
            return items;
        }

        foreach (var feedback in feedbacks.EnumerateArray())
        {
            var externalId = ReadString(feedback, "id");
            var rating = ReadLong(feedback, "productValuation");
            var createdAt = ReadDate(feedback, "createdDate");
            if (string.IsNullOrWhiteSpace(externalId) || createdAt is null || rating <= 0)
            {
                continue;
            }

            var product = TryGetProperty(feedback, "productDetails", out var details)
                && details.ValueKind == JsonValueKind.Object
                ? details
                : default;
            DateTimeOffset? answeredAt = null;
            if (TryGetProperty(feedback, "answer", out var answer)
                && answer.ValueKind == JsonValueKind.Object)
            {
                answeredAt = ReadDate(answer, "createDate") ?? createdAt;
            }

            items.Add(new ReviewRecord(
                externalId,
                product.ValueKind == JsonValueKind.Object
                    ? ReadText(product, "nmId", "nmID") ?? "-"
                    : "-",
                product.ValueKind == JsonValueKind.Object
                    ? ReadString(product, "supplierArticle")
                    : null,
                product.ValueKind == JsonValueKind.Object
                    ? ReadString(product, "productName")
                    : null,
                rating > int.MaxValue ? int.MaxValue : (int)rating,
                ReadString(feedback, "text"),
                createdAt.Value,
                answeredAt));
        }

        return items;
    }

    public static IReadOnlyList<QuestionRecord> ParseQuestions(string body)
    {
        using var document = ParseDocument(body);
        var root = document.RootElement;
        var items = new List<QuestionRecord>();
        if (!TryGetProperty(root, "data", out var data)
            || !TryGetProperty(data, "questions", out var questions)
            || questions.ValueKind != JsonValueKind.Array)
        {
            return items;
        }

        foreach (var question in questions.EnumerateArray())
        {
            var externalId = ReadString(question, "id");
            var createdAt = ReadDate(question, "createdDate");
            if (string.IsNullOrWhiteSpace(externalId) || createdAt is null)
            {
                continue;
            }

            var product = TryGetProperty(question, "productDetails", out var details)
                && details.ValueKind == JsonValueKind.Object
                ? details
                : default;
            DateTimeOffset? answeredAt = null;
            if (TryGetProperty(question, "answer", out var answer)
                && answer.ValueKind == JsonValueKind.Object)
            {
                answeredAt = ReadDate(answer, "createDate") ?? createdAt;
            }

            items.Add(new QuestionRecord(
                externalId,
                product.ValueKind == JsonValueKind.Object
                    ? ReadText(product, "nmId", "nmID") ?? "-"
                    : "-",
                product.ValueKind == JsonValueKind.Object
                    ? ReadString(product, "supplierArticle")
                    : null,
                product.ValueKind == JsonValueKind.Object
                    ? ReadString(product, "productName")
                    : null,
                ReadString(question, "text"),
                createdAt.Value,
                answeredAt));
        }

        return items;
    }

    public static IReadOnlyList<SearchQueryRecord> ParseSearchTexts(
        string body,
        DateOnly observedDate)
    {
        using var document = ParseDocument(body);
        var root = document.RootElement;
        var items = new List<SearchQueryRecord>();
        if (!TryGetProperty(root, "data", out var data)
            || !TryGetProperty(data, "items", out var elements)
            || elements.ValueKind != JsonValueKind.Array)
        {
            return items;
        }

        foreach (var element in elements.EnumerateArray())
        {
            var query = ReadString(element, "text", "query");
            if (string.IsNullOrWhiteSpace(query))
            {
                continue;
            }

            items.Add(new SearchQueryRecord(
                observedDate,
                query,
                ReadText(element, "nmId", "nmID"),
                ReadString(element, "vendorCode"),
                ReadString(element, "subjectName"),
                ReadNestedInt(element, "avgPosition"),
                ReadNestedInt(element, "frequency"),
                ReadNestedInt(element, "openCard"),
                ReadNestedInt(element, "orders"),
                Revenue: 0m));
        }

        return items;
    }

    public static WbFinanceOperationsPage ParseFinanceOperationsPage(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return new WbFinanceOperationsPage([], null);
        }

        using var document = ParseDocument(body);
        var items = new List<FinanceOperationRecord>();
        long? lastRrdId = null;
        foreach (var row in EnumerateRootArray(document.RootElement))
        {
            var reportId = ReadText(row, "reportId");
            var rrdId = ReadText(row, "rrdId");
            var operationDate = ReadDate(row, "saleDt")
                ?? ReadDate(row, "rrDate")
                ?? ReadDate(row, "orderDt");
            if (string.IsNullOrWhiteSpace(reportId)
                || string.IsNullOrWhiteSpace(rrdId)
                || operationDate is null)
            {
                continue;
            }

            if (long.TryParse(rrdId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedRrdId))
            {
                lastRrdId = parsedRrdId;
            }

            var amount = ReadDecimal(row, "forPay");
            if (amount == 0m)
            {
                amount = ReadDecimal(row, "retailAmount");
            }

            var operationName = ReadString(row, "docTypeName") ?? ReadString(row, "sellerOperName");
            items.Add(new FinanceOperationRecord(
                $"{reportId}:{rrdId}",
                operationDate.Value,
                NormalizeFinanceType(ReadString(row, "sellerOperName"), operationName),
                ReadText(row, "orderId", "srid"),
                ReadText(row, "nmId", "nmID"),
                ReadString(row, "vendorCode"),
                amount,
                operationName));
        }

        return new WbFinanceOperationsPage(items, lastRrdId);
    }

    public static IReadOnlyList<WbSupplyListItem> ParseSupplyList(string body)
    {
        using var document = ParseDocument(body);
        var items = new List<WbSupplyListItem>();
        foreach (var element in EnumerateRootArray(document.RootElement))
        {
            var supplyId = ReadLong(element, "supplyID", "supplyId");
            var preorderId = ReadLong(element, "preorderID", "preorderId");
            var id = supplyId > 0 ? supplyId : preorderId;
            var createdAt = ReadDate(element, "createDate");
            if (id <= 0 || createdAt is null)
            {
                continue;
            }

            items.Add(new WbSupplyListItem(
                id.ToString(CultureInfo.InvariantCulture),
                supplyId <= 0,
                ReadLong(element, "statusID", "statusId") is var statusId
                    ? (int)statusId
                    : 0,
                createdAt.Value,
                ReadDate(element, "supplyDate"),
                ReadDate(element, "factDate")));
        }

        return items;
    }

    public static WbSupplyDetail ParseSupplyDetail(string body)
    {
        using var document = ParseDocument(body);
        var root = document.RootElement;
        return new WbSupplyDetail(
            ReadString(root, "warehouseName"),
            (int)ReadLong(root, "statusID", "statusId"),
            ReadDate(root, "supplyDate"),
            ReadDate(root, "factDate"),
            checked((int)ReadLong(root, "quantity")),
            checked((int)ReadLong(root, "acceptedQuantity")));
    }

    public static IReadOnlyList<WbOrder> ParseOrders(string body)
    {
        using var document = ParseDocument(body);
        var items = new List<WbOrder>();

        foreach (var item in EnumerateRootArray(document.RootElement))
        {
            var orderedAt = ReadDate(item, "date") ?? throw InvalidResponse();
            var externalId = ReadText(item, "srid") ?? ReadText(item, "gNumber") ?? throw InvalidResponse();
            items.Add(new WbOrder(
                externalId,
                ReadText(item, "gNumber") ?? externalId,
                ReadLong(item, "nmId", "nmID"),
                ReadString(item, "supplierArticle", "vendorCode"),
                ReadString(item, "barcode"),
                orderedAt,
                ReadDate(item, "lastChangeDate") ?? orderedAt,
                ReadBool(item, "isCancel"),
                ReadDate(item, "cancelDt"),
                ReadDecimal(item, "totalPrice"),
                ReadDecimal(item, "discountPercent"),
                ReadDecimal(item, "spp"),
                ReadDecimal(item, "finishedPrice"),
                ReadDecimal(item, "priceWithDisc", "priceWithDiscount"),
                ReadString(item, "orderType"),
                ReadString(item, "sticker"),
                ReadString(item, "warehouseName")));
        }

        return items;
    }

    public static IReadOnlyList<WbSale> ParseSales(string body)
    {
        using var document = ParseDocument(body);
        var items = new List<WbSale>();

        foreach (var item in EnumerateRootArray(document.RootElement))
        {
            var soldAt = ReadDate(item, "date") ?? throw InvalidResponse();
            var saleId = ReadText(item, "saleID", "saleId") ?? throw InvalidResponse();
            items.Add(new WbSale(
                saleId,
                ReadText(item, "gNumber"),
                ReadText(item, "srid"),
                ReadLong(item, "nmId", "nmID"),
                ReadString(item, "supplierArticle", "vendorCode"),
                ReadString(item, "barcode"),
                soldAt,
                ReadDate(item, "lastChangeDate") ?? soldAt,
                ReadDecimal(item, "totalPrice"),
                ReadDecimal(item, "discountPercent"),
                ReadDecimal(item, "spp"),
                ReadDecimal(item, "finishedPrice"),
                ReadDecimal(item, "priceWithDisc", "priceWithDiscount"),
                ReadDecimal(item, "forPay"),
                ReadBool(item, "isStorno"),
                ReadString(item, "orderType"),
                ReadString(item, "sticker"),
                ReadString(item, "warehouseName")));
        }

        return items;
    }

    public static IReadOnlyList<long> ParseAdCampaignIds(string body, DateTimeOffset completedSince)
    {
        using var document = ParseDocument(body);
        var root = document.RootElement;
        var ids = new List<long>();
        if (root.ValueKind == JsonValueKind.Array)
        {
            AddCampaignIds(root, ids, groupStatus: null, completedSince);
        }
        else if (root.ValueKind == JsonValueKind.Object)
        {
            if (TryGetProperty(root, "adverts", out var adverts)
                && adverts.ValueKind == JsonValueKind.Array)
            {
                foreach (var group in adverts.EnumerateArray())
                {
                    var status = ReadOptionalStatus(group);
                    if (TryGetProperty(group, "advert_list", out var advertList)
                        && advertList.ValueKind == JsonValueKind.Array)
                    {
                        AddCampaignIds(advertList, ids, status, completedSince);
                    }
                    else
                    {
                        AddCampaignId(group, ids, status, completedSince);
                    }
                }
            }
            else
            {
                AddCampaignId(root, ids, ReadOptionalStatus(root), completedSince);
            }
        }

        return ids;
    }

    public static IReadOnlyList<WbAdStat> ParseAdStats(string body, DateOnly fallbackDate)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return [];
        }

        using var document = ParseDocument(body);
        var root = document.RootElement;
        IEnumerable<JsonElement> campaignElements;
        if (root.ValueKind == JsonValueKind.Array)
        {
            campaignElements = root.EnumerateArray();
        }
        else if (root.ValueKind == JsonValueKind.Null || root.ValueKind == JsonValueKind.Undefined)
        {
            return [];
        }
        else if (root.ValueKind == JsonValueKind.Object
            && TryGetProperty(root, "result", out var result)
            && result.ValueKind == JsonValueKind.Array)
        {
            campaignElements = result.EnumerateArray();
        }
        else if (root.ValueKind == JsonValueKind.Object
            && TryGetProperty(root, "data", out var data)
            && data.ValueKind == JsonValueKind.Array)
        {
            campaignElements = data.EnumerateArray();
        }
        else if (root.ValueKind == JsonValueKind.Object)
        {
            campaignElements = [root];
        }
        else
        {
            throw InvalidResponse();
        }

        var items = new List<WbAdStat>();
        foreach (var campaign in campaignElements)
        {
            if (campaign.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var campaignId = ReadText(campaign, "advertId", "advert_id")
                ?? ReadText(campaign, "campaignId")
                ?? ReadText(campaign, "id");
            if (string.IsNullOrWhiteSpace(campaignId))
            {
                continue;
            }

            var campaignName = ReadString(campaign, "campaignName", "name");
            if (TryGetProperty(campaign, "days", out var days) && days.ValueKind == JsonValueKind.Array)
            {
                foreach (var day in days.EnumerateArray())
                {
                    if (day.ValueKind != JsonValueKind.Object)
                    {
                        continue;
                    }

                    var date = ReadDateOnly(day, "date") ?? fallbackDate;
                    var rows = CollectAdRows(day);
                    if (rows.Count == 0)
                    {
                        if (HasMetricFields(day))
                        {
                            items.Add(BuildAdStat(campaignId, campaignName, date, day));
                        }

                        continue;
                    }

                    foreach (var row in rows)
                    {
                        items.Add(BuildAdStat(campaignId, campaignName, date, row));
                    }
                }
            }
            else if (HasMetricFields(campaign))
            {
                items.Add(BuildAdStat(campaignId, campaignName, fallbackDate, campaign));
            }
        }

        return items;
    }

    private static void AddCampaignIds(
        JsonElement array,
        List<long> ids,
        int? groupStatus,
        DateTimeOffset completedSince)
    {
        foreach (var element in array.EnumerateArray())
        {
            var status = groupStatus ?? ReadOptionalStatus(element);
            AddCampaignId(element, ids, status, completedSince);
        }
    }

    private static void AddCampaignId(
        JsonElement element,
        List<long> ids,
        int? status,
        DateTimeOffset completedSince)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        var id = ReadLong(element, "advertId", "advert_id");
        if (id <= 0)
        {
            id = ReadLong(element, "campaignId", "id");
        }

        if (id <= 0 || ids.Contains(id))
        {
            return;
        }

        if (status is int campaignStatus && campaignStatus is not (7 or 9 or 11))
        {
            return;
        }

        if (status == 7)
        {
            var changeTime = ReadDate(element, "changeTime");
            if (changeTime is { } completedAt && completedAt < completedSince)
            {
                return;
            }
        }

        ids.Add(id);
    }

    private static int? ReadOptionalStatus(JsonElement element)
    {
        var status = ReadLong(element, "status");
        return status == 0 ? null : (int)status;
    }

    private static List<JsonElement> CollectAdRows(JsonElement day)
    {
        var rows = new List<JsonElement>();
        if (TryGetProperty(day, "apps", out var apps) && apps.ValueKind == JsonValueKind.Array)
        {
            foreach (var app in apps.EnumerateArray())
            {
                AddNestedRows(app, rows);
            }
        }

        AddNestedRows(day, rows);
        return rows;
    }

    private static void AddNestedRows(JsonElement container, List<JsonElement> rows)
    {
        if (container.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        foreach (var propertyName in new[] { "nm", "nms", "items", "products", "skus" })
        {
            if (!TryGetProperty(container, propertyName, out var nested)
                || nested.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (var row in nested.EnumerateArray())
            {
                if (row.ValueKind == JsonValueKind.Object)
                {
                    rows.Add(row);
                }
            }
        }
    }

    private static bool HasMetricFields(JsonElement element)
        => HasAnyProperty(element, "views", "impressions", "clicks", "spend", "orders", "sum");

    private static WbAdStat BuildAdStat(
        string campaignId,
        string? campaignName,
        DateOnly date,
        JsonElement metrics)
    {
        var nmId = ReadLong(metrics, "nmId", "nmID");
        if (nmId <= 0)
        {
            nmId = ReadLong(metrics, "productId", "itemId");
        }

        var spend = ReadDecimal(metrics, "spend", "expense");
        if (spend == 0m)
        {
            spend = ReadDecimal(metrics, "sum", "cost");
        }

        var revenue = ReadDecimal(metrics, "sum_price", "revenue");
        return new WbAdStat(
            date,
            campaignId,
            campaignName,
            nmId > 0 ? nmId.ToString(CultureInfo.InvariantCulture) : null,
            ToCount(ReadLong(metrics, "views", "impressions")),
            ToCount(ReadLong(metrics, "clicks")),
            Math.Max(0m, spend),
            Math.Max(0m, revenue),
            ToCount(ReadLong(metrics, "orders")));
    }

    private static int ToCount(long value)
        => value <= 0 ? 0 : value >= int.MaxValue ? int.MaxValue : (int)value;

    private static bool HasAnyProperty(JsonElement element, params string[] names)
    {
        foreach (var name in names)
        {
            if (TryGetProperty(element, name, out _))
            {
                return true;
            }
        }

        return false;
    }

    private static DateOnly? ReadDateOnly(JsonElement element, string name)
    {
        var text = ReadText(element, name);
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

    private static int ReadNestedInt(JsonElement element, string containerName)
    {
        if (!TryGetProperty(element, containerName, out var container))
        {
            return 0;
        }

        if (container.ValueKind == JsonValueKind.Object)
        {
            var value = ReadLong(container, "current");
            return value <= 0 ? 0 : value >= int.MaxValue ? int.MaxValue : (int)value;
        }

        var direct = ReadText(element, containerName);
        return int.TryParse(direct, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : 0;
    }

    private static string NormalizeFinanceType(string? operationName, string? documentType)
    {
        var text = $"{operationName} {documentType}".ToLowerInvariant();
        if (text.Contains("штраф", StringComparison.Ordinal))
        {
            return FinanceOperationTypes.Penalty;
        }

        if (text.Contains("хранен", StringComparison.Ordinal))
        {
            return FinanceOperationTypes.Storage;
        }

        if (text.Contains("логист", StringComparison.Ordinal)
            || text.Contains("доставк", StringComparison.Ordinal))
        {
            return FinanceOperationTypes.Logistics;
        }

        if (text.Contains("эквайр", StringComparison.Ordinal))
        {
            return FinanceOperationTypes.Acquiring;
        }

        if (text.Contains("удерж", StringComparison.Ordinal))
        {
            return FinanceOperationTypes.Deduction;
        }

        if (text.Contains("выплат", StringComparison.Ordinal)
            || text.Contains("перечислен", StringComparison.Ordinal))
        {
            return FinanceOperationTypes.Payout;
        }

        if (text.Contains("комисс", StringComparison.Ordinal)
            || text.Contains("вознагражд", StringComparison.Ordinal))
        {
            return FinanceOperationTypes.Commission;
        }

        if (text.Contains("продаж", StringComparison.Ordinal)
            || text.Contains("реализац", StringComparison.Ordinal))
        {
            return FinanceOperationTypes.Sale;
        }

        return FinanceOperationTypes.Normalize(operationName ?? documentType);
    }

    private static JsonDocument ParseDocument(string body)
    {
        try
        {
            return JsonDocument.Parse(body);
        }
        catch (JsonException exception)
        {
            throw new WbApiException(null, "Wildberries API returned invalid JSON.", exception);
        }
    }

    private static WbApiException InvalidResponse()
        => new(null, "Wildberries API returned an unexpected response format.");

    private static JsonElement.ArrayEnumerator EnumerateRootArray(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Array)
        {
            throw InvalidResponse();
        }

        return element.EnumerateArray();
    }

    private static void ReadPrice(
        JsonElement element,
        decimal discount,
        out decimal price,
        out decimal finalPrice)
    {
        price = 0m;
        decimal? productFromPriceObject = null;

        if (TryGetProperty(element, "price", out var priceElement))
        {
            if (priceElement.ValueKind == JsonValueKind.Object)
            {
                var basic = TryGetProperty(priceElement, "basic", out var basicElement)
                    ? ReadDecimalValue(basicElement)
                    : 0m;
                var product = TryGetProperty(priceElement, "product", out var productElement)
                    ? ReadDecimalValue(productElement)
                    : 0m;
                price = basic > 0m ? basic : product;
                if (product > 0m)
                {
                    productFromPriceObject = product;
                }
            }
            else
            {
                price = ReadDecimalValue(priceElement);
            }
        }

        var discountedPrice = TryGetProperty(element, "discountedPrice", out var discountedElement)
            ? ReadDecimalValue(discountedElement)
            : 0m;
        finalPrice = discountedPrice > 0m
            ? discountedPrice
            : productFromPriceObject
                ?? (price > 0m
                    ? decimal.Round(price * (1 - (discount / 100m)), 2, MidpointRounding.AwayFromZero)
                    : 0m);

        if (price <= 0m && finalPrice > 0m)
        {
            price = finalPrice;
        }
    }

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

        var text = value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            _ => null,
        };
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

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
    {
        if (!TryGetProperty(element, name, out var value))
        {
            return false;
        }

        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.String => bool.TryParse(value.GetString(), out var parsed) && parsed,
            _ => false,
        };
    }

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

internal sealed record WbFinanceOperationsPage(
    IReadOnlyList<FinanceOperationRecord> Items,
    long? LastRrdId);

internal sealed record WbSupplyListItem(
    string ExternalId,
    bool IsPreorder,
    int StatusId,
    DateTimeOffset CreatedAt,
    DateTimeOffset? SupplyDate,
    DateTimeOffset? FactDate);

internal sealed record WbSupplyDetail(
    string? WarehouseName,
    int StatusId,
    DateTimeOffset? SupplyDate,
    DateTimeOffset? FactDate,
    int Quantity,
    int AcceptedQuantity);

using System.Globalization;
using System.Text.Json;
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
        if (TryGetProperty(goodsContainer, "goods", out var goods)
            && goods.ValueKind == JsonValueKind.Array)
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

    public static IReadOnlyList<long> ParseAdCampaignIds(string body)
    {
        using var document = ParseDocument(body);
        var root = document.RootElement;
        var ids = new List<long>();
        if (root.ValueKind == JsonValueKind.Array)
        {
            AddCampaignIds(root, ids);
        }
        else if (root.ValueKind == JsonValueKind.Object)
        {
            if (TryGetProperty(root, "adverts", out var adverts)
                && adverts.ValueKind == JsonValueKind.Array)
            {
                foreach (var group in adverts.EnumerateArray())
                {
                    if (TryGetProperty(group, "advert_list", out var advertList)
                        && advertList.ValueKind == JsonValueKind.Array)
                    {
                        AddCampaignIds(advertList, ids);
                    }
                    else
                    {
                        AddCampaignId(group, ids);
                    }
                }
            }
            else
            {
                AddCampaignId(root, ids);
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
        else if (root.ValueKind == JsonValueKind.Object
            && TryGetProperty(root, "result", out var result)
            && result.ValueKind == JsonValueKind.Array)
        {
            campaignElements = result.EnumerateArray();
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

    private static void AddCampaignIds(JsonElement array, List<long> ids)
    {
        foreach (var element in array.EnumerateArray())
        {
            AddCampaignId(element, ids);
        }
    }

    private static void AddCampaignId(JsonElement element, List<long> ids)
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

        if (id > 0 && !ids.Contains(id))
        {
            ids.Add(id);
        }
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

        foreach (var propertyName in new[] { "nm", "items", "products", "skus" })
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

        return new WbAdStat(
            date,
            campaignId,
            campaignName,
            nmId > 0 ? nmId.ToString(CultureInfo.InvariantCulture) : null,
            ToCount(ReadLong(metrics, "views", "impressions")),
            ToCount(ReadLong(metrics, "clicks")),
            Math.Max(0m, ReadDecimal(metrics, "spend", "expense")),
            Math.Max(0m, ReadDecimal(metrics, "sum", "revenue")),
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

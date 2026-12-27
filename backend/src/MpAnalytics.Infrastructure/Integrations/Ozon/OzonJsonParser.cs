using System.Globalization;
using System.Text.Json;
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
        if (!TryGetProperty(root, "result", out var resultElement))
        {
            throw InvalidResponse();
        }

        JsonElement.ArrayEnumerator postingsEnumerator;
        bool hasMore;
        if (resultElement.ValueKind == JsonValueKind.Array)
        {
            postingsEnumerator = resultElement.EnumerateArray();
            hasMore = resultElement.GetArrayLength() >= limit;
        }
        else if (resultElement.ValueKind == JsonValueKind.Object)
        {
            if (!TryGetProperty(resultElement, "postings", out var postingsElement)
                || postingsElement.ValueKind != JsonValueKind.Array)
            {
                throw InvalidResponse();
            }

            postingsEnumerator = postingsElement.EnumerateArray();
            hasMore = TryGetProperty(resultElement, "has_next", out var hasNextElement)
                ? ReadBoolValue(hasNextElement)
                : postingsElement.GetArrayLength() >= limit;
        }
        else
        {
            throw InvalidResponse();
        }

        var items = new List<OzonPosting>();
        foreach (var postingElement in postingsEnumerator)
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
                    if (productId <= 0)
                    {
                        continue;
                    }

                    var sku = ReadLong(product, "sku");
                    var quantityValue = ReadLong(product, "quantity");
                    postingItems.Add(new OzonPostingItem(
                        productId,
                        ReadString(product, "offer_id"),
                        sku > 0 ? sku : null,
                        ReadString(product, "name"),
                        quantityValue > 0 ? checked((int)quantityValue) : 1,
                        ReadDecimal(product, "price")));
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

        return new OzonPostingsPage(items, hasMore, body);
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

using System.Globalization;
using System.Text.Json;
using MpAnalytics.Core.Analytics;
using MpAnalytics.Core.Metrics;

namespace MpAnalytics.Infrastructure.Integrations.Common;

internal static class AnalyticsJsonParser
{
    public static IReadOnlyList<FunnelStatRecord> ParseFunnel(string body)
    {
        using var document = ParseDocument(body);
        var result = new List<FunnelStatRecord>();
        foreach (var item in EnumerateItems(document.RootElement))
        {
            var date = ReadDateOnly(item, "date", "statDate", "stat_date", "day");
            var productId = ReadString(item, "productExternalId", "product_external_id", "productId", "product_id", "nmId", "nmID", "sku");
            if (date is null || string.IsNullOrWhiteSpace(productId))
            {
                continue;
            }

            result.Add(new FunnelStatRecord(
                date.Value,
                productId,
                ReadString(item, "vendorCode", "vendor_code", "supplierArticle", "offer_id"),
                ReadString(item, "category", "subjectName", "category_name"),
                ReadInt(item, "views", "viewCount", "impressions"),
                ReadInt(item, "addToCart", "add_to_cart", "cartCount", "carts"),
                ReadInt(item, "orders", "orderCount"),
                ReadInt(item, "buyouts", "buyoutCount", "purchases")));
        }

        return result;
    }

    public static IReadOnlyList<ReviewRecord> ParseReviews(string body)
    {
        using var document = ParseDocument(body);
        var result = new List<ReviewRecord>();
        foreach (var item in EnumerateItems(document.RootElement))
        {
            var externalId = ReadString(item, "externalId", "external_id", "id", "reviewId", "review_id");
            var createdAt = ReadDateTimeOffset(item, "createdAt", "created_at", "created", "date");
            var rating = ReadInt(item, "rating", "ratingValue");
            if (string.IsNullOrWhiteSpace(externalId) || createdAt is null || rating <= 0)
            {
                continue;
            }

            result.Add(new ReviewRecord(
                externalId,
                ReadString(item, "productExternalId", "product_external_id", "productId", "product_id", "nmId", "nmID", "sku") ?? "-",
                ReadString(item, "vendorCode", "vendor_code", "offer_id", "supplierArticle"),
                ReadString(item, "productTitle", "product_title", "title", "productName", "name"),
                rating,
                ReadString(item, "text", "content", "comment"),
                createdAt.Value,
                ReadDateTimeOffset(item, "respondedAt", "responded_at", "responseDate", "answerDate")));
        }

        return result;
    }

    public static IReadOnlyList<QuestionRecord> ParseQuestions(string body)
    {
        using var document = ParseDocument(body);
        var result = new List<QuestionRecord>();
        foreach (var item in EnumerateItems(document.RootElement))
        {
            var externalId = ReadString(item, "externalId", "external_id", "id", "questionId", "question_id");
            var createdAt = ReadDateTimeOffset(item, "createdAt", "created_at", "created", "date");
            if (string.IsNullOrWhiteSpace(externalId) || createdAt is null)
            {
                continue;
            }

            result.Add(new QuestionRecord(
                externalId,
                ReadString(item, "productExternalId", "product_external_id", "productId", "product_id", "nmId", "nmID", "sku") ?? "-",
                ReadString(item, "vendorCode", "vendor_code", "offer_id", "supplierArticle"),
                ReadString(item, "productTitle", "product_title", "title", "productName", "name"),
                ReadString(item, "text", "content", "question"),
                createdAt.Value,
                ReadDateTimeOffset(item, "answeredAt", "answered_at", "answerDate", "publishedAt")));
        }

        return result;
    }

    public static IReadOnlyList<SearchQueryRecord> ParseSearchQueries(string body)
    {
        using var document = ParseDocument(body);
        var result = new List<SearchQueryRecord>();
        foreach (var item in EnumerateItems(document.RootElement))
        {
            var date = ReadDateOnly(item, "date", "statDate", "stat_date", "day");
            var query = ReadString(item, "query", "queryText", "query_text", "searchQuery", "search_query");
            if (date is null || string.IsNullOrWhiteSpace(query))
            {
                continue;
            }

            var position = ReadNullableInt(item, "position", "avgPosition", "avg_position");
            result.Add(new SearchQueryRecord(
                date.Value,
                query,
                ReadString(item, "productExternalId", "product_external_id", "productId", "product_id", "nmId", "nmID", "sku"),
                ReadString(item, "vendorCode", "vendor_code", "offer_id", "supplierArticle"),
                ReadString(item, "category", "category_name"),
                position,
                ReadInt(item, "impressions", "views", "shows"),
                ReadInt(item, "clicks", "clickCount"),
                ReadInt(item, "orders", "orderCount"),
                ReadDecimal(item, "revenue", "sum", "gmv")));
        }

        return result;
    }

    public static IReadOnlyList<FinanceOperationRecord> ParseFinanceOperations(string body)
    {
        using var document = ParseDocument(body);
        var result = new List<FinanceOperationRecord>();
        foreach (var item in EnumerateItems(document.RootElement))
        {
            var externalId = ReadString(item, "externalId", "external_id", "id", "operationId", "operation_id");
            var date = ReadDateTimeOffset(item, "operationDate", "operation_date", "date", "operationTime");
            if (string.IsNullOrWhiteSpace(externalId) || date is null)
            {
                continue;
            }

            result.Add(new FinanceOperationRecord(
                externalId,
                date.Value,
                FinanceOperationTypes.Normalize(ReadString(item, "operationType", "operation_type", "type", "operation")),
                ReadString(item, "orderNumber", "order_number", "orderId", "order_id"),
                ReadString(item, "productExternalId", "product_external_id", "productId", "product_id", "nmId", "nmID", "sku"),
                ReadString(item, "vendorCode", "vendor_code", "offer_id", "supplierArticle"),
                ReadDecimal(item, "amount", "value", "sum"),
                ReadString(item, "description", "comment", "operationName")));
        }

        return result;
    }

    public static IReadOnlyList<SupplyRecord> ParseSupplies(string body)
    {
        using var document = ParseDocument(body);
        var result = new List<SupplyRecord>();
        foreach (var item in EnumerateItems(document.RootElement))
        {
            var externalId = ReadString(item, "externalId", "external_id", "id", "supplyId", "supply_id");
            var plannedAt = ReadDateTimeOffset(item, "plannedAt", "planned_at", "plannedDate", "date");
            if (string.IsNullOrWhiteSpace(externalId) || plannedAt is null)
            {
                continue;
            }

            result.Add(new SupplyRecord(
                externalId,
                ReadString(item, "number", "supplyNumber", "supply_number", "name") ?? externalId,
                SupplyStatuses.Normalize(ReadString(item, "status", "state")),
                ReadString(item, "warehouseName", "warehouse_name", "warehouse", "storageName"),
                plannedAt.Value,
                ReadDateTimeOffset(item, "shippedAt", "shipped_at", "shippedDate"),
                ReadDateTimeOffset(item, "acceptedAt", "accepted_at", "acceptedDate"),
                ReadInt(item, "plannedUnits", "planned_units", "planned", "quantityPlanned"),
                ReadInt(item, "acceptedUnits", "accepted_units", "accepted", "quantityAccepted"),
                ReadInt(item, "rejectedUnits", "rejected_units", "rejected", "quantityRejected")));
        }

        return result;
    }

    public static IReadOnlyList<CompetitorPriceRecord> ParseCompetitorPrices(string body)
    {
        using var document = ParseDocument(body);
        var result = new List<CompetitorPriceRecord>();
        foreach (var item in EnumerateItems(document.RootElement))
        {
            var date = ReadDateOnly(item, "observedDate", "observed_date", "date", "day");
            var productId = ReadString(item, "productExternalId", "product_external_id", "productId", "product_id", "sku");
            if (date is null || string.IsNullOrWhiteSpace(productId))
            {
                continue;
            }

            result.Add(new CompetitorPriceRecord(
                date.Value,
                productId,
                ReadString(item, "vendorCode", "vendor_code", "offer_id"),
                ReadString(item, "category", "category_name"),
                ReadString(item, "competitorName", "competitor_name", "competitor", "name") ?? "Конкурент",
                ReadDecimal(item, "ownPrice", "own_price", "own"),
                ReadDecimal(item, "competitorPrice", "competitor_price", "price")));
        }

        return result;
    }

    private static JsonDocument ParseDocument(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            throw new InvalidOperationException("API response is empty.");
        }

        return JsonDocument.Parse(body);
    }

    private static List<JsonElement> EnumerateItems(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Array)
        {
            return root.EnumerateArray().ToList();
        }

        if (root.ValueKind != JsonValueKind.Object)
        {
            return [];
        }

        string[] containers = ["items", "rows", "data", "results", "list", "result"];
        foreach (var container in containers)
        {
            if (!TryGet(root, container, out var value))
            {
                continue;
            }

            if (value.ValueKind == JsonValueKind.Array)
            {
                return value.EnumerateArray().ToList();
            }

            if (value.ValueKind == JsonValueKind.Object)
            {
                foreach (var nested in containers)
                {
                    if (TryGet(value, nested, out var nestedValue)
                        && nestedValue.ValueKind == JsonValueKind.Array)
                    {
                        return nestedValue.EnumerateArray().ToList();
                    }
                }
            }
        }

        return [];
    }

    private static bool TryGet(JsonElement element, string name, out JsonElement value)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(Normalize(property.Name), Normalize(name), StringComparison.Ordinal))
                {
                    value = property.Value;
                    return true;
                }
            }
        }

        value = default;
        return false;
    }

    private static string Normalize(string value)
        => value.Replace("_", string.Empty, StringComparison.Ordinal)
            .Replace("-", string.Empty, StringComparison.Ordinal)
            .ToLowerInvariant();

    private static string? ReadString(JsonElement element, params string[] names)
    {
        foreach (var name in names)
        {
            if (!TryGet(element, name, out var value) || value.ValueKind == JsonValueKind.Null)
            {
                continue;
            }

            var text = value.ValueKind switch
            {
                JsonValueKind.String => value.GetString(),
                JsonValueKind.Number => value.GetRawText(),
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                _ => null,
            };
            if (!string.IsNullOrWhiteSpace(text))
            {
                return text.Trim();
            }
        }

        return null;
    }

    private static int ReadInt(JsonElement element, params string[] names)
    {
        foreach (var name in names)
        {
            if (!TryGet(element, name, out var value) || value.ValueKind == JsonValueKind.Null)
            {
                continue;
            }

            if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number))
            {
                return number;
            }

            if (value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var decimalValue))
            {
                return checked((int)decimalValue);
            }

            if (value.ValueKind == JsonValueKind.String
                && int.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
            {
                return parsed;
            }
        }

        return 0;
    }

    private static int? ReadNullableInt(JsonElement element, params string[] names)
    {
        foreach (var name in names)
        {
            if (!TryGet(element, name, out var value) || value.ValueKind == JsonValueKind.Null)
            {
                continue;
            }

            var parsed = ReadInt(element, name);
            if (parsed > 0)
            {
                return parsed;
            }
        }

        return null;
    }

    private static decimal ReadDecimal(JsonElement element, params string[] names)
    {
        foreach (var name in names)
        {
            if (!TryGet(element, name, out var value) || value.ValueKind == JsonValueKind.Null)
            {
                continue;
            }

            if (value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var number))
            {
                return number;
            }

            if (value.ValueKind == JsonValueKind.String)
            {
                var text = value.GetString()?.Trim().Replace(",", ".", StringComparison.Ordinal);
                if (decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed))
                {
                    return parsed;
                }
            }
        }

        return 0m;
    }

    private static DateOnly? ReadDateOnly(JsonElement element, params string[] names)
    {
        foreach (var name in names)
        {
            if (!TryGet(element, name, out var value) || value.ValueKind == JsonValueKind.Null)
            {
                continue;
            }

            if (value.ValueKind == JsonValueKind.String)
            {
                var text = value.GetString()?.Trim();
                if (DateOnly.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                {
                    return date;
                }

                if (DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed))
                {
                    return MoscowTime.ToDate(parsed);
                }
            }
        }

        return null;
    }

    private static DateTimeOffset? ReadDateTimeOffset(JsonElement element, params string[] names)
    {
        foreach (var name in names)
        {
            if (!TryGet(element, name, out var value) || value.ValueKind == JsonValueKind.Null)
            {
                continue;
            }

            if (value.ValueKind == JsonValueKind.String)
            {
                var text = value.GetString()?.Trim();
                if (DateTimeOffset.TryParse(
                    text,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                    out var parsed))
                {
                    return parsed;
                }
            }

            if (value.ValueKind == JsonValueKind.Number
                && value.TryGetInt64(out var unix)
                && unix > 0)
            {
                return unix > 10_000_000_000
                    ? DateTimeOffset.FromUnixTimeMilliseconds(unix)
                    : DateTimeOffset.FromUnixTimeSeconds(unix);
            }
        }

        return null;
    }
}

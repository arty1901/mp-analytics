namespace MpAnalytics.Ai.Tools;

internal static class AiToolSchemas
{
    private const string DaysProperty = """
        "days": {
          "type": "integer",
          "minimum": 1,
          "maximum": 366,
          "description": "Период в днях: последние N дней включая сегодня (МСК). Если не указан, используется период из контекста запроса."
        }
        """;

    private const string MarketplaceProperty = """
        "marketplace": {
          "type": "string",
          "enum": ["wb", "ozon", "all"],
          "description": "Маркетплейс: wb, ozon или all (оба). Если не указан, используется контекст запроса."
        }
        """;

    public const string GetKpi = $$"""
        {
          "type": "object",
          "properties": {
            {{DaysProperty}},
            {{MarketplaceProperty}}
          },
          "additionalProperties": false
        }
        """;

    public const string GetSalesBySku = $$"""
        {
          "type": "object",
          "properties": {
            {{DaysProperty}},
            {{MarketplaceProperty}},
            "category": { "type": "string", "description": "Категория товара (точное совпадение без учёта регистра)." },
            "sku": { "type": "string", "description": "Артикул или часть названия товара." },
            "limit": { "type": "integer", "minimum": 1, "maximum": 20, "description": "Количество SKU в ответе, по умолчанию 10." },
            "sort_by": {
              "type": "string",
              "enum": ["gmv_bought", "gross_profit", "units_bought"],
              "description": "Сортировка: gmv_bought (по умолчанию), gross_profit или units_bought."
            }
          },
          "additionalProperties": false
        }
        """;

    public const string GetStockHealth = $$"""
        {
          "type": "object",
          "properties": {
            {{DaysProperty}},
            {{MarketplaceProperty}},
            "category": { "type": "string", "description": "Категория товара." },
            "sku": { "type": "string", "description": "Артикул товара." },
            "warehouse": { "type": "string", "description": "Склад." },
            "limit": { "type": "integer", "minimum": 1, "maximum": 20, "description": "Количество SKU в ответе, по умолчанию 10." }
          },
          "additionalProperties": false
        }
        """;

    public const string GetAdsEfficiency = $$"""
        {
          "type": "object",
          "properties": {
            {{DaysProperty}},
            {{MarketplaceProperty}},
            "category": { "type": "string", "description": "Категория товара." },
            "sku": { "type": "string", "description": "Артикул товара." },
            "campaign": { "type": "string", "description": "Идентификатор или название кампании." },
            "group_by": {
              "type": "string",
              "enum": ["campaign", "sku"],
              "description": "Группировка топа: campaign (по умолчанию) или sku."
            },
            "limit": { "type": "integer", "minimum": 1, "maximum": 20, "description": "Количество строк в топе, по умолчанию 10." }
          },
          "additionalProperties": false
        }
        """;

    public const string ExplainVariance = $$"""
        {
          "type": "object",
          "properties": {
            {{DaysProperty}},
            {{MarketplaceProperty}}
          },
          "additionalProperties": false
        }
        """;

    public const string GetReviewsSummary = $$"""
        {
          "type": "object",
          "properties": {
            {{DaysProperty}},
            {{MarketplaceProperty}},
            "limit": { "type": "integer", "minimum": 1, "maximum": 20, "description": "Количество примеров отзывов, по умолчанию 5." }
          },
          "additionalProperties": false
        }
        """;

    public const string GetFunnel = $$"""
        {
          "type": "object",
          "properties": {
            {{DaysProperty}},
            {{MarketplaceProperty}},
            "category": { "type": "string", "description": "Категория товара." },
            "sku": { "type": "string", "description": "Артикул товара." },
            "limit": { "type": "integer", "minimum": 1, "maximum": 20, "description": "Количество SKU в таблице, по умолчанию 10." }
          },
          "additionalProperties": false
        }
        """;

    public const string GenerateReport = $$"""
        {
          "type": "object",
          "properties": {
            "type": {
              "type": "string",
              "enum": ["summary", "assortment", "stocks", "ads", "funnel", "reviews", "search", "finance", "supplies", "prices"],
              "description": "Тип XLSX-отчёта: summary (сводка P&L), assortment (ABC/XYZ), stocks (остатки), ads (реклама), funnel (воронка), reviews (отзывы и вопросы), search (поисковые запросы), finance (финансы и unit-экономика), supplies (поставки и приёмка) или prices (цены и конкуренты)."
            },
            {{DaysProperty}},
            {{MarketplaceProperty}}
          },
          "additionalProperties": false
        }
        """;
}

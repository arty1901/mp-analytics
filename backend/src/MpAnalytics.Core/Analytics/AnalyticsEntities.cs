using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Ai;

namespace MpAnalytics.Core.Analytics;

internal static class AnalyticsEntityValues
{
    public const int MaxExternalIdLength = 128;
    public const int MaxProductExternalIdLength = 64;
    public const int MaxVendorCodeLength = 128;
    public const int MaxTitleLength = 512;
    public const int MaxCategoryLength = 256;
    public const int MaxQueryLength = 256;
    public const int MaxOrderNumberLength = 64;
    public const int MaxOperationDescriptionLength = 512;
    public const int MaxSupplyNumberLength = 64;
    public const int MaxWarehouseLength = 256;
    public const int MaxCompetitorLength = 128;

    public static string Required(string? value, int maxLength, string fallback)
    {
        var normalized = Optional(value, maxLength);
        return normalized ?? fallback;
    }

    public static string? Optional(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }

    public static int NonNegative(int value) => Math.Max(0, value);

    public static decimal Money(decimal value)
        => Math.Max(0m, decimal.Round(Math.Abs(value), 2, MidpointRounding.AwayFromZero));

    public static string? SanitizedText(string? value)
    {
        var sanitized = ReviewTextSanitizer.Sanitize(value);
        return sanitized.Length == 0 ? null : sanitized;
    }
}

public sealed class FunnelDaily
{
    private FunnelDaily()
    {
        ProductExternalId = string.Empty;
    }

    private FunnelDaily(
        Guid id,
        Guid accountId,
        Marketplace marketplace,
        DateOnly statDate,
        Guid? productId,
        string productExternalId,
        string? vendorCode,
        string? title,
        string? category,
        int views,
        int addToCart,
        int orders,
        int buyouts,
        DateTimeOffset updatedAt)
    {
        Id = id;
        AccountId = accountId;
        Marketplace = marketplace;
        StatDate = statDate;
        ProductId = productId;
        ProductExternalId = productExternalId;
        VendorCode = vendorCode;
        Title = title;
        Category = category;
        Views = views;
        AddToCart = addToCart;
        Orders = orders;
        Buyouts = buyouts;
        UpdatedAt = updatedAt;
    }

    public Guid Id { get; private set; }

    public Guid AccountId { get; private set; }

    public Marketplace Marketplace { get; private set; }

    public DateOnly StatDate { get; private set; }

    public Guid? ProductId { get; private set; }

    public string ProductExternalId { get; private set; }

    public string? VendorCode { get; private set; }

    public string? Title { get; private set; }

    public string? Category { get; private set; }

    public int Views { get; private set; }

    public int AddToCart { get; private set; }

    public int Orders { get; private set; }

    public int Buyouts { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static FunnelDaily Create(
        Guid accountId,
        Marketplace marketplace,
        DateOnly statDate,
        Guid? productId,
        string? productExternalId,
        string? vendorCode,
        string? title,
        string? category,
        int views,
        int addToCart,
        int orders,
        int buyouts,
        DateTimeOffset now)
        => new(
            Guid.CreateVersion7(),
            accountId,
            marketplace,
            statDate,
            productId,
            AnalyticsEntityValues.Required(
                productExternalId,
                AnalyticsEntityValues.MaxProductExternalIdLength,
                "-"),
            AnalyticsEntityValues.Optional(vendorCode, AnalyticsEntityValues.MaxVendorCodeLength),
            AnalyticsEntityValues.Optional(title, AnalyticsEntityValues.MaxTitleLength),
            AnalyticsEntityValues.Optional(category, AnalyticsEntityValues.MaxCategoryLength),
            AnalyticsEntityValues.NonNegative(views),
            AnalyticsEntityValues.NonNegative(addToCart),
            AnalyticsEntityValues.NonNegative(orders),
            AnalyticsEntityValues.NonNegative(buyouts),
            now);

    public void Update(
        Guid? productId,
        string? vendorCode,
        string? title,
        string? category,
        int views,
        int addToCart,
        int orders,
        int buyouts,
        DateTimeOffset now)
    {
        ProductId = productId ?? ProductId;
        VendorCode = AnalyticsEntityValues.Optional(vendorCode, AnalyticsEntityValues.MaxVendorCodeLength) ?? VendorCode;
        Title = AnalyticsEntityValues.Optional(title, AnalyticsEntityValues.MaxTitleLength) ?? Title;
        Category = AnalyticsEntityValues.Optional(category, AnalyticsEntityValues.MaxCategoryLength) ?? Category;
        Views = AnalyticsEntityValues.NonNegative(views);
        AddToCart = AnalyticsEntityValues.NonNegative(addToCart);
        Orders = AnalyticsEntityValues.NonNegative(orders);
        Buyouts = AnalyticsEntityValues.NonNegative(buyouts);
        UpdatedAt = now;
    }
}

public sealed class CustomerReview
{
    private CustomerReview()
    {
        ExternalId = string.Empty;
        ProductExternalId = string.Empty;
    }

    private CustomerReview(
        Guid id,
        Guid accountId,
        Marketplace marketplace,
        string externalId,
        Guid? productId,
        string productExternalId,
        string? vendorCode,
        string? title,
        string? category,
        int rating,
        string? text,
        DateTimeOffset createdAt,
        DateTimeOffset? respondedAt,
        DateTimeOffset updatedAt)
    {
        Id = id;
        AccountId = accountId;
        Marketplace = marketplace;
        ExternalId = externalId;
        ProductId = productId;
        ProductExternalId = productExternalId;
        VendorCode = vendorCode;
        Title = title;
        Category = category;
        Rating = rating;
        Text = text;
        CreatedAt = createdAt;
        RespondedAt = respondedAt;
        UpdatedAt = updatedAt;
    }

    public Guid Id { get; private set; }

    public Guid AccountId { get; private set; }

    public Marketplace Marketplace { get; private set; }

    public string ExternalId { get; private set; }

    public Guid? ProductId { get; private set; }

    public string ProductExternalId { get; private set; }

    public string? VendorCode { get; private set; }

    public string? Title { get; private set; }

    public string? Category { get; private set; }

    public int Rating { get; private set; }

    public string? Text { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? RespondedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static CustomerReview Create(
        Guid accountId,
        Marketplace marketplace,
        string externalId,
        Guid? productId,
        string? productExternalId,
        string? vendorCode,
        string? title,
        string? category,
        int rating,
        string? text,
        DateTimeOffset createdAt,
        DateTimeOffset? respondedAt,
        DateTimeOffset now)
        => new(
            Guid.CreateVersion7(),
            accountId,
            marketplace,
            AnalyticsEntityValues.Required(
                externalId,
                AnalyticsEntityValues.MaxExternalIdLength,
                "-"),
            productId,
            AnalyticsEntityValues.Required(
                productExternalId,
                AnalyticsEntityValues.MaxProductExternalIdLength,
                "-"),
            AnalyticsEntityValues.Optional(vendorCode, AnalyticsEntityValues.MaxVendorCodeLength),
            AnalyticsEntityValues.Optional(title, AnalyticsEntityValues.MaxTitleLength),
            AnalyticsEntityValues.Optional(category, AnalyticsEntityValues.MaxCategoryLength),
            Math.Clamp(rating, 1, 5),
            AnalyticsEntityValues.SanitizedText(text),
            createdAt,
            respondedAt,
            now);

    public void Update(
        Guid? productId,
        string? vendorCode,
        string? title,
        string? category,
        int rating,
        string? text,
        DateTimeOffset createdAt,
        DateTimeOffset? respondedAt,
        DateTimeOffset now)
    {
        ProductId = productId ?? ProductId;
        VendorCode = AnalyticsEntityValues.Optional(vendorCode, AnalyticsEntityValues.MaxVendorCodeLength) ?? VendorCode;
        Title = AnalyticsEntityValues.Optional(title, AnalyticsEntityValues.MaxTitleLength) ?? Title;
        Category = AnalyticsEntityValues.Optional(category, AnalyticsEntityValues.MaxCategoryLength) ?? Category;
        Rating = Math.Clamp(rating, 1, 5);
        Text = AnalyticsEntityValues.SanitizedText(text);
        CreatedAt = createdAt;
        RespondedAt = respondedAt;
        UpdatedAt = now;
    }
}

public sealed class CustomerQuestion
{
    private CustomerQuestion()
    {
        ExternalId = string.Empty;
        ProductExternalId = string.Empty;
    }

    private CustomerQuestion(
        Guid id,
        Guid accountId,
        Marketplace marketplace,
        string externalId,
        Guid? productId,
        string productExternalId,
        string? vendorCode,
        string? title,
        string? category,
        string? text,
        DateTimeOffset createdAt,
        DateTimeOffset? answeredAt,
        DateTimeOffset updatedAt)
    {
        Id = id;
        AccountId = accountId;
        Marketplace = marketplace;
        ExternalId = externalId;
        ProductId = productId;
        ProductExternalId = productExternalId;
        VendorCode = vendorCode;
        Title = title;
        Category = category;
        Text = text;
        CreatedAt = createdAt;
        AnsweredAt = answeredAt;
        UpdatedAt = updatedAt;
    }

    public Guid Id { get; private set; }

    public Guid AccountId { get; private set; }

    public Marketplace Marketplace { get; private set; }

    public string ExternalId { get; private set; }

    public Guid? ProductId { get; private set; }

    public string ProductExternalId { get; private set; }

    public string? VendorCode { get; private set; }

    public string? Title { get; private set; }

    public string? Category { get; private set; }

    public string? Text { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? AnsweredAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static CustomerQuestion Create(
        Guid accountId,
        Marketplace marketplace,
        string externalId,
        Guid? productId,
        string? productExternalId,
        string? vendorCode,
        string? title,
        string? category,
        string? text,
        DateTimeOffset createdAt,
        DateTimeOffset? answeredAt,
        DateTimeOffset now)
        => new(
            Guid.CreateVersion7(),
            accountId,
            marketplace,
            AnalyticsEntityValues.Required(
                externalId,
                AnalyticsEntityValues.MaxExternalIdLength,
                "-"),
            productId,
            AnalyticsEntityValues.Required(
                productExternalId,
                AnalyticsEntityValues.MaxProductExternalIdLength,
                "-"),
            AnalyticsEntityValues.Optional(vendorCode, AnalyticsEntityValues.MaxVendorCodeLength),
            AnalyticsEntityValues.Optional(title, AnalyticsEntityValues.MaxTitleLength),
            AnalyticsEntityValues.Optional(category, AnalyticsEntityValues.MaxCategoryLength),
            AnalyticsEntityValues.SanitizedText(text),
            createdAt,
            answeredAt,
            now);

    public void Update(
        Guid? productId,
        string? vendorCode,
        string? title,
        string? category,
        string? text,
        DateTimeOffset createdAt,
        DateTimeOffset? answeredAt,
        DateTimeOffset now)
    {
        ProductId = productId ?? ProductId;
        VendorCode = AnalyticsEntityValues.Optional(vendorCode, AnalyticsEntityValues.MaxVendorCodeLength) ?? VendorCode;
        Title = AnalyticsEntityValues.Optional(title, AnalyticsEntityValues.MaxTitleLength) ?? Title;
        Category = AnalyticsEntityValues.Optional(category, AnalyticsEntityValues.MaxCategoryLength) ?? Category;
        Text = AnalyticsEntityValues.SanitizedText(text);
        CreatedAt = createdAt;
        AnsweredAt = answeredAt;
        UpdatedAt = now;
    }
}

public sealed class SearchQueryDaily
{
    private SearchQueryDaily()
    {
        QueryText = string.Empty;
        ProductExternalId = string.Empty;
    }

    private SearchQueryDaily(
        Guid id,
        Guid accountId,
        Marketplace marketplace,
        DateOnly statDate,
        string queryText,
        Guid? productId,
        string productExternalId,
        string? vendorCode,
        string? title,
        string? category,
        int? position,
        int impressions,
        int clicks,
        int orders,
        decimal revenue,
        DateTimeOffset updatedAt)
    {
        Id = id;
        AccountId = accountId;
        Marketplace = marketplace;
        StatDate = statDate;
        QueryText = queryText;
        ProductId = productId;
        ProductExternalId = productExternalId;
        VendorCode = vendorCode;
        Title = title;
        Category = category;
        Position = position;
        Impressions = impressions;
        Clicks = clicks;
        Orders = orders;
        Revenue = revenue;
        UpdatedAt = updatedAt;
    }

    public Guid Id { get; private set; }

    public Guid AccountId { get; private set; }

    public Marketplace Marketplace { get; private set; }

    public DateOnly StatDate { get; private set; }

    public string QueryText { get; private set; }

    public Guid? ProductId { get; private set; }

    public string ProductExternalId { get; private set; }

    public string? VendorCode { get; private set; }

    public string? Title { get; private set; }

    public string? Category { get; private set; }

    public int? Position { get; private set; }

    public int Impressions { get; private set; }

    public int Clicks { get; private set; }

    public int Orders { get; private set; }

    public decimal Revenue { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static SearchQueryDaily Create(
        Guid accountId,
        Marketplace marketplace,
        DateOnly statDate,
        string? queryText,
        Guid? productId,
        string? productExternalId,
        string? vendorCode,
        string? title,
        string? category,
        int? position,
        int impressions,
        int clicks,
        int orders,
        decimal revenue,
        DateTimeOffset now)
        => new(
            Guid.CreateVersion7(),
            accountId,
            marketplace,
            statDate,
            AnalyticsEntityValues.Required(queryText, AnalyticsEntityValues.MaxQueryLength, "-"),
            productId,
            AnalyticsEntityValues.Required(
                productExternalId,
                AnalyticsEntityValues.MaxProductExternalIdLength,
                "-"),
            AnalyticsEntityValues.Optional(vendorCode, AnalyticsEntityValues.MaxVendorCodeLength),
            AnalyticsEntityValues.Optional(title, AnalyticsEntityValues.MaxTitleLength),
            AnalyticsEntityValues.Optional(category, AnalyticsEntityValues.MaxCategoryLength),
            position is > 0 ? position : null,
            AnalyticsEntityValues.NonNegative(impressions),
            AnalyticsEntityValues.NonNegative(clicks),
            AnalyticsEntityValues.NonNegative(orders),
            AnalyticsEntityValues.Money(revenue),
            now);

    public void Update(
        Guid? productId,
        string? vendorCode,
        string? title,
        string? category,
        int? position,
        int impressions,
        int clicks,
        int orders,
        decimal revenue,
        DateTimeOffset now)
    {
        ProductId = productId ?? ProductId;
        VendorCode = AnalyticsEntityValues.Optional(vendorCode, AnalyticsEntityValues.MaxVendorCodeLength) ?? VendorCode;
        Title = AnalyticsEntityValues.Optional(title, AnalyticsEntityValues.MaxTitleLength) ?? Title;
        Category = AnalyticsEntityValues.Optional(category, AnalyticsEntityValues.MaxCategoryLength) ?? Category;
        Position = position is > 0 ? position : null;
        Impressions = AnalyticsEntityValues.NonNegative(impressions);
        Clicks = AnalyticsEntityValues.NonNegative(clicks);
        Orders = AnalyticsEntityValues.NonNegative(orders);
        Revenue = AnalyticsEntityValues.Money(revenue);
        UpdatedAt = now;
    }
}

public sealed class FinanceOperation
{
    private FinanceOperation()
    {
        ExternalId = string.Empty;
        OperationType = FinanceOperationTypes.Other;
    }

    private FinanceOperation(
        Guid id,
        Guid accountId,
        Marketplace marketplace,
        string externalId,
        DateTimeOffset operationDate,
        string operationType,
        string? orderNumber,
        Guid? productId,
        string? productExternalId,
        string? vendorCode,
        string? title,
        string? category,
        decimal amount,
        string? description,
        DateTimeOffset updatedAt)
    {
        Id = id;
        AccountId = accountId;
        Marketplace = marketplace;
        ExternalId = externalId;
        OperationDate = operationDate;
        OperationType = operationType;
        OrderNumber = orderNumber;
        ProductId = productId;
        ProductExternalId = productExternalId;
        VendorCode = vendorCode;
        Title = title;
        Category = category;
        Amount = amount;
        Description = description;
        UpdatedAt = updatedAt;
    }

    public Guid Id { get; private set; }

    public Guid AccountId { get; private set; }

    public Marketplace Marketplace { get; private set; }

    public string ExternalId { get; private set; }

    public DateTimeOffset OperationDate { get; private set; }

    public string OperationType { get; private set; }

    public string? OrderNumber { get; private set; }

    public Guid? ProductId { get; private set; }

    public string? ProductExternalId { get; private set; }

    public string? VendorCode { get; private set; }

    public string? Title { get; private set; }

    public string? Category { get; private set; }

    public decimal Amount { get; private set; }

    public string? Description { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static FinanceOperation Create(
        Guid accountId,
        Marketplace marketplace,
        string externalId,
        DateTimeOffset operationDate,
        string? operationType,
        string? orderNumber,
        Guid? productId,
        string? productExternalId,
        string? vendorCode,
        string? title,
        string? category,
        decimal amount,
        string? description,
        DateTimeOffset now)
        => new(
            Guid.CreateVersion7(),
            accountId,
            marketplace,
            AnalyticsEntityValues.Required(
                externalId,
                AnalyticsEntityValues.MaxExternalIdLength,
                "-"),
            operationDate,
            FinanceOperationTypes.Normalize(operationType),
            AnalyticsEntityValues.Optional(orderNumber, AnalyticsEntityValues.MaxOrderNumberLength),
            productId,
            AnalyticsEntityValues.Optional(
                productExternalId,
                AnalyticsEntityValues.MaxProductExternalIdLength),
            AnalyticsEntityValues.Optional(vendorCode, AnalyticsEntityValues.MaxVendorCodeLength),
            AnalyticsEntityValues.Optional(title, AnalyticsEntityValues.MaxTitleLength),
            AnalyticsEntityValues.Optional(category, AnalyticsEntityValues.MaxCategoryLength),
            AnalyticsEntityValues.Money(amount),
            AnalyticsEntityValues.Optional(
                description,
                AnalyticsEntityValues.MaxOperationDescriptionLength),
            now);

    public void Update(
        DateTimeOffset operationDate,
        string? operationType,
        string? orderNumber,
        Guid? productId,
        string? productExternalId,
        string? vendorCode,
        string? title,
        string? category,
        decimal amount,
        string? description,
        DateTimeOffset now)
    {
        OperationDate = operationDate;
        OperationType = FinanceOperationTypes.Normalize(operationType);
        OrderNumber = AnalyticsEntityValues.Optional(orderNumber, AnalyticsEntityValues.MaxOrderNumberLength);
        ProductId = productId ?? ProductId;
        ProductExternalId = AnalyticsEntityValues.Optional(
            productExternalId,
            AnalyticsEntityValues.MaxProductExternalIdLength) ?? ProductExternalId;
        VendorCode = AnalyticsEntityValues.Optional(vendorCode, AnalyticsEntityValues.MaxVendorCodeLength) ?? VendorCode;
        Title = AnalyticsEntityValues.Optional(title, AnalyticsEntityValues.MaxTitleLength) ?? Title;
        Category = AnalyticsEntityValues.Optional(category, AnalyticsEntityValues.MaxCategoryLength) ?? Category;
        Amount = AnalyticsEntityValues.Money(amount);
        Description = AnalyticsEntityValues.Optional(
            description,
            AnalyticsEntityValues.MaxOperationDescriptionLength);
        UpdatedAt = now;
    }
}

public sealed class Supply
{
    private Supply()
    {
        ExternalId = string.Empty;
        Number = string.Empty;
        Status = SupplyStatuses.Planned;
    }

    private Supply(
        Guid id,
        Guid accountId,
        Marketplace marketplace,
        string externalId,
        string number,
        string status,
        string? warehouseName,
        DateTimeOffset plannedAt,
        DateTimeOffset? shippedAt,
        DateTimeOffset? acceptedAt,
        int plannedUnits,
        int acceptedUnits,
        int rejectedUnits,
        DateTimeOffset updatedAt)
    {
        Id = id;
        AccountId = accountId;
        Marketplace = marketplace;
        ExternalId = externalId;
        Number = number;
        Status = status;
        WarehouseName = warehouseName;
        PlannedAt = plannedAt;
        ShippedAt = shippedAt;
        AcceptedAt = acceptedAt;
        PlannedUnits = plannedUnits;
        AcceptedUnits = acceptedUnits;
        RejectedUnits = rejectedUnits;
        UpdatedAt = updatedAt;
    }

    public Guid Id { get; private set; }

    public Guid AccountId { get; private set; }

    public Marketplace Marketplace { get; private set; }

    public string ExternalId { get; private set; }

    public string Number { get; private set; }

    public string Status { get; private set; }

    public string? WarehouseName { get; private set; }

    public DateTimeOffset PlannedAt { get; private set; }

    public DateTimeOffset? ShippedAt { get; private set; }

    public DateTimeOffset? AcceptedAt { get; private set; }

    public int PlannedUnits { get; private set; }

    public int AcceptedUnits { get; private set; }

    public int RejectedUnits { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Supply Create(
        Guid accountId,
        Marketplace marketplace,
        string externalId,
        string? number,
        string? status,
        string? warehouseName,
        DateTimeOffset plannedAt,
        DateTimeOffset? shippedAt,
        DateTimeOffset? acceptedAt,
        int plannedUnits,
        int acceptedUnits,
        int rejectedUnits,
        DateTimeOffset now)
        => new(
            Guid.CreateVersion7(),
            accountId,
            marketplace,
            AnalyticsEntityValues.Required(
                externalId,
                AnalyticsEntityValues.MaxExternalIdLength,
                "-"),
            AnalyticsEntityValues.Required(
                number,
                AnalyticsEntityValues.MaxSupplyNumberLength,
                externalId ?? "-"),
            SupplyStatuses.Normalize(status),
            AnalyticsEntityValues.Optional(warehouseName, AnalyticsEntityValues.MaxWarehouseLength),
            plannedAt,
            shippedAt,
            acceptedAt,
            AnalyticsEntityValues.NonNegative(plannedUnits),
            AnalyticsEntityValues.NonNegative(acceptedUnits),
            AnalyticsEntityValues.NonNegative(rejectedUnits),
            now);

    public void Update(
        string? number,
        string? status,
        string? warehouseName,
        DateTimeOffset plannedAt,
        DateTimeOffset? shippedAt,
        DateTimeOffset? acceptedAt,
        int plannedUnits,
        int acceptedUnits,
        int rejectedUnits,
        DateTimeOffset now)
    {
        Number = AnalyticsEntityValues.Optional(number, AnalyticsEntityValues.MaxSupplyNumberLength) ?? Number;
        Status = SupplyStatuses.Normalize(status);
        WarehouseName = AnalyticsEntityValues.Optional(warehouseName, AnalyticsEntityValues.MaxWarehouseLength);
        PlannedAt = plannedAt;
        ShippedAt = shippedAt;
        AcceptedAt = acceptedAt;
        PlannedUnits = AnalyticsEntityValues.NonNegative(plannedUnits);
        AcceptedUnits = AnalyticsEntityValues.NonNegative(acceptedUnits);
        RejectedUnits = AnalyticsEntityValues.NonNegative(rejectedUnits);
        UpdatedAt = now;
    }
}

public sealed class CompetitorPrice
{
    private CompetitorPrice()
    {
        ProductExternalId = string.Empty;
        CompetitorName = string.Empty;
    }

    private CompetitorPrice(
        Guid id,
        Guid accountId,
        Marketplace marketplace,
        DateOnly observedDate,
        Guid? productId,
        string productExternalId,
        string? vendorCode,
        string? title,
        string? category,
        string competitorName,
        decimal ownPrice,
        decimal competitorPrice,
        DateTimeOffset updatedAt)
    {
        Id = id;
        AccountId = accountId;
        Marketplace = marketplace;
        ObservedDate = observedDate;
        ProductId = productId;
        ProductExternalId = productExternalId;
        VendorCode = vendorCode;
        Title = title;
        Category = category;
        CompetitorName = competitorName;
        OwnPrice = ownPrice;
        CompetitorPriceValue = competitorPrice;
        UpdatedAt = updatedAt;
    }

    public Guid Id { get; private set; }

    public Guid AccountId { get; private set; }

    public Marketplace Marketplace { get; private set; }

    public DateOnly ObservedDate { get; private set; }

    public Guid? ProductId { get; private set; }

    public string ProductExternalId { get; private set; }

    public string? VendorCode { get; private set; }

    public string? Title { get; private set; }

    public string? Category { get; private set; }

    public string CompetitorName { get; private set; }

    public decimal OwnPrice { get; private set; }

    public decimal CompetitorPriceValue { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static CompetitorPrice Create(
        Guid accountId,
        Marketplace marketplace,
        DateOnly observedDate,
        Guid? productId,
        string? productExternalId,
        string? vendorCode,
        string? title,
        string? category,
        string? competitorName,
        decimal ownPrice,
        decimal competitorPrice,
        DateTimeOffset now)
        => new(
            Guid.CreateVersion7(),
            accountId,
            marketplace,
            observedDate,
            productId,
            AnalyticsEntityValues.Required(
                productExternalId,
                AnalyticsEntityValues.MaxProductExternalIdLength,
                "-"),
            AnalyticsEntityValues.Optional(vendorCode, AnalyticsEntityValues.MaxVendorCodeLength),
            AnalyticsEntityValues.Optional(title, AnalyticsEntityValues.MaxTitleLength),
            AnalyticsEntityValues.Optional(category, AnalyticsEntityValues.MaxCategoryLength),
            AnalyticsEntityValues.Required(
                competitorName,
                AnalyticsEntityValues.MaxCompetitorLength,
                "Конкурент"),
            AnalyticsEntityValues.Money(ownPrice),
            AnalyticsEntityValues.Money(competitorPrice),
            now);

    public void Update(
        Guid? productId,
        string? vendorCode,
        string? title,
        string? category,
        decimal ownPrice,
        decimal competitorPrice,
        DateTimeOffset now)
    {
        ProductId = productId ?? ProductId;
        VendorCode = AnalyticsEntityValues.Optional(vendorCode, AnalyticsEntityValues.MaxVendorCodeLength) ?? VendorCode;
        Title = AnalyticsEntityValues.Optional(title, AnalyticsEntityValues.MaxTitleLength) ?? Title;
        Category = AnalyticsEntityValues.Optional(category, AnalyticsEntityValues.MaxCategoryLength) ?? Category;
        OwnPrice = AnalyticsEntityValues.Money(ownPrice);
        CompetitorPriceValue = AnalyticsEntityValues.Money(competitorPrice);
        UpdatedAt = now;
    }
}

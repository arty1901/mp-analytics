namespace MpAnalytics.Core.Costs;

public sealed class CostHistory
{
    public const int MaxSkuLength = 128;
    public const decimal MaxAmount = 9_999_999_999_999_999.99m;

    private CostHistory()
    {
        Sku = string.Empty;
    }

    private CostHistory(
        Guid id,
        string sku,
        decimal cost,
        decimal packagingCost,
        decimal otherCosts,
        DateOnly effectiveFrom,
        string? note,
        Guid? createdBy,
        DateTimeOffset createdAt)
    {
        Id = id;
        Sku = sku;
        Cost = cost;
        PackagingCost = packagingCost;
        OtherCosts = otherCosts;
        EffectiveFrom = effectiveFrom;
        Note = note;
        CreatedBy = createdBy;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    public Guid WorkspaceId { get; private set; }

    public string Sku { get; private set; }

    public decimal Cost { get; private set; }

    public decimal PackagingCost { get; private set; }

    public decimal OtherCosts { get; private set; }

    public DateOnly EffectiveFrom { get; private set; }

    public string? Note { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? UpdatedAt { get; private set; }

    public decimal TotalUnitCost => Cost + PackagingCost + OtherCosts;

    public static string? NormalizeSku(string? sku)
    {
        if (string.IsNullOrWhiteSpace(sku))
        {
            return null;
        }

        var normalized = sku.Trim().ToUpperInvariant();
        return normalized.Length <= MaxSkuLength ? normalized : null;
    }

    public static bool IsValidAmount(decimal value)
        => value >= 0m && value <= MaxAmount && decimal.Round(value, 2) == value;

    public static CostHistory Create(
        string? sku,
        decimal cost,
        decimal packagingCost,
        decimal otherCosts,
        DateOnly effectiveFrom,
        string? note,
        Guid? createdBy,
        DateTimeOffset now)
    {
        var normalizedSku = NormalizeSku(sku)
            ?? throw new ArgumentException(
                "SKU must be non-empty and at most 128 characters long.",
                nameof(sku));
        EnsureAmount(cost, nameof(cost));
        EnsureAmount(packagingCost, nameof(packagingCost));
        EnsureAmount(otherCosts, nameof(otherCosts));

        return new CostHistory(
            Guid.CreateVersion7(),
            normalizedSku,
            cost,
            packagingCost,
            otherCosts,
            effectiveFrom,
            NormalizeNote(note),
            NormalizeActor(createdBy),
            now);
    }

    public void Update(
        decimal cost,
        decimal packagingCost,
        decimal otherCosts,
        string? note,
        DateTimeOffset now)
    {
        EnsureAmount(cost, nameof(cost));
        EnsureAmount(packagingCost, nameof(packagingCost));
        EnsureAmount(otherCosts, nameof(otherCosts));

        Cost = cost;
        PackagingCost = packagingCost;
        OtherCosts = otherCosts;
        Note = NormalizeNote(note);
        UpdatedAt = now;
    }

    private static void EnsureAmount(decimal value, string parameterName)
    {
        if (!IsValidAmount(value))
        {
            throw new ArgumentOutOfRangeException(
                parameterName,
                value,
                "Amount must be non-negative with at most 2 decimal places.");
        }
    }

    private static string? NormalizeNote(string? note)
        => string.IsNullOrWhiteSpace(note) ? null : note.Trim();

    private static Guid? NormalizeActor(Guid? actorUserId)
        => actorUserId is { } actor && actor != Guid.Empty ? actor : null;
}

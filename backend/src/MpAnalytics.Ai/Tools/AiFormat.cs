using System.Globalization;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Bot;

namespace MpAnalytics.Ai.Tools;

internal static class AiFormat
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public static string Money(decimal value) => SummaryTextFormatter.FormatMoney(value);

    public static string SignedMoney(decimal value)
        => value > 0m ? "+" + Money(value) : Money(value);

    public static string Count(int value)
        => value.ToString("N0", Invariant).Replace(",", " ", StringComparison.Ordinal);

    public static string SignedCount(int value)
        => value > 0 ? "+" + Count(value) : Count(value);

    public static string Number(decimal? value)
        => value is null
            ? "н/д"
            : value.Value.ToString("0.00", Invariant).Replace(".", ",", StringComparison.Ordinal);

    public static string SignedNumber(decimal? value)
    {
        if (value is null)
        {
            return "н/д";
        }

        var formatted = Number(value);
        return value.Value > 0m ? "+" + formatted : formatted;
    }

    public static string Percent(decimal? value)
        => value is null ? "н/д" : Number(value) + "%";

    public static string SignedPercent(decimal? value)
        => value is null ? "н/д" : SignedNumber(value) + "%";

    public static string SignedPp(decimal? value)
        => value is null ? "н/д" : SignedNumber(value) + " п.п.";

    public static string Date(DateOnly value) => value.ToString("dd.MM.yyyy", Invariant);

    public static string Period(DateOnly from, DateOnly to) => $"{Date(from)} – {Date(to)}";

    public static string MarketplaceLabel(Marketplace? marketplace)
        => marketplace switch
        {
            Marketplace.Wb => "WB",
            Marketplace.Ozon => "Ozon",
            null => "все маркетплейсы",
            _ => "неизвестный маркетплейс",
        };

    public static string MarketplaceShort(Marketplace marketplace)
        => marketplace == Marketplace.Wb ? "WB" : "Ozon";

    public static string SkuLabel(string? vendorCode, string? title, Guid productId)
    {
        var vendor = string.IsNullOrWhiteSpace(vendorCode) ? null : vendorCode.Trim();
        var name = string.IsNullOrWhiteSpace(title) ? null : title.Trim();
        if (vendor is not null && name is not null)
        {
            return $"{vendor} — {name}";
        }

        return vendor ?? name ?? productId.ToString();
    }

    public static decimal? ChangePercent(decimal current, decimal previous)
        => previous == 0m
            ? null
            : decimal.Round(
                (current - previous) / Math.Abs(previous) * 100m,
                2,
                MidpointRounding.AwayFromZero);

    public static decimal? PpDelta(decimal? current, decimal? previous)
        => current is { } currentValue && previous is { } previousValue
            ? currentValue - previousValue
            : null;

    public static IReadOnlyDictionary<string, string> Row(params (string Key, string Value)[] cells)
    {
        var row = new Dictionary<string, string>(cells.Length, StringComparer.Ordinal);
        foreach (var (key, value) in cells)
        {
            row[key] = value;
        }

        return row;
    }
}

using System.Globalization;
using System.Text;
using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Metrics;

namespace MpAnalytics.Core.Bot;

public static class SummaryTextFormatter
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public static string Format(SummaryMetricsResult summary)
    {
        ArgumentNullException.ThrowIfNull(summary);

        var current = summary.Current;
        var previous = summary.Previous;
        var builder = new StringBuilder();
        builder.Append("Сводка за ")
            .Append(FormatDate(summary.From))
            .Append(" – ")
            .Append(FormatDate(summary.To))
            .AppendLine();
        builder.Append("GMV заказанный: ")
            .Append(FormatMoney(current.GmvOrdered))
            .AppendLine();
        builder.Append("GMV выкупленный: ")
            .Append(FormatMoney(current.GmvBought));
        if (previous.GmvBought > 0m)
        {
            var change = decimal.Round(
                (current.GmvBought - previous.GmvBought) / previous.GmvBought * 100m,
                1,
                MidpointRounding.AwayFromZero);
            var sign = change >= 0m ? "+" : string.Empty;
            builder.Append(" (")
                .Append(sign)
                .Append(change.ToString("0.0", Invariant).Replace(".", ",", StringComparison.Ordinal))
                .Append("% к прошлому периоду)");
        }

        builder.AppendLine();
        builder.Append("Заказы: ")
            .Append(current.Orders)
            .Append(" · Выкупы: ")
            .Append(current.Buyouts)
            .Append(" · Отмены: ")
            .Append(current.Cancellations)
            .Append(" · Возвраты: ")
            .Append(current.Returns)
            .AppendLine();
        builder.Append("Средний чек: ")
            .Append(FormatMoney(current.AverageCheck))
            .AppendLine();
        builder.Append("COGS: ")
            .Append(FormatMoney(current.Cogs))
            .AppendLine();
        builder.Append("Валовая прибыль: ")
            .Append(FormatMoney(current.GrossProfit))
            .Append(" (маржа ")
            .Append(current.GrossMarginPercent is { } margin ? FormatPercent(margin) : "н/д")
            .AppendLine(")");
        if (current.UnitsWithoutCost > 0)
        {
            builder.Append("Внимание: COGS неполная — ")
                .Append(current.UnitsWithoutCost)
                .Append(" ед. без себестоимости")
                .AppendLine();
        }

        if (summary.ByMarketplace.Count > 0)
        {
            builder.AppendLine();
            foreach (var row in summary.ByMarketplace)
            {
                builder.Append(MarketplaceLabel(row.Marketplace))
                    .Append(": заказано ")
                    .Append(FormatMoney(row.Metrics.GmvOrdered))
                    .Append(", выкуплено ")
                    .Append(FormatMoney(row.Metrics.GmvBought))
                    .Append(", прибыль ")
                    .Append(FormatMoney(row.Metrics.GrossProfit))
                    .AppendLine();
            }
        }

        builder.AppendLine();
        builder.Append(
            "Сводка P&L показывает валовую прибыль (GMV − COGS); комиссии, логистика и unit-экономика — в дашборде «Финансы».");
        return builder.ToString().TrimEnd();
    }

    public static string FormatMoney(decimal value)
    {
        var formatted = value
            .ToString("N2", Invariant)
            .Replace(",", " ", StringComparison.Ordinal)
            .Replace(".", ",", StringComparison.Ordinal);
        return $"{formatted} ₽";
    }

    private static string FormatPercent(decimal value)
        => value.ToString("0.00", Invariant).Replace(".", ",", StringComparison.Ordinal) + "%";

    private static string FormatDate(DateOnly date)
        => date.ToString("dd.MM.yyyy", Invariant);

    private static string MarketplaceLabel(Marketplace marketplace)
        => marketplace switch
        {
            Marketplace.Wb => "WB",
            Marketplace.Ozon => "Ozon",
            _ => throw new InvalidOperationException($"Unknown marketplace '{marketplace}'."),
        };
}

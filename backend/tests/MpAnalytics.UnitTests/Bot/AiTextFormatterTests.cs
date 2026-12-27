using MpAnalytics.Core.Ai;
using MpAnalytics.Core.Bot;

namespace MpAnalytics.UnitTests.Bot;

public sealed class AiTextFormatterTests
{
    [Fact]
    public void Format_WithTable_AppendsPlainTextTable()
    {
        var answer = new AiAnswer(
            "GMV выкупленный 1 500,00 ₽",
            new AiTable(
                "Ключевые KPI",
                [
                    new("metric", "Показатель", AiColumnFormat.Text),
                    new("current", "Значение", AiColumnFormat.Money),
                ],
                [
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["metric"] = "GMV выкупленный",
                        ["current"] = "1 500,00 ₽",
                    },
                    new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["metric"] = "Прибыль",
                        ["current"] = "—",
                    },
                ]),
            ["get_kpi"],
            new AiUsageSummary(new AiTokenUsage(10, 5, 15), 1, 50),
            Cached: false,
            Fallback: false,
            new DateOnly(2026, 12, 22),
            new DateOnly(2026, 12, 28),
            Marketplace: null,
            new DateTimeOffset(2026, 12, 28, 7, 0, 0, TimeSpan.Zero));

        var text = AiTextFormatter.Format(answer);

        Assert.Equal(
            "GMV выкупленный 1 500,00 ₽\n\n"
            + "Ключевые KPI\n"
            + "Показатель | Значение\n"
            + "GMV выкупленный | 1 500,00 ₽\n"
            + "Прибыль | —",
            text);
    }

    [Fact]
    public void Format_WithoutTableOrWithEmptyTable_ReturnsTrimmedAnswerText()
    {
        var withoutTable = Answer("  Ответ ИИ  ", table: null);
        var withEmptyTable = Answer("Ответ ИИ", table: new AiTable(
            "Пустая таблица",
            [new("value", "Значение", AiColumnFormat.Text)],
            []));

        Assert.Equal("Ответ ИИ", AiTextFormatter.Format(withoutTable));
        Assert.Equal("Ответ ИИ", AiTextFormatter.Format(withEmptyTable));
    }

    private static AiAnswer Answer(string text, AiTable? table)
        => new(
            text,
            table,
            ["get_kpi"],
            new AiUsageSummary(new AiTokenUsage(0, 0, 0), 1, 50),
            Cached: false,
            Fallback: true,
            new DateOnly(2026, 12, 22),
            new DateOnly(2026, 12, 28),
            Marketplace: null,
            new DateTimeOffset(2026, 12, 28, 7, 0, 0, TimeSpan.Zero));
}

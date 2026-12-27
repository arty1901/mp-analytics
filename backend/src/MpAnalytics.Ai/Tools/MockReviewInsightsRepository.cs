using MpAnalytics.Core.Accounts;
using MpAnalytics.Core.Ai;
using MpAnalytics.Core.Metrics;

namespace MpAnalytics.Ai.Tools;

internal sealed class MockReviewInsightsRepository(TimeProvider timeProvider) : IReviewInsightsRepository
{
    private const int ReviewCount = 30;

    private static readonly (string VendorCode, string Title, Marketplace Marketplace)[] Products =
    [
        ("WB-1001", "Куртка зимняя", Marketplace.Wb),
        ("WB-1002", "Термокружка 450 мл", Marketplace.Wb),
        ("WB-1003", "Наушники беспроводные", Marketplace.Wb),
        ("OZ-2001", "Коврик для йоги", Marketplace.Ozon),
        ("OZ-2002", "Органайзер для кухни", Marketplace.Ozon),
    ];

    private static readonly int[] Ratings =
    [
        5, 5, 4, 5, 4,
        3, 5, 2, 4, 5,
        1, 4, 5, 5, 4,
        3, 2, 5, 4, 5,
        4, 1, 5, 3, 5,
        4, 2, 5, 4, 5,
    ];

    private static readonly string[] Texts =
    [
        "Отличная куртка, размер совпадает. Поддержка: seller@example.test",
        "Термокружка держит тепло весь день, упаковка целая.",
        "Звук хороший, но зарядка могла быть быстрее.",
        "Коврик не скользит, приятный материал.",
        "Удобный органайзер, доставка вовремя.",
        "Куртка нормальная, но молния заедает.",
        "Повторный заказ. Вопросы: +7 (999) 000-00-02",
        "Один наушник перестал работать через неделю.",
        "Толщина как заявлено, запаха нет.",
        "Отличное качество, всё поместилось.",
        "Пришла с дефектом, вернул. Фото: https://example.test/claim",
        "Крышка плотная, но немного тяжеловата.",
        "Отличный звук, быстрая доставка.",
        "Занимаюсь дома — всё устраивает.",
        "Хороший органайзер, но полки низкие.",
        "Цвет чуть темнее, чем на фото.",
        "Кружка пришла с царапиной. Пишите @demo_shop",
        "Батарея держит долго, довольна.",
        "Хороший коврик за свои деньги.",
        "Всё аккуратно упаковано, спасибо.",
        "Тёплая, но рукава длинноваты.",
        "Протекает крышка, разочарована.",
        "Кейс удобный, звук чистый.",
        "Коврик тоньше, чем ожидала.",
        "Очень удобно для кухни.",
        "Качество хорошее, доставка быстрая.",
        "Скол на дне, упаковка была мятой.",
        "Отличные наушники, рекомендую.",
        "Приятный цвет, легко мыть.",
        "Собрала без инструкции, всё понятно. Тел. 8 999 000 00 03",
    ];

    public Task<IReadOnlyList<ReviewInsightItem>> GetAsync(
        ReviewInsightsQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        cancellationToken.ThrowIfCancellationRequested();

        var today = MoscowTime.Today(timeProvider.GetUtcNow());
        var items = new List<ReviewInsightItem>(ReviewCount);
        for (var index = 0; index < ReviewCount; index++)
        {
            var product = Products[index % Products.Length];
            var day = today.AddDays(-(index % ReviewCount));
            var createdAt = MoscowTime.DayStartUtc(day)
                .AddHours(9 + (index % 10))
                .AddMinutes(index * 7 % 60);
            items.Add(new ReviewInsightItem(
                new Guid($"00000000-0000-0000-0000-{10_000 + index:D12}"),
                createdAt,
                product.Marketplace,
                product.VendorCode,
                product.Title,
                Ratings[index % Ratings.Length],
                Texts[index % Texts.Length]));
        }

        return Task.FromResult<IReadOnlyList<ReviewInsightItem>>(items);
    }
}

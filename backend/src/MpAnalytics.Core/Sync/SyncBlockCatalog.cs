using MpAnalytics.Core.Accounts;

namespace MpAnalytics.Core.Sync;

public static class SyncRequirementKinds
{
    public const string SellerKey = "seller_key";
    public const string PerformanceKey = "performance_key";
    public const string Subscription = "subscription";
    public const string WbTokenScope = "wb_token_scope";
}

public static class SyncRestrictionKinds
{
    public const string Access = "access";
    public const string Period = "period";
    public const string RateLimit = "rate_limit";
    public const string DailyLimit = "daily_limit";
    public const string PageLimit = "page_limit";
    public const string BatchLimit = "batch_limit";
    public const string Retention = "retention";
    public const string PaginationLimit = "pagination_limit";
    public const string Availability = "availability";
}

public sealed record SyncBlockRequirement(string Kind, string Title, string Description);

public sealed record SyncBlockRestriction(string Kind, string Title, string Description);

public sealed record SyncBlockDefinition(
    Marketplace Marketplace,
    string Key,
    string Section,
    string Title,
    bool UsesOrdersWindow,
    IReadOnlyList<SyncBlockRequirement> Requirements,
    IReadOnlyList<SyncBlockRestriction> Restrictions);

public static class SyncBlockCatalog
{
    private static readonly SyncBlockDefinition[] WbBlocks =
    [
        Block(
            Marketplace.Wb,
            "cards",
            "Работа с товарами",
            "Карточки товаров",
            requirements: [WbScope("Контент")],
            restrictions:
            [
                Period("Глубина синхронизации: 30 дней (Sync:InitialBackfillDays)."),
                PageLimit("До 100 карточек на страницу; пагинация по курсору."),
                Rate("Лимит запросов: 100 запросов/мин (Контент)."),
            ]),
        Block(
            Marketplace.Wb,
            "prices",
            "Работа с товарами",
            "Цены и скидки",
            requirements: [WbScope("Цены и скидки")],
            restrictions:
            [
                Period("Глубина синхронизации: 30 дней (Sync:InitialBackfillDays)."),
                PageLimit("До 1000 товаров на страницу; пагинация по offset."),
                Rate("Лимит запросов: 60 запросов/мин (Цены и скидки)."),
            ]),
        Block(
            Marketplace.Wb,
            "ads",
            "Маркетинг и продвижение",
            "Кампании и статистика",
            requirements: [WbScope("Продвижение")],
            restrictions:
            [
                Period("Период статистики — 30 дней (Sync:InitialBackfillDays)."),
                BatchLimit("fullstats: до 50 ID кампаний в одном запросе."),
                Period("fullstats: период одного запроса — не более 31 дня."),
                Rate("Лимит запросов: 3 запроса/мин."),
            ]),
        Block(
            Marketplace.Wb,
            "funnel",
            "Аналитика и данные",
            "Воронка продаж",
            requirements: [WbScope("Аналитика")],
            restrictions:
            [
                Period("Сводка по товарам: до 365 дней, синхронизация — 30 дней."),
                Period("Дневная история: не более последних 7 дней; более старые дни в API недоступны."),
                BatchLimit("История запрашивается батчами до 20 nmId."),
                Rate("Лимит запросов: 3 запроса/мин."),
            ]),
        Block(
            Marketplace.Wb,
            "reviews",
            "Общение с покупателями",
            "Отзывы",
            requirements: [WbScope("Вопросы и отзывы")],
            restrictions:
            [
                Period("Глубина синхронизации: 30 дней (Sync:InitialBackfillDays)."),
                PageLimit("До 5000 отзывов в одном ответе; выгружаются отвеченные и неотвеченные."),
                Availability("При 401/403 блок пропускается с предупреждением в результате запуска."),
                Rate("Лимит запросов: 60 запросов/мин (Вопросы и отзывы)."),
            ]),
        Block(
            Marketplace.Wb,
            "questions",
            "Общение с покупателями",
            "Вопросы",
            requirements: [WbScope("Вопросы и отзывы")],
            restrictions:
            [
                Period("Глубина синхронизации: 30 дней (Sync:InitialBackfillDays)."),
                PageLimit("До 10 000 вопросов в одном ответе (take + skip ≤ 10 000)."),
                Availability("При 401/403 блок пропускается с предупреждением в результате запуска."),
                Rate("Лимит запросов: 60 запросов/мин (Вопросы и отзывы)."),
            ]),
        Block(
            Marketplace.Wb,
            "search",
            "Аналитика и данные",
            "Поисковые запросы по вашим товарам",
            requirements: [WbScope("Аналитика")],
            restrictions:
            [
                Period("Глубина синхронизации: 30 дней (Sync:InitialBackfillDays)."),
                PageLimit("Топ запросов по товару: limit до 30 (до 100 на тарифах Джема)."),
                BatchLimit("Товары запрашиваются батчами до 50 nmId."),
                Rate("Лимит запросов: 3 запроса/мин."),
            ]),
        Block(
            Marketplace.Wb,
            "finance",
            "Документы и бухгалтерия",
            "Финансовые отчёты",
            requirements: [WbScope("Финансы")],
            restrictions:
            [
                Period("Глубина синхронизации: 30 дней (Sync:InitialBackfillDays)."),
                PageLimit("Детальный отчёт: до 100 000 строк на страницу; пагинация по rrdId."),
                Rate("Лимит запросов: 1 запрос/мин."),
            ]),
        Block(
            Marketplace.Wb,
            "supplies",
            "Поставки FBW",
            "Информация о поставках",
            requirements: [WbScope("Поставки")],
            restrictions:
            [
                Period("Глубина синхронизации: 30 дней (Sync:InitialBackfillDays)."),
                PageLimit("Список поставок: до 1000 на страницу; детали запрашиваются по каждой поставке."),
                Rate("Лимит запросов: 30 запросов/мин."),
            ]),
        Block(
            Marketplace.Wb,
            "stocks",
            "История остатков",
            "Остатки на складах WB",
            requirements: [WbScope("Аналитика")],
            restrictions:
            [
                PageLimit("До 250 000 строк на страницу; пагинация по offset."),
                Rate("Лимит запросов: 1 запрос/мин."),
            ]),
        Block(
            Marketplace.Wb,
            "orders",
            "Основные отчёты",
            "Заказы",
            usesOrdersWindow: true,
            requirements: [WbScope("Статистика")],
            restrictions:
            [
                Period("Глубина синхронизации: 30 дней, далее инкрементально с перекрытием 10 минут."),
                PageLimit("Не более 80 000 строк за один ответ; клиент продолжает запросы по lastChangeDate."),
                Retention("Информация о заказе хранится 90 дней с момента оформления."),
                Rate("Лимит запросов: 1 запрос/мин."),
            ]),
        Block(
            Marketplace.Wb,
            "sales",
            "Основные отчёты",
            "Продажи",
            usesOrdersWindow: true,
            requirements: [WbScope("Статистика")],
            restrictions:
            [
                Period("Глубина синхронизации: 30 дней, далее инкрементально с перекрытием 10 минут."),
                PageLimit("Не более 80 000 строк за один ответ; клиент продолжает запросы по lastChangeDate."),
                Retention("Информация о продаже хранится 90 дней с момента оформления."),
                Period("Некоторые суммы могут обновляться асинхронно в течение 24 часов."),
                Rate("Лимит запросов: 1 запрос/мин."),
            ]),
    ];

    private static readonly SyncBlockDefinition[] OzonBlocks =
    [
        Block(
            Marketplace.Ozon,
            "products",
            "Загрузка и обновление товаров",
            "Товары",
            requirements: [OzonSellerKey()],
            restrictions:
            [
                Period30(),
                PageLimit("Список товаров: до 1000 товаров на странице; пагинация по last_id."),
                BatchLimit("Информация о товарах: до 1000 идентификаторов в одном запросе."),
                Rate("Лимит запросов: 60 запросов/мин на список и 60 запросов/мин на информацию."),
            ]),
        Block(
            Marketplace.Ozon,
            "prices",
            "Цены и остатки товаров",
            "Цены",
            requirements: [OzonSellerKey()],
            restrictions:
            [
                Period30(),
                PageLimit("До 1000 товаров на страницу; пагинация по cursor."),
                Availability("История изменения цен в API недоступна — только текущие значения."),
                Rate("Лимит запросов: 60 запросов/мин."),
            ]),
        Block(
            Marketplace.Ozon,
            "ads",
            "Performance API",
            "Кампании и статистика",
            requirements: [OzonPerformanceKey()],
            restrictions:
            [
                Period30(),
                Access("Используется отдельный хост api-performance.ozon.ru и отдельный ключ Performance API."),
                Availability("Без ключа Performance API блок недоступен и не может быть выбран."),
                Rate("Лимит запросов: 60 запросов/мин."),
            ]),
        Block(
            Marketplace.Ozon,
            "funnel",
            "Premium-методы",
            "Данные аналитики",
            requirements: [OzonSellerKey()],
            restrictions:
            [
                Period30(),
                DailyLimit("Без подписки Premium Plus: данные за последние 3 месяца, ограничения по группировкам и метрикам и не более 50 запросов в сутки."),
                Rate("Метод можно использовать не более 1 раза в минуту."),
                PaginationLimit("Пагинация limit/offset: до 100 страниц по 1000 строк; при достижении потолка будет предупреждение."),
                Availability("Premium Plus или Premium Pro снимает ограничения по периоду и количеству запросов."),
            ]),
        Block(
            Marketplace.Ozon,
            "reviews",
            "Работа с отзывами",
            "Отзывы",
            requirements:
            [
                OzonSellerKey(),
                Subscription(
                    "Подписка «Управление отзывами» или Premium Pro",
                    "Seller API-метод; без подписки Ozon вернёт 403, блок будет пропущен с предупреждением."),
            ],
            restrictions:
            [
                Period30(),
                PageLimit("До 100 отзывов на страницу; пагинация по last_id."),
                Availability("При 403 блок пропускается с предупреждением в результате запуска."),
                Rate("Лимит запросов: 60 запросов/мин."),
            ]),
        Block(
            Marketplace.Ozon,
            "questions",
            "Работа с вопросами и ответами",
            "Вопросы",
            requirements:
            [
                OzonSellerKey(),
                Subscription(
                    "Подписка Premium Plus",
                    "Seller API-метод; без подписки Ozon вернёт 403, блок будет пропущен с предупреждением."),
            ],
            restrictions:
            [
                Period30(),
                PageLimit("До 100 вопросов на страницу; пагинация по last_id."),
                Availability("При 403 блок пропускается с предупреждением в результате запуска."),
                Rate("Лимит запросов: 60 запросов/мин."),
            ]),
        Block(
            Marketplace.Ozon,
            "search",
            "Premium-методы",
            "Популярные поисковые запросы",
            requirements:
            [
                OzonSellerKey(),
                Subscription(
                    "Подписка Premium Pro",
                    "Seller API-метод; без подписки Ozon вернёт 403, блок будет пропущен с предупреждением."),
            ],
            restrictions:
            [
                Period30(),
                PageLimit("До 50 запросов на страницу; пагинация по offset до 1000."),
                PaginationLimit("При достижении offset 1000 оставшиеся данные не запрашиваются; будет предупреждение о возможной неполноте."),
                Availability("При 403 блок пропускается с предупреждением в результате запуска."),
                Rate("Лимит запросов: 60 запросов/мин."),
            ]),
        Block(
            Marketplace.Ozon,
            "finance",
            "Прочие методы",
            "Начисления",
            requirements: [OzonSellerKey()],
            restrictions:
            [
                Period30(),
                PageLimit("Начисления запрашиваются по дням; пагинация по last_id."),
                Availability("Методы находятся в статусе Beta."),
                Rate("Лимит запросов: 60 запросов/мин."),
            ]),
        Block(
            Marketplace.Ozon,
            "supplies",
            "Доставка FBO",
            "Заявки на поставку",
            requirements: [OzonSellerKey()],
            restrictions:
            [
                Period30(),
                Rate("Не более 1800 запросов в час (клиентский лимит 30 запросов/мин с запасом)."),
                PageLimit("Список заявок: до 100 на страницу; детали запрашиваются батчами до 50 ID."),
            ]),
        Block(
            Marketplace.Ozon,
            "competitor_prices",
            "Цены и остатки товаров",
            "Цены конкурентов",
            requirements: [OzonSellerKey()],
            restrictions:
            [
                Period30(),
                Access("Используется тот же метод /v5/product/info/prices (price_indexes), что и для цен."),
                PageLimit("До 1000 товаров на страницу; пагинация по cursor."),
                Rate("Лимит запросов: 60 запросов/мин."),
            ]),
        Block(
            Marketplace.Ozon,
            "stocks",
            "Цены и остатки товаров",
            "Остатки",
            requirements: [OzonSellerKey()],
            restrictions:
            [
                Period30(),
                PageLimit("До 1000 товаров на страницу; пагинация по cursor."),
                Rate("Лимит запросов: 60 запросов/мин."),
            ]),
        Block(
            Marketplace.Ozon,
            "fbo_postings",
            "Доставка FBO",
            "Отправления",
            usesOrdersWindow: true,
            requirements: [OzonSellerKey()],
            restrictions:
            [
                Period("Период запроса — не более одного года; синхронизация идёт окном 30 дней с перекрытием 10 минут."),
                PageLimit("До 100 отправлений на страницу; пагинация по cursor."),
                Availability("Если период больше года, Ozon вернёт ошибку PERIOD_IS_TOO_LONG."),
                Rate("Лимит запросов: 120 запросов/мин."),
            ]),
        Block(
            Marketplace.Ozon,
            "fbs_postings",
            "Обработка заказов FBS и rFBS",
            "Отправления",
            usesOrdersWindow: true,
            requirements: [OzonSellerKey()],
            restrictions:
            [
                Period("Период запроса — не более одного года; синхронизация идёт окном 30 дней с перекрытием 10 минут."),
                PageLimit("До 100 отправлений на страницу; пагинация по cursor."),
                Availability("Если период больше года, Ozon вернёт ошибку PERIOD_TOO_LONG."),
                Rate("Лимит запросов: 120 запросов/мин."),
            ]),
    ];

    public static IReadOnlyList<SyncBlockDefinition> All { get; } = [.. WbBlocks, .. OzonBlocks];

    public static IReadOnlyList<SyncBlockDefinition> For(Marketplace marketplace)
        => marketplace switch
        {
            Marketplace.Wb => WbBlocks,
            Marketplace.Ozon => OzonBlocks,
            _ => throw new InvalidOperationException($"Unknown marketplace '{marketplace}'."),
        };

    public static IReadOnlyList<string> OrdersStocksBlocks(Marketplace marketplace)
        => For(marketplace)
            .Where(block => block.Key == "stocks" || block.UsesOrdersWindow)
            .Select(block => block.Key)
            .ToArray();

    public static bool TryGet(
        Marketplace marketplace,
        string? key,
        out SyncBlockDefinition definition)
    {
        var normalized = key?.Trim();
        if (!string.IsNullOrEmpty(normalized))
        {
            foreach (var block in For(marketplace))
            {
                if (string.Equals(block.Key, normalized, StringComparison.OrdinalIgnoreCase))
                {
                    definition = block;
                    return true;
                }
            }
        }

        definition = null!;
        return false;
    }

    public static bool TryNormalize(
        Marketplace marketplace,
        IEnumerable<string>? keys,
        out IReadOnlyList<string> normalized,
        out IReadOnlyList<string> invalid)
    {
        var requested = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var invalidKeys = new List<string>();
        foreach (var raw in keys ?? [])
        {
            var candidate = raw?.Trim();
            if (string.IsNullOrEmpty(candidate))
            {
                continue;
            }

            if (TryGet(marketplace, candidate, out var definition))
            {
                requested.Add(definition.Key);
            }
            else
            {
                invalidKeys.Add(candidate);
            }
        }

        normalized = For(marketplace)
            .Where(block => requested.Contains(block.Key))
            .Select(block => block.Key)
            .ToArray();
        invalid = invalidKeys;
        return invalidKeys.Count == 0;
    }

    public static bool RequiresPerformanceKey(SyncBlockDefinition definition)
        => definition.Requirements.Any(requirement =>
            requirement.Kind == SyncRequirementKinds.PerformanceKey);

    public static DateTimeOffset? GetFreshness(
        DataFreshness freshness,
        Marketplace marketplace,
        string key)
        => (marketplace, key) switch
        {
            (Marketplace.Wb, "cards") or (Marketplace.Ozon, "products") => freshness.ProductsUpdatedAt,
            (Marketplace.Wb, "prices") or (Marketplace.Ozon, "prices") => freshness.PricesCapturedAt,
            (Marketplace.Wb, "stocks") or (Marketplace.Ozon, "stocks") => freshness.StocksCapturedAt,
            (Marketplace.Wb, "orders") => freshness.OrdersSyncedAt,
            (Marketplace.Wb, "sales") => freshness.SalesSyncedAt,
            (Marketplace.Ozon, "fbo_postings") or (Marketplace.Ozon, "fbs_postings") =>
                Latest(freshness.OrdersSyncedAt, freshness.SalesSyncedAt),
            (Marketplace.Wb, "ads") or (Marketplace.Ozon, "ads") => freshness.AdsSyncedAt,
            (Marketplace.Wb, "funnel") or (Marketplace.Ozon, "funnel") => freshness.FunnelSyncedAt,
            (Marketplace.Wb, "reviews") or (Marketplace.Ozon, "reviews") => freshness.ReviewsSyncedAt,
            (Marketplace.Wb, "questions") or (Marketplace.Ozon, "questions") => freshness.QuestionsSyncedAt,
            (Marketplace.Wb, "search") or (Marketplace.Ozon, "search") => freshness.SearchQueriesSyncedAt,
            (Marketplace.Wb, "finance") or (Marketplace.Ozon, "finance") => freshness.FinanceSyncedAt,
            (Marketplace.Wb, "supplies") or (Marketplace.Ozon, "supplies") => freshness.SuppliesSyncedAt,
            (Marketplace.Ozon, "competitor_prices") => freshness.CompetitorPricesSyncedAt,
            _ => null,
        };

    private static DateTimeOffset? Latest(DateTimeOffset? left, DateTimeOffset? right)
        => left is null ? right : right is null ? left : left > right ? left : right;

    private static SyncBlockDefinition Block(
        Marketplace marketplace,
        string key,
        string section,
        string title,
        SyncBlockRequirement[] requirements,
        SyncBlockRestriction[] restrictions,
        bool usesOrdersWindow = false)
        => new(marketplace, key, section, title, usesOrdersWindow, requirements, restrictions);

    private static SyncBlockRequirement WbScope(string scope)
        => new(
            SyncRequirementKinds.WbTokenScope,
            $"Категория токена WB: «{scope}»",
            "Токен Wildberries должен иметь доступ к этой категории; иначе метод вернёт 401/403.");

    private static SyncBlockRequirement OzonSellerKey()
        => new(
            SyncRequirementKinds.SellerKey,
            "Ключ Seller API Ozon",
            "Нужны Client-Id и Api-Key базового ключа Seller API.");

    private static SyncBlockRequirement OzonPerformanceKey()
        => new(
            SyncRequirementKinds.PerformanceKey,
            "Ключ Performance API Ozon",
            "Нужен отдельный Api-Key Performance API; Client-Id продавца передаётся вместе с ним.");

    private static SyncBlockRequirement Subscription(string title, string description)
        => new(SyncRequirementKinds.Subscription, title, description);

    private static SyncBlockRestriction Period(string description)
        => new(SyncRestrictionKinds.Period, "Период", description);

    private static SyncBlockRestriction Period30()
        => Period("Глубина синхронизации: 30 дней (Sync:InitialBackfillDays).");

    private static SyncBlockRestriction Rate(string description)
        => new(SyncRestrictionKinds.RateLimit, "Лимит запросов", description);

    private static SyncBlockRestriction DailyLimit(string description)
        => new(SyncRestrictionKinds.DailyLimit, "Суточный лимит", description);

    private static SyncBlockRestriction PageLimit(string description)
        => new(SyncRestrictionKinds.PageLimit, "Размер страницы", description);

    private static SyncBlockRestriction BatchLimit(string description)
        => new(SyncRestrictionKinds.BatchLimit, "Размер батча", description);

    private static SyncBlockRestriction Retention(string description)
        => new(SyncRestrictionKinds.Retention, "Срок хранения", description);

    private static SyncBlockRestriction PaginationLimit(string description)
        => new(SyncRestrictionKinds.PaginationLimit, "Ограничение пагинации", description);

    private static SyncBlockRestriction Availability(string description)
        => new(SyncRestrictionKinds.Availability, "Доступность", description);

    private static SyncBlockRestriction Access(string description)
        => new(SyncRestrictionKinds.Access, "Доступ", description);
}

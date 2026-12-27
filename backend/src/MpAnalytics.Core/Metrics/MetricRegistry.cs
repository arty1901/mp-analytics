namespace MpAnalytics.Core.Metrics;

public static class MetricRegistry
{
    private const string UnavailableNote =
        "нет данных: финансы и реклама маркетплейсов не синхронизированы";

    private const string PeriodGranularity = "день, маркетплейс, SKU, категория, период";

    public static IReadOnlyList<MetricDefinition> All { get; } =
    [
        new(
            "gmv_ordered",
            "GMV заказанный",
            "Σ order_items.finished_price по ordered_at в периоде",
            "orders, order_items",
            PeriodGranularity,
            true,
            null),
        new(
            "gmv_bought",
            "GMV выкупленный",
            "Σ sales.finished_price по sold_at в периоде (сторно отрицательные — нетто)",
            "sales",
            PeriodGranularity,
            true,
            null),
        new(
            "orders",
            "Заказы",
            "число уникальных номеров заказов с позициями в периоде",
            "orders, order_items",
            PeriodGranularity,
            true,
            null),
        new(
            "buyouts",
            "Выкупы",
            "число строк продаж без сторно",
            "sales",
            PeriodGranularity,
            true,
            null),
        new(
            "cancellations",
            "Отмены",
            "число отменённых позиций заказов",
            "order_items",
            PeriodGranularity,
            true,
            null),
        new(
            "returns",
            "Возвраты",
            "число сторно-строк продаж",
            "sales",
            PeriodGranularity,
            true,
            null),
        new(
            "units_ordered",
            "Заказано, ед.",
            "Σ order_items.quantity",
            "order_items",
            PeriodGranularity,
            true,
            null),
        new(
            "units_bought",
            "Выкуплено, ед.",
            "Σ sales.quantity (сторно отрицательные — нетто)",
            "sales",
            PeriodGranularity,
            true,
            null),
        new(
            "average_check",
            "Средний чек",
            "gmv_ordered / orders",
            "расчёт",
            "маркетплейс, SKU, категория, период",
            true,
            null),
        new(
            "cogs",
            "COGS",
            "Σ cost_history.total_unit_cost × sales.quantity по дате продажи МСК",
            "sales, cost_history",
            PeriodGranularity,
            true,
            null),
        new(
            "gross_profit",
            "Валовая прибыль",
            "gmv_bought − cogs (до комиссии, логистики, рекламы и прочих удержаний)",
            "расчёт",
            PeriodGranularity,
            true,
            null),
        new(
            "gross_margin_percent",
            "Маржинальность, %",
            "gross_profit / gmv_bought × 100",
            "расчёт",
            PeriodGranularity,
            true,
            null),
        new(
            "units_without_cost",
            "Единиц без себестоимости",
            "Σ sales.quantity не-сторно строк без версии cost_history на дату продажи",
            "sales, cost_history",
            PeriodGranularity,
            true,
            null),
        new("commission", "Комиссия МП", "Σ комиссий из финансовых отчётов WB/Ozon", "финансы МП", "период", false, UnavailableNote),
        new("logistics", "Логистика", "Σ логистики и обработки из финансовых отчётов", "финансы МП", "период", false, UnavailableNote),
        new("storage", "Хранение", "Σ хранения из финансовых отчётов", "финансы МП", "период", false, UnavailableNote),
        new("acquiring", "Эквайринг", "Σ эквайринга из финансовых отчётов", "финансы МП", "период", false, UnavailableNote),
        new("ads", "Реклама", "Σ расходов на рекламу (WB Adv / Ozon Performance)", "реклама МП", "период", false, UnavailableNote),
        new("drr", "ДРР, %", "ads / gmv_bought × 100", "расчёт", "период", false, UnavailableNote),
        new("roas", "ROAS", "атрибутированная выручка / ads", "расчёт", "период", false, UnavailableNote),
        new("net_revenue", "Net revenue", "gmv_bought − commission − logistics − storage − acquiring − удержания/штрафы", "расчёт", "период", false, UnavailableNote),
        new("contribution_margin", "Contribution margin", "net_revenue − ads − cogs", "расчёт", "период", false, UnavailableNote),
    ];

    public static IReadOnlyList<MetricDefinition> Unavailable { get; } =
        All.Where(metric => !metric.Available).ToList();
}

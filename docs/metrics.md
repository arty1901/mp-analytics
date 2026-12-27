# Реестр метрик

Реестр фиксирует детерминированные определения метрик (FR-7.1). Числа считает
только слой метрик (`MpAnalytics.Core.Metrics`); LLM и UI их не пересчитывают.
Код реестра — `MetricRegistry` (`GET /api/v1/metrics`).

## Периоды и валюта

- Период задаётся включительными датами `from`/`to` в МСК (UTC+3); день
  заказа/продажи определяется переводом UTC-времени (`ordered_at`, `sold_at`)
  в МСК.
- По умолчанию — последние 30 дней включая сегодняшний день МСК; максимум —
  366 дней. Предыдущий период для сравнения — столько же дней непосредственно
  перед `from`.
- Валюта — RUB, деньги округляются до 2 знаков (`AwayFromZero`), проценты — до
  2 знаков. Даты в отображении — `дд.мм.гггг`.

## Доступные метрики P&L (спринт 3)

| Код | Название | Формула | Источник | Гранулярность |
|---|---|---|---|---|
| `gmv_ordered` | GMV заказанный | Σ `order_items.finished_price` по `ordered_at` в периоде | `orders`, `order_items` | день, маркетплейс, SKU, категория, период |
| `gmv_bought` | GMV выкупленный | Σ `sales.finished_price` по `sold_at` в периоде; сторно-строки WB отрицательные и уменьшают сумму (нетто) | `sales` | день, маркетплейс, SKU, категория, период |
| `orders` | Заказы | число уникальных номеров заказов (`orders.external_id`) с позициями в периоде | `orders`, `order_items` | день, маркетплейс, SKU, категория, период |
| `buyouts` | Выкупы | число строк продаж с `is_storno = false` | `sales` | день, маркетплейс, SKU, категория, период |
| `cancellations` | Отмены | число отменённых позиций заказов (`order_items.is_canceled`) | `order_items` | день, маркетплейс, SKU, категория, период |
| `returns` | Возвраты | число сторно-строк продаж (`sales.is_storno`) | `sales` | день, маркетплейс, SKU, категория, период |
| `units_ordered` | Заказано, ед. | Σ `order_items.quantity` | `order_items` | день, маркетплейс, SKU, категория, период |
| `units_bought` | Выкуплено, ед. | Σ `sales.quantity` (сторно отрицательные — нетто) | `sales` | день, маркетплейс, SKU, категория, период |
| `average_check` | Средний чек | `gmv_ordered / orders` (0 при отсутствии заказов) | расчёт | маркетплейс, SKU, категория, период |
| `cogs` | COGS | Σ `total_unit_cost × sales.quantity` по дате продажи МСК | `sales`, `cost_history` | день, маркетплейс, SKU, категория, период |
| `gross_profit` | Валовая прибыль | `gmv_bought − cogs` (до комиссии, логистики, рекламы и прочих удержаний) | расчёт | день, маркетплейс, SKU, категория, период |
| `gross_margin_percent` | Маржинальность, % | `gross_profit / gmv_bought × 100`, `null` при `gmv_bought <= 0` | расчёт | день, маркетплейс, SKU, категория, период |
| `units_without_cost` | Единиц без себестоимости | Σ `sales.quantity` не-сторно строк, для которых нет версии `cost_history` на дату продажи | `sales`, `cost_history` | день, маркетплейс, SKU, категория, период |

### Правила COGS

- SKU строки продажи нормализуется: trim + upper (`CostHistory.NormalizeSku`).
- Применяется версия `cost_history` с максимальной `effective_from <= дата
  продажи (МСК)`; `total_unit_cost = cost + packaging_cost + other_costs`.
- Сторно-строка WB имеет отрицательное `quantity` и уменьшает COGS и
  выкупленную выручку (по версии себестоимости на дату возврата).
- Если версии себестоимости нет, единица учитывается в `units_without_cost`,
  `cogs_complete = units_without_cost == 0`; COGS и валовая прибыль считаются
  только по известным SKU и показываются с пометкой неполноты.

## Финансовые метрики (спринт 7)

После синхронизации `finance_operations` метрики `commission`, `logistics`,
`storage`, `acquiring`, `net_revenue`, `contribution_margin` доступны в
реестре (`available = true`) с примечанием «дашборд „Финансы“ и
юнит-экономика». Сводка P&L намеренно остаётся валовой
(`gross_profit = gmv_bought − cogs`), а удержания, сверка и contribution
margin доступны в дашборде «Финансы» (формулы — ниже). Рекламные метрики
`ads`, `drr`, `roas` стали доступными ещё в спринте 5: источник
`ad_stats_daily` синхронизируется из WB Adv / Ozon Performance.

## Метрики дашбордов (спринт 5)

### Ассортимент: ABC, XYZ, новинки и dead stock

Период — МСК (включительно), `gmv_bought` и `units_bought` — нетто по
`sales` за период, COGS — по версии `cost_history` на дату продажи МСК.
`gross_profit = gmv_bought − cogs`; `units_without_cost` и
`cogs_complete = units_without_cost == 0` считаются так же, как в сводке.

- **ABC по выручке**: SKU сортируются по `gmv_bought > 0` по убыванию;
  класс определяется по накопленной доле выручки **до** добавления SKU:
  `A` при доле `< AbcThresholdA` (по умолчанию 80%), `B` при
  `< AbcThresholdB` (95%), иначе `C`. Первый положительный SKU всегда `A`;
  SKU с `gmv_bought <= 0` — `C`.
- **ABC по прибыли**: то же по `gross_profit > 0` (пороги те же).
- **XYZ**: по дневным нетто-продажам единиц (`sales.quantity`) за каждый
  календарный день периода, включая нулевые дни. `mean = Σ / days`; при
  `mean <= 0` класс `Z`, `cv = null`. Иначе
  `cv = sqrt(Σ(x − mean)² / days) / mean × 100` (популяционное СКО), `X` при
  `cv <= XyzThresholdX` (10%), `Y` при `cv <= XyzThresholdY` (25%), иначе
  `Z`.
- **Новинка** (`is_new`): дата `products.created_at` в МСК попадает в
  выбранный период.
- **Dead stock**: последний остаток SKU на конец периода `> 0` и нетто
  выкуплено единиц за период `<= 0`.
- `gmv_share_percent = gmv_bought / Σ gmv_bought × 100` при `Σ > 0`, иначе
  `null`; `gross_profit_share_percent` — аналогично по прибыли.
- Пороги настраиваются `Metrics:Assortment:AbcThresholdA/B` и
  `Metrics:Assortment:XyzThresholdX/Y`; валидируется
  `0 < A < B <= 100` и `0 < X < Y`.

### Стоки и OOS

- **Наблюдение дня** `(product, warehouse)` — последний по `captured_at`
  снимок `stocks_snapshot` за календарный день МСК; более ранние снимки дня
  отбрасываются.
- `current_stock` — сумма последних снимков по складам на конец периода
  (`captured_at < начало следующего дня после to`); склад без снимков не
  учитывается. `stock_known = false`, если снимков нет ни по одному складу.
- `oos_days` SKU — число наблюдаемых дней периода, в которых сумма остатков
  по выбранным складам `<= 0`; дни без наблюдений не считаются OOS.
  `observed_days` — число наблюдаемых дней; для склада метрики аналогичны.
- `avg_daily_sales = max(0, нетто-выкуплено единиц за период) / число дней
  периода`.
- `days_of_cover = current_stock / avg_daily_sales` при `avg_daily_sales > 0`,
  иначе `null` (при нулевом остатке и положительных продажах — `0`).
- `turnover_days = средний наблюдаемый остаток SKU за период /
  avg_daily_sales` при наличии наблюдений и `avg_daily_sales > 0`, иначе
  `null`.
- `lost_sales_units = oos_days × avg_daily_sales`;
  `lost_sales_estimate = lost_sales_units × (gmv_bought / выкуплено единиц)`
  при наличии продаж, иначе `0`.
- `stock_value = Σ current_stock × total_unit_cost` на дату `to`; единицы без
  версии себестоимости учитываются в `stock_units_without_cost`.
- Фильтр `warehouse` сужает остатки, OOS, оборачиваемость и разбивку по
  складам; продажи для средних остаются по SKU в выбранном
  маркетплейсе/категории/SKU.
- В дневном ряду `observed = false` и `null`-точки означают отсутствие
  наблюдений в этот день; это не OOS.

### Реклама

Источник — `ad_stats_daily`: день МСК, маркетплейс, кампания, опционально SKU
(`product_id`/`product_external_id`), `impressions`, `clicks`, `spend`,
`attributed_revenue`, `orders`.

- `ctr_percent = clicks / impressions × 100` (`null` при 0 показов).
- `cpc = spend / clicks` (`null` при 0 кликов).
- **ДРР верхнего уровня** (`drr_percent` в `current`/`previous`) =
  `Σ spend / gmv_bought × 100` (`null` при `gmv_bought <= 0`); знаменатель
  берётся по выбранным маркетплейсу/категории/SKU, но без фильтра кампании.
  **ДРР кампании/SKU** в таблицах = `spend / attributed_revenue × 100`
  (`null` при нулевой атрибутированной выручке).
- `roas = attributed_revenue / spend` (`null` при `spend <= 0`) для всех
  уровней.
- Сравнение с предыдущим периодом той же длины — расходы, атрибутированная
  выручка, ДРР, ROAS и `gmv_bought`.
- Строки без привязанного товара участвуют в итогах и таблице кампаний, но
  не в таблице по SKU и исключаются при фильтрах категории/SKU.
- Фильтр кампании не меняет знаменатель верхнеуровневого ДРР; списки
  категорий и кампаний рассчитываются до фильтра кампании/SKU/категории,
  чтобы селекты не схлопывались.

## Реализация и отображение (спринт 3)

- `GET /api/v1/metrics` (Bearer) — реестр с признаком `available`, формулами и
  примечаниями; недоступные метрики возвращаются с `available = false` и не
  вычисляются.
- `GET /api/v1/dashboard/summary?from=&to=&marketplace=` (Bearer) — сводка
  P&L (`current`/`previous`, `byMarketplace`, `series`, `bySku`, `byCategory`,
  `notAvailable`); `POST /api/v1/reports` формирует XLSX по той же сводке.
- `/summary` и `/report` в Telegram-боте, дайджест и недельный отчёт
  используют тот же `SummaryMetricsService` и форматтер текста; бизнес-метрики
  не вычисляются в UI или LLM.
- В Development для демо засеваются mock-версии `cost_history` для 14 SKU
  (`Dev:SeedMockCosts`), чтобы `units_without_cost = 0` и P&L был полным.

## Реализация и отображение (спринт 5)

- API (Bearer): `GET /api/v1/dashboard/assortment`, `/stocks`, `/ads` с
  фильтрами `from`/`to`/`marketplace` и `category`/`sku`
  (для стоков — `warehouse`, для рекламы — `campaign`). Пустые фильтры
  игнорируются, слишком длинные — `400 ProblemDetails`; периоды валидируются
  так же, как в сводке.
- Реестр `GET /api/v1/metrics` включает `abc_class`, `xyz_class`,
  `days_of_cover`, `oos_days`, `lost_sales_estimate`, `turnover_days`, `ctr`,
  `cpc`, `ads`, `drr`, `roas` с формулами и источниками.
- Реклама синхронизируется только при `full`-синхронизации за
  `Sync:InitialBackfillDays`: WB Adv (`advert-api.wildberries.ru`,
  `fullstats`) и Ozon Performance (`performance.ozon.ru`) при заданном
  `PerformanceApiKey`; raw-слои `wb.ads`/`ozon.ads` хранятся 90 дней.
  Отсутствие Performance-ключа и ответы 401/403 пропускают рекламный этап с
  предупреждением, не прерывая остальную синхронизацию. `GET
  /api/v1/sync/status` возвращает счётчик `ads` в `counts` и `adsSyncedAt` в
  `freshness`.
- Историю остатков в mock-режиме наполняют `MockWbClient`/`MockOzonClient`
  (по снимку в конце прошедшего дня, без текущего дня); в live-режиме история
  накапливается обычными синхронизациями остатков.
- XLSX-отчёты: `POST /api/v1/reports` принимает типы
  `summary|assortment|stocks|ads` и фильтры `category|sku|warehouse|campaign`;
  фильтры сохраняются на job'е и применяются `ReportProcessor` к тому же
  сервису метрик.
- Mini App: хаб `/dashboards` и lazy-экраны `/assortment`, `/stocks`, `/ads`
  с общими фильтрами, графиками, drill-down и экспортом XLSX; все метрики
  вычисляются только на backend.

## Метрики дашбордов (спринт 7)

Все шесть дашбордов используют МСК-периоды (включительно, максимум 366 дней)
и сравнение с предыдущим периодом той же длины там, где оно предусмотрено.
Деньги округляются до 2 знаков, проценты — до 2 знаков (`AwayFromZero`).
Фильтры `marketplace`, `category`, `sku` нормализуются и применяются к
выборке; для поставок доступен фильтр `warehouse`.

### Воронка

Источник — `funnel_daily` (день МСК, маркетплейс, товар, просмотры, корзина,
заказы, выкупы). Показатели суммируются по выбранным дням и SKU:

- `view_to_cart_percent = add_to_cart / views × 100`;
- `cart_to_order_percent = orders / add_to_cart × 100`;
- `order_to_buyout_percent = buyouts / orders × 100`;
- `overall_conversion_percent = buyouts / views × 100`.

При нулевом знаменателе процент — `null`. Таблица по SKU сортируется по
убыванию просмотров, затем выкупов, затем артикула; серия — по каждому дню
периода.

### Отзывы и вопросы

Источники — `reviews` и `questions` (даты создания/ответа в UTC, фильтрация
периода по дате МСК; тексты очищаются `ReviewTextSanitizer`).

- `average_rating` — средняя оценка 1–5, `null` без отзывов;
  распределение считается по оценкам 1–5.
- Позитивные — оценка 4–5★, негативные — 1–2★, нейтральные — 3★;
  `positive_percent` и `negative_percent` — доли от числа отзывов.
- `response_rate_percent = отзывы с responded_at / все отзывы × 100`;
  `average_response_hours` — среднее (responded_at − created_at) в часах
  среди отвеченных (отрицательные значения обрезаются до 0).
- `question_answer_rate_percent = вопросы с answered_at / все вопросы × 100`.
- Темы — детерминированные правила по ключевым словам очищенного текста;
  для негативных тем знаменатель — число негативных отзывов, для
  позитивных — позитивных; возвращается до 8 тем с ненулевым count.
- Примеры — до 10 последних отзывов с непустым очищенным текстом.

### Поиск

Источник — `search_query_daily`; знаменатель доли заказов из поиска —
уникальные заказы из `orders`/`order_items` за тот же период и фильтры.

- `ctr_percent = clicks / impressions × 100`;
- `click_to_order_percent = orders / clicks × 100`;
- `order_share_percent = заказы из поисковых строк / все заказы × 100`;
- `average_position` — средневзвешенная позиция по строкам с `position > 0`,
  вес — `max(1, impressions)`, `null` без позиций;
- `unique_queries` — число различных запросов (trim, без учёта регистра);
- топ-запросы — до 20 строк, сортировка по заказам, выручке, кликам и
  тексту запроса; таблица по SKU — по тем же агрегатам.

### Финансы, сверка и юнит-экономика

Источник операций — `finance_operations`; суммы хранятся положительными,
тип операции нормализуется (`sale`, `commission`, `logistics`, `storage`,
`acquiring`, `penalty`, `deduction`, `payout`, `other`). День операции — по
дате МСК; расходы (COGS) и реклама берутся из `sales`, `cost_history` и
`ad_stats_daily` за тот же период.

- `revenue = Σ sale`; удержания — `commission`, `logistics`, `storage`,
  `acquiring`, `penalties` (`penalty`), `deductions` (`deduction`),
  `other_deductions` (`other`); `payouts = Σ payout`;
- `total_deductions = commission + logistics + storage + acquiring + penalties
  + deductions + other_deductions`;
- `net_revenue = revenue − total_deductions`;
- `cogs = Σ total_unit_cost × sales.quantity` по версии `cost_history` на
  дату продажи МСК; `units_without_cost` — не-сторно единицы без версии;
- `ads = Σ ad_stats_daily.spend`; `contribution_margin = net_revenue − cogs
  − ads`; `contribution_margin_percent = contribution_margin / revenue × 100`
  (`null` при `revenue <= 0`);
- `gmv_ordered`, `gmv_bought`, `orders`, `buyouts`, `units_bought` — по тем же
  правилам, что в сводке; в таблице по SKU
  `contribution_per_unit = contribution_margin / units_bought` (`null` при
  нулевых единицах), `sales_revenue = Σ sales.finished_price`.
- **Сверка**: сравниваются `sales_gmv` (выкупленный GMV) и `finance_revenue`
  (сумма операций продаж). Если операций продаж нет — статус `unavailable`,
  `difference = sales_gmv`, `difference_percent = null`. Иначе
  `difference = sales_gmv − finance_revenue`,
  `difference_percent = |difference| / max(|sales_gmv|, |finance_revenue|) × 100`
  и статус `matched`, если `|difference| <= max(1 ₽; |finance_revenue| × 1%)`,
  иначе `mismatch`. `finance_orders_count` — число уникальных номеров заказов
  в операциях продаж (если они заполнены). Сверка считается и для текущего,
  и для предыдущего периода.
- Таблица операций — до 50 последних операций выбранного периода/фильтров,
  серия — по дням (revenue, total_deductions, net_revenue, cogs, ads,
  contribution_margin, operations_count).

### Поставки и приёмка

Источник — `supplies`; период и серия определяются по `planned_at` в МСК.

- `planned_units`, `accepted_units`, `rejected_units` — суммы;
  `discrepancy_units = Σ max(0, planned_units − accepted_units)`;
- `acceptance_rate_percent = accepted_units / planned_units × 100`;
- `on_time_percent = принятые в срок / поставки с accepted_at × 100`, где
  «в срок» — `accepted_at <= planned_at`;
- `average_acceptance_days` — среднее
  `max(0, accepted_at − (shipped_at ?? planned_at))` в днях среди принятых,
  `null` без принятых;
- статусы нормализуются (`planned`, `shipped`, `in_transit`, `accepted`,
  `discrepancy`, `other`) с русскими подписями; разбивка по складам
  (`Не указан` для пустого) и список поставок сортируются по дате плана.

### Цены и конкуренты

Источники — `prices_snapshot` (последний снимок товара в периоде) и
`competitor_prices` (Ozon). Период фильтрует снимки по `captured_at` (МСК),
цены конкурентов — по `observed_date`.

- Для товара берутся последний снимок собственной цены (`final_price`,
  скидка) и записи конкурентов за **последнюю** дату наблюдения в периоде;
  конкуренты дедуплицируются по имени (последняя цена).
- `competitor_min_price`, `competitor_average_price`, `competitor_max_price`,
  `cheapest_competitor_name`, `competitor_count`;
- `price_index_percent = own_price / competitor_average_price × 100` при
  `own_price > 0` и средней цене конкурентов `> 0`, иначе `null`;
- статус: `cheaper` — `own_price < средняя`, `more_expensive` —
  `own_price > средняя`, `equal` — равна, `no_data` — нет цены конкурентов
  (или собственной); итоги `cheaper_count`/`equal_count`/
  `more_expensive_count` считаются по статусам.
- Серия: в день с ценами конкурентов — средние собственная/конкурентная
  цены и число товаров; иначе — средняя собственная цена по последним
  снимкам дня и `null` для конкурентной. Для WB конкуренты недоступны:
  `competitor_data_available = false`, список конкурентов пуст, UI показывает
  пояснение и только собственные цены.

### Условия срабатывания алертов

Окно правила — последние `window_days` дней включая сегодня МСК; сравнение
идёт с предыдущим периодом той же длины. Правило срабатывает при выполнении
условия; после срабатывания действует кулдаун `cooldown_minutes` (0 — без
кулдауна). Отключённые правила и правила в кулдауне пропускаются.

| Тип | Условие |
|---|---|
| `oos` | есть SKU с `oos_days >= threshold` (1..366) в окне |
| `sales_drop` | `previous.units_bought > 0`, падение `(previous − current) / previous × 100 >= threshold` % |
| `revenue_drop` | `previous.gmv_bought > 0`, падение `(previous − current) / previous × 100 >= threshold` % |
| `drr_high` | `drr_percent >= threshold` % (0..1000) |
| `rating_low` | есть отзывы и `average_rating <= threshold` (0..5) |
| `returns_growth` | `previous.returns > 0`, рост `(current − previous) / previous × 100 >= threshold` % |
| `fine` | `penalties + deductions >= threshold` ₽ |
| `sync_failure` | число неуспешных `sync_runs` с начала окна МСК `>= ceil(threshold)` (минимум 1) |
| `price_low` | есть SKU с `own_price > 0` и `own_price < threshold` ₽ |

Событие содержит `type`, `severity` (`critical` для `sync_failure` и `fine`,
иначе `warning`), `title`, `message`, `trigger_value`, `threshold_value`,
`entity_key`, `triggered_at`, `delivered_at`/`delivery_error`.

## Реализация и отображение (спринт 7)

- API (Bearer): `GET /api/v1/dashboard/{funnel,reviews,search,finance,
  supplies,prices}`; фильтры `from`/`to`/`marketplace` плюс `category`/`sku`
  (для поставок — `warehouse`); некорректные даты/период/длинные фильтры —
  `400 ProblemDetails`.
- `GET /api/v1/metrics` теперь возвращает все финансовые метрики с
  `available = true` и примечанием о дашборде «Финансы»; `notAvailable` в
  `GET /api/v1/dashboard/summary` пуст, а UI/бот дают пояснение о переходе в
  «Финансы».
- XLSX-отчёты: `POST /api/v1/reports` принимает типы `summary|assortment|
  stocks|ads|funnel|reviews|search|finance|supplies|prices`; фильтры
  `category|sku|warehouse` применяются к соответствующим дашбордам.
- Mini App: хаб `/dashboards` (9 карточек) и lazy-экраны
  `/dashboards/{funnel,reviews,search,finance,supplies,prices}` с общим
  `app-dashboard-filters`, графиками, KPI, scroll-таблицами, drill-down,
  экспортом XLSX и кнопкой «Спросить ИИ»; `/costs` и секция «Алерты» в
  `/settings`; `start_param` и `BackButton` поддерживают новые маршруты.
- Синхронизация новых источников выполняется полным запуском WB/Ozon;
  счётчики и свежесть отдаются в `GET /api/v1/sync/status`. В Development
  mock-данные покрывают 30 дней, а `Dev:SeedMockAlerts` создаёт три
  демо-правила алертов.
- `POST /api/v1/costs/import` и журнал `cost_imports`: частичный импорт
  валидных строк, ошибки с номером строки, лимиты 2 МиБ и 5000 строк; см.
  ADR 0011.

## Плановые метрики следующих спринтов

Не входят в спринт 7 и появятся вместе с соответствующими источниками данных:
return rate по доставленным (уточнится после синхронизации возвратов Ozon),
юнит-экономика по логистическим тарифам и налогам сверх текущих удержаний,
прогнозирование спроса и сценарное планирование.

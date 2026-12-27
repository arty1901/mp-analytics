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

## Финансовые метрики без данных (спринт 3)

Финансовые отчёты маркетплейсов ещё не синхронизированы (FR-2.2, FR-3.2 —
спринт 7), поэтому следующие метрики в реестре помечены `available = false` с
примечанием «нет данных: финансы маркетплейсов не синхронизированы» и не
вычисляются из предположений:

| Код | Название | Плановая формула |
|---|---|---|
| `commission` | Комиссия МП | Σ комиссий из финансовых отчётов WB/Ozon |
| `logistics` | Логистика | Σ логистики и обработки из финансовых отчётов |
| `storage` | Хранение | Σ хранения из финансовых отчётов |
| `acquiring` | Эквайринг | Σ эквайринга из финансовых отчётов |
| `net_revenue` | Net revenue | `gmv_bought − commission − logistics − storage − acquiring − удержания/штрафы` |
| `contribution_margin` | Contribution margin | `net_revenue − ads − cogs` (упаковка и прочие затраты включены в `total_unit_cost`) |

Рекламные метрики `ads`, `drr`, `roas` в спринте 5 стали доступными: источник
`ad_stats_daily` синхронизируется из WB Adv / Ozon Performance (раздел
«Метрики дашбордов» ниже).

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

## Плановые метрики следующих спринтов

Не входят в спринт 5 и появятся вместе с соответствующими источниками данных:
воронка и конверсии (FR-7.3), рейтинг/тональность отзывов (FR-7.7),
поисковые запросы (FR-7.8), сверка финансов (FR-7.9), return rate по
доставленным (уточнится после синхронизации возвратов Ozon), финансовые
метрики `commission`/`logistics`/`storage`/`acquiring`/`net_revenue`/
`contribution_margin` (после синхронизации финансовых отчётов).

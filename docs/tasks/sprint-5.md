# Sprint 5 Implementation Plan — Дашборды: ассортимент, стоки/OOS, реклама

> **For agentic workers:** REQUIRED SUB-SKILL: use `executing-plans` to
> implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for
> tracking.

**Статус:** выполнен; ветка `feat/sprint-5-dashboards`.

**Goal:** три новых дашборда Mini App с фильтрами и детерминированными
метриками: «Ассортимент» (ABC по выручке и прибыли, XYZ по вариации спроса,
новинки, dead stock, вклад в маржу), «Стоки» (остатки по складам, days of
cover, оборачиваемость, OOS-дни, оценка упущенных продаж) и «Реклама» (расходы,
показы, клики, CTR, CPC, заказы, ДРР, ROAS, разрезы по кампаниям и SKU).
Данные рекламы синхронизируются в `ad_stats_daily`; история остатков
накапливается в `stocks_snapshot`. Все три дашборда доступны через хаб
«Дашборды» в Mini App и выгружаются в XLSX существующим асинхронным
механизмом отчётов.

**Architecture:** `MpAnalytics.Core.Metrics` — чистые калькуляторы и
контракты фактов (`AssortmentMetricsCalculator`, `StocksMetricsCalculator`,
`AdsMetricsCalculator`) + репозитории-абстракции; `Infrastructure` — EF
Core-репозитории с `AsNoTracking`, пакетная загрузка снимков остатков,
`AdStatDaily` и upsert в `SyncUpsertStore`; коннекторы WB/Ozon расширяются
методами рекламной статистики и mock-историей остатков. API — новые
`GET /api/v1/dashboard/{assortment,stocks,ads}` с Bearer, фильтрами и
`ProblemDetails`; отчёты получают типы `assortment`, `stocks`, `ads` и
сохраняют фильтры в `report_jobs`. Mini App — lazy-экраны `dashboards`,
`assortment`, `stocks`, `ads` на signals/OnPush, API-сервис `DashboardsApi`,
расширение `ChartFactory`/`LineChart` для числовых (не денежных) осей и
`null`-точек. Бизнес-метрики считаются только на бэкенде; UI форматирует и
отображает готовые значения.

**Tech Stack:** .NET 10, EF Core 10 + PostgreSQL 17, xUnit, Testcontainers,
WireMock; Angular 22.3, Angular Material 22.3, RxJS 7.8, Chart.js 4.6,
TypeScript 6 strict, Vitest 5 + jsdom, ESLint 10, Prettier 3.

**Spec:** `docs/PLAN.md` (v1.1), FR-7.4–7.6, FR-7.10, FR-8 (дашборды 3–5),
FR-11.2–11.4; ADR 0007, ADR 0008; `docs/metrics.md`.

## Global Constraints

- Деньги — `numeric(18,2)`, округление `AwayFromZero` до 2 знаков; проценты —
  до 2 знаков; даты — МСК (UTC+3), периоды включительные, по умолчанию 30 дней,
  максимум 366 дней, `from <= to`.
- Все метрики (доли, ABC/XYZ, days of cover, CTR/CPC/ДРР/ROAS, упущенные
  продажи) считает `MpAnalytics.Core.Metrics`; Angular не пересчитывает их.
- Все запросы дашбордов — `AsNoTracking`, без N+1 и без загрузки лишних
  снапшотов: для истории остатков берётся последний снимок за день по
  `(product_id, warehouse_name)`, для текущего остатка — последний снимок на
  конец периода.
- Секреты (токены, `Api-Key`, `PerformanceApiKey`) не возвращаются, не
  логируются и не попадают в raw-слой сверх ответа API; raw-ответы рекламы
  сохраняются как раньше с retention 90 дней.
- TDD: сначала падающий тест, затем минимальная реализация; красный тест
  нельзя «забыть». Каждая задача заканчивается зелёными backend build/test/
  format и frontend lint/format/test/build и отдельным коммитом.
- Агент не коммитит и не пушит в `main`; пуш и merge — только по явному
  разрешению человека.

## Определения метрик (фиксируются в docs/metrics.md)

### Ассортимент

- `gmv_bought` и `cogs` по SKU — как в сводке (продажи нетто, COGS по версии
  `cost_history` на дату продажи МСК), `gross_profit = gmv_bought - cogs`.
- **Новинка** — `products.created_at` (дата первого появления в каталоге, МСК)
  попадает в выбранный период.
- **Dead stock** — последний остаток на конец периода > 0 и выкуплено
  (нетто) ≤ 0 за период.
- **ABC по выручке** — сортировка SKU по `gmv_bought > 0` по убыванию; класс
  определяется по накопленной доле до включения SKU: A < 80%, B < 95%,
  иначе C (первый положительный SKU всегда A); SKU с выручкой ≤ 0 — C.
  **ABC по прибыли** — то же по `gross_profit > 0`. Пороги по умолчанию 80/95
  (настраиваются `Metrics:Assortment:AbcThresholdA/B`, валидируются
  0 < A < B ≤ 100).
- **XYZ** — по дневным нетто-продажам единиц (`sales.quantity`) за каждый
  календарный день периода, включая нулевые дни. `mean = Σ / days`; если
  `mean ≤ 0` — Z, `cv = null`. Иначе `cv = sqrt(Σ(x-mean)²/days) / mean`
  (популяционное СКО), в процентах; X ≤ 10%, Y ≤ 25%, иначе Z. Пороги
  настраиваются `Metrics:Assortment:XyzThresholdX/Y`.
- `gmv_share_percent` = gmv_bought / Σ gmv_bought × 100 (если Σ > 0, иначе
  `null`); `gross_profit_share_percent` = gross_profit / Σ gross_profit × 100
  (если Σ > 0, иначе `null`).
- COGS/маржа считаются по известным версиям себестоимости; при отсутствии
  версии единицы учитываются в `units_without_cost`, `cogs_complete = false`.

### Стоки и OOS

- Наблюдение дня `(product, warehouse)` — последний по `captured_at` снимок
  `stocks_snapshot` за этот день МСК; более ранние снимки дня отбрасываются.
- `current_stock` — сумма последних снимков по складам на конец периода
  (`captured_at < начало следующего дня после to`); склад без снимков не
  учитывается. `stock_known = false`, если снимков нет ни по одному складу.
- `oos_days` SKU — число наблюдаемых дней периода, в которых сумма остатков
  по выбранным складам ≤ 0; дни без наблюдений не считаются OOS.
  Для склада — аналогично по этому складу. `observed_days` — число
  наблюдаемых дней.
- `avg_daily_sales` = max(0, нетто-выкуплено единиц за период) / число дней
  периода.
- `days_of_cover` = current_stock / avg_daily_sales (если avg > 0, иначе
  `null`; при нулевом остатке и avg > 0 = 0).
- `turnover_days` = средний наблюдаемый остаток SKU за период /
  avg_daily_sales (если есть наблюдения и avg > 0, иначе `null`).
- `lost_sales_units` = oos_days × avg_daily_sales;
  `lost_sales_estimate` = lost_sales_units × (gmv_bought / выкуплено единиц)
  при наличии продаж, иначе 0.
- Фильтр `warehouse` сужает остатки/склады/OOS/оборачиваемость; продажи для
  средних остаются по SKU в выбранном маркетплейсе/категории/SKU.
- `stock_value` = Σ current_stock × `total_unit_cost` на дату `to`; единицы
  без версии себестоимости — `stock_units_without_cost`.

### Реклама

- Источник — `ad_stats_daily` (день МСК, маркетплейс, кампания, SKU
  опционально): `impressions`, `clicks`, `spend`, `attributed_revenue`,
  `orders`.
- `ctr_percent = clicks / impressions × 100` (`null` при 0 показов).
- `cpc = spend / clicks` (`null` при 0 кликов).
- `drr_percent` (верхний уровень) = `Σ spend / gmv_bought × 100` (`null` при
  `gmv_bought ≤ 0`) — по реестру метрик; для кампании/SKU в таблицах
  `drr_percent = spend / attributed_revenue × 100` (`null` при 0).
- `roas = attributed_revenue / spend` (`null` при `spend ≤ 0`) для всех
  уровней.
- Сравнение с предыдущим периодом той же длины — для расходов,
  атрибутированной выручки, ДРР и ROAS; в ответе — `current`/`previous`.
- Фильтры: период, маркетплейс, категория, SKU (vendorCode), кампания.
  Строки без привязанного товара участвуют в итогах и кампаниях, но не в
  таблице по SKU и исключаются при фильтре категории/SKU.

## API

- `GET /api/v1/dashboard/assortment?from=&to=&marketplace=&category=&sku=`
  → `{ from, to, marketplace, category, sku, thresholds, productCount,
  gmvBought, cogs, grossProfit, grossMarginPercent, unitsWithoutCost,
  cogsComplete, abcRevenueCounts, abcProfitCounts, xyzCounts, deadStockCount,
  newCount, categories[], series[{date,gmvBought,grossProfit,unitsBought}],
  bySku[{productId,marketplace,vendorCode,title,category,gmvBought,cogs,
  grossProfit,grossMarginPercent,gmvSharePercent,grossProfitSharePercent,
  unitsBought,unitsWithoutCost,cogsComplete,abcRevenue,abcProfit,xyz,
  coefficientOfVariationPercent,latestStock,deadStock,isNew}] }`.
- `GET /api/v1/dashboard/stocks?from=&to=&marketplace=&category=&sku=&warehouse=`
  → `{ from, to, marketplace, category, sku, warehouse, totalStockUnits,
  totalStockValue, stockUnitsWithoutCost, skuCount, zeroStockSkuCount,
  totalOosDays, lostSalesUnits, lostSalesEstimate, observedDays,
  latestCapturedAt, categories[], warehouses[],
  series[{date,observed,stockUnits,oosSkuCount}],
  byWarehouse[{warehouse,stockUnits,skuCount,zeroStockSkuCount,oosDays,
  observedDays}], bySku[{productId,marketplace,vendorCode,title,category,
  stockKnown,currentStock,daysOfCover,turnoverDays,avgDailySales,oosDays,
  observedDays,lostSalesUnits,lostSalesEstimate,gmvBought,cogs,stockValue,
  stockUnitsWithoutCost,cogsComplete,warehouses[{warehouse,quantity,oosDays,
  observedDays}]}] }`.
- `GET /api/v1/dashboard/ads?from=&to=&marketplace=&category=&sku=&campaign=`
  → `{ from, to, previousFrom, previousTo, marketplace, category, sku,
  campaign, gmvBought, previousGmvBought, current{impressions,clicks,spend,
  attributedRevenue,orders,ctrPercent,cpc,drrPercent,roas}, previous{…},
  categories[], campaigns[{marketplace,campaignId,campaignName}],
  series[{date,spend,attributedRevenue,clicks,impressions,orders}],
  byCampaign[{marketplace,campaignId,campaignName,skuCount,impressions,clicks,
  spend,attributedRevenue,orders,ctrPercent,cpc,drrPercent,roas}],
  bySku[{productId,marketplace,vendorCode,title,impressions,clicks,spend,
  attributedRevenue,orders,ctrPercent,cpc,drrPercent,roas}] }`.
- Ошибки — `ProblemDetails` 401/400 (`Некорректная дата`, `Неизвестный
  маркетплейс`, `Некорректный период`, `Слишком большой период`, слишком
  длинный фильтр). Данные дашбордов логируются без секретов.

## Синхронизация и данные

- Миграция `AddSprint5Dashboards`: таблица `ad_stats_daily` (Guid v7,
  `account_id`, `marketplace`, `stat_date date`, `campaign_external_id`,
  `campaign_name`, `product_id nullable`, `product_external_id`, `impressions`,
  `clicks`, `spend numeric(18,2)`, `attributed_revenue numeric(18,2)`,
  `orders`, `updated_at timestamptz`; уникальный ключ
  `(account_id, stat_date, campaign_external_id, product_external_id)` и
  индексы `(account_id, stat_date)`, `(stat_date, marketplace)`), колонки
  `sync_runs.ads_synced` (default 0) и `report_jobs.category/sku/warehouse/
  campaign`.
- `SyncCounts`/`SyncRun`/API `sync/status` получают счётчик `ads` и freshness
  `adsSyncedAt` (отдельный запрос не добавляется).
- WB: `IWbClient.GetAdStatsAsync(token, from, to)`; `LiveWbClient` получает
  список кампаний (`Integrations:Wb:AdvertBaseUrl`, по умолчанию
  `https://advert-api.wildberries.ru`), затем `/adv/v3/fullstats` по датам
  (контракт сверяется при появлении реального токена); `MockWbClient` —
  детерминированные 30 дней по 3 кампаниям и товарам. 401/403 при рекламе
  логируется и не валит остальную синхронизацию.
- Ozon: `IOzonClient.GetAdStatsAsync(credentials, from, to)`; при пустом
  `PerformanceApiKey` этап пропускается (0 объявлений); `LiveOzonClient`
  вызывает Performance API (`Integrations:Ozon:PerformanceBaseUrl`, по
  умолчанию `https://performance.ozon.ru`) с `Client-Id` и `Api-Key:
  PerformanceApiKey`; `MockOzonClient` — детерминированные данные по 2
  кампаниям и товарам (пусто без performance-ключа). 401/403 логируется и не
  валит синхронизацию.
- Реклама синхронизируется только при `full` за `InitialBackfillDays` дней;
  raw сохраняется (`wb.ads`, `ozon.ads`); upsert идемпотентный, маппинг
  товара по `product_external_id` (неизвестные товары остаются на уровне
  кампании).
- История остатков: `IWbStockHistoryProvider`/`IOzonStockHistoryProvider`
  реализуются mock-клиентами и при `full` в mock-режиме добавляют снимки за
  прошедшие дни (по одному в конце дня, кроме текущего дня) в
  `stocks_snapshot`; боевые коннекторы историю не отдают, она накапливается
  синхронизациями. Retention снапшотов не меняется.

## Mini App

- Нижняя навигация — 4 вкладки: «Сводка / Дашборды / Отчёты / Настройки»;
  хаб `/dashboards` содержит карточки-ссылки на три дашборда. Маршруты
  `/assortment`, `/stocks`, `/ads` — lazy, с `BackButton`; `start_param`
  поддерживает `summary`, `dashboards`, `assortment`, `stocks`, `ads`,
  `reports`, `settings`.
- Общий UI-паттерн: период-селектор 7/30/90 + ручные даты, переключатель
  МП «Все/WB/Ozon», селект категории, поле SKU (применение по change/Enter),
  дополнительные селекты склада (стоки) и кампании (реклама), чипы активных
  фильтров со сбросом, `switchMap` с отменой устаревших запросов, очистка
  данных при смене фильтров, ошибка с «Повторить», валидация периода без
  HTTP. Все таблицы — доступные scroll-регионы с `caption`/`scope`,
  закреплённой первой колонкой, ellipsis/wrap; числа — `tabular-nums`.
- «Ассортимент»: KPI (SKU, GMV, валовая прибыль/маржа, ABC/XYZ, неликвид,
  новинки), предупреждение о неполной COGS, график GMV/прибыли, таблица по
  SKU с ABC (выручка/прибыль), XYZ, CV, остатком и признаками; клик по SKU —
  drill-down через фильтр SKU; кнопка «Скачать XLSX» (тип `assortment`).
- «Стоки»: KPI (остаток, стоимость, SKU с нулевым остатком, OOS-дни,
  упущенные продажи, наблюдаемые дни/свежесть), график остатков и OOS по
  дням (числовая ось, `null`-точки для ненаблюдаемых дней), таблицы «По
  складам» и «Остатки по SKU» (days of cover, оборачиваемость, OOS-дни,
  упущенные продажи, склады); drill-down по SKU; «Скачать XLSX» (`stocks`).
- «Реклама»: KPI (расходы, атрибутированная выручка, ДРР, ROAS, клики/CTR/
  CPC, заказы/показы) с изменением к прошлому периоду, график расходов и
  выручки, таблицы по кампаниям и SKU; drill-down по кампании и SKU; пустое
  состояние с подсказкой про полную синхронизацию и Performance-ключ; «Скачать
  XLSX» (`ads`).
- `ChartFactory`/`LineChart`: формат значений `money | count` (ось Y и
  тултип), поддержка `null`-точек, доступная таблица значений форматирует по
  формату серии; тема Telegram сохраняется.
- Отчёты: `POST /api/v1/reports` принимает типы `summary|assortment|stocks|
  ads` и фильтры `category/sku/warehouse/campaign`; `ReportProcessor` строит
  соответствующий документ и XLSX-листы; список отчётов показывает тип и
  фильтры; кнопки экспорта дашбордов создают отчёт с текущими фильтрами и
  переходят на `/reports`.

## Tasks

- [x] 1. Домен/метрики: `AssortmentOptions`, `AssortmentFacts/Calculator`,
  `StocksFacts/Calculator`, `AdsFacts/Calculator`, обновление
  `MetricRegistry`; unit-тесты с «золотыми» расчётами и edge-кейсами.
- [x] 2. Репозитории EF Core (`AssortmentRepository`, `StocksRepository`,
  `AdsRepository`), миграция `AddSprint5Dashboards`, индексы; интеграционные
  тесты API с контролируемыми данными и EXPLAIN-проверки новых запросов.
- [x] 3. Синхронизация рекламы WB/Ozon (live + mock + парсеры + rate limit +
  raw + skip 401/403/без ключа) и mock-история остатков; счётчик `ads` и
  freshness; unit/WireMock/интеграционные тесты.
- [x] 4. Экспорт XLSX: типы и фильтры отчётов, ветки processor/exporter,
  тесты; обновление `Reports` UI.
- [x] 5. Mini App: хаб, три дашборда, `DashboardsApi`, `CountPipe`/
  `DecimalPipe`, расширение графика; Vitest-спеки, lint/format/build.
- [x] 6. `docs/metrics.md`, ADR 0009, README, CHANGELOG, `seed-demo.sh`;
  полная проверка backend/frontend и браузерная проверка светлой/тёмной темы
  и мобильного вида.

## Review Focus

1. Формулы ABC/XYZ/OOS/days of cover/lost sales/turnover/CTR/CPC/ДРР/ROAS и
   округления точно совпадают с `docs/metrics.md`; `null` вместо деления на
   ноль; нулевые/пустые данные не ломают ответы.
2. Репозитории не загружают лишние снимки (последний за день / на конец
   периода), индексы используются, запросы дашбордов без N+1; пагинация
   истории mock-остатков/рекламы не держит лишнее в ChangeTracker.
3. Синхронизация рекламы идемпотентна, raw сохраняется, отсутствие
   Performance-ключа и 401/403 не валят полную синхронизацию, секреты не
   логируются; статус/счётчики/freshness согласованы.
4. Фильтры API валидируются, отчёты сохраняют фильтры и тип; экспорт не
   содержит сырых данных/секретов.
5. UI: нет устаревших ответов после смены фильтров, drill-down работает,
   таблицы доступны и не ломают мобильный layout, графики корректно
   форматируют деньги/штуки и `null`, темы/BackButton/start_param обновлены.

## Definition of Done

Код + миграция + тесты (unit/integration/frontend) + логи + обновлённые
`docs/metrics.md`, ADR 0009, README, CHANGELOG и `seed-demo.sh` + зелёные
build/tests/format/lint и браузерная проверка. Коммиты — conventional commits
в ветке `feat/sprint-5-dashboards`; push/merge — только по разрешению.

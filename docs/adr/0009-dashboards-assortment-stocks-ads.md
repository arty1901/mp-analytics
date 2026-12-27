# ADR 0009 — Дашборды ассортимента, стоков и рекламы

- Статус: Принято
- Дата: 2026-12-27
- Опирается на: ADR 0004, ADR 0005, ADR 0006, ADR 0007, ADR 0008

## Контекст

Спринт 5 добавляет три аналитических дашборда Mini App (FR-7.4–7.6): ABC/XYZ
ассортимента и dead stock, остатки с OOS-днями, days of cover и
оборачиваемостью, рекламу с CTR/CPC/ДРР/ROAS по кампаниям и SKU. Для этого
нужны новые источники данных (рекламная статистика WB/Ozon и история остатков),
новые API-эндпоинты с фильтрами и выгрузка в существующие асинхронные
XLSX-отчёты. Все бизнес-метрики должны оставаться детерминированными и
считаться на backend; UI только отображает готовые значения.

## Решение

### Метрики и фильтры

- В `MpAnalytics.Core.Metrics` добавлены чистые калькуляторы
  `AssortmentMetricsCalculator`, `StocksMetricsCalculator`,
  `AdsMetricsCalculator` и сервисы-оркестраторы с репозиториями-абстракциями
  (`IAssortmentRepository`, `IStocksRepository`, `IAdsRepository`). Формулы и
  округления зафиксированы в `docs/metrics.md`; пороги ABC/XYZ настраиваются
  `Metrics:Assortment:AbcThresholdA/B`, `XyzThresholdX/Y` и валидируются.
- ABC определяется по накопленной доле **до** включения SKU (первый
  положительный SKU — A; неположительные — C). XYZ использует популяционное
  СКО дневных нетто-продаж с нулевыми днями, при нулевом среднем — Z и
  `cv = null`. Новинка определяется по дате `products.created_at` в МСК в
  выбранном периоде; dead stock — положительный последний остаток при
  неположительных нетто-продажах.
- Стоки считаются по наблюдению дня — последнему снимку
  `(product_id, warehouse_name)` за календарный день МСК; `current_stock` —
  последний снимок на конец периода. `avg_daily_sales` делится на число дней
  периода; `oos_days` и `observed_days` учитывают только наблюдаемые дни;
  `days_of_cover`/`turnover_days` равны `null` без продаж; упущенные продажи —
  `oos_days × avg_daily_sales × средняя цена выкупа`. Фильтр склада сужает
  остатки/OOS/оборачиваемость и исключает SKU без снимков в этом складе, но не
  меняет продажи для средних.
- В рекламе верхнеуровневый ДРР = `spend / gmv_bought` (знаменатель без
  фильтра кампании), ДРР кампании/SKU = `spend / attributed_revenue`,
  ROAS = `attributed_revenue / spend` на всех уровнях. Строки без товара
  входят в итоги и кампании, но не в SKU-таблицу и исключаются фильтрами
  категории/SKU. Опции категорий и кампаний строятся до фильтров
  категории/SKU/кампании. Сравнение с предыдущим периодом той же длины
  добавлено для расходов, атрибутированной выручки, ДРР, ROAS и GMV.

### Хранение и запросы

- Миграция `AddSprint5Dashboards` создаёт `ad_stats_daily` с уникальным ключом
  `(account_id, stat_date, campaign_external_id, product_external_id)` и
  индексами `(account_id, stat_date)`, `(stat_date, marketplace)`, добавляет
  `sync_runs.ads_synced` и фильтры `category/sku/warehouse/campaign` в
  `report_jobs`.
- Репозитории работают через `AsNoTracking`, загружают минимальные проекции и
  пакетно читают историю остатков; интеграционные тесты проверяют индексы
  дашбордов и EXPLAIN-планы рекламных и складских запросов. Retention снимков
  остаётся `Sync:SnapshotRetentionDays`.
- `GET /api/v1/sync/status` отдаёт `counts.ads` и `freshness.adsSyncedAt` в
  рамках существующего запроса. Реклама синхронизируется только при `full` за
  `Sync:InitialBackfillDays`.

### Синхронизация рекламы и история остатков

- WB: `IWbClient.GetAdStatsAsync` получает кампании через
  `/adv/v1/promotion/count` и статистику через `/adv/v3/fullstats` на
  `Integrations:Wb:AdvertBaseUrl`; Ozon: `IOzonClient.GetAdStatsAsync` вызывает
  Performance API (`POST /api/client/campaign`, `POST /api/client/statistics`) с
  `Client-Id` и `Api-Key: PerformanceApiKey`, базовый URL
  `Integrations:Ozon:PerformanceBaseUrl`.
- Пустой `PerformanceApiKey` пропускает рекламный этап Ozon (0 записей, без
  raw). Ответы 401/403 логируются предупреждением без секретов и не прерывают
  полную синхронизацию. Raw-ответы сохраняются как `wb.ads`/`ozon.ads` с
  retention 90 дней; upsert идемпотентный и агрегирует строки по уникальному
  ключу.
- Товар привязывается только по `product_external_id` к существующему
  `products`; неизвестные и кампанийные строки сохраняются с
  `product_id = null` и пустым `product_external_id`, чтобы не терять расходы.
- Mock-клиенты детерминированно генерируют 30 дней рекламы (WB — 3 кампании ×
  3 товара, Ozon — 2 × 3 при наличии performance-ключа) и историю остатков
  (`IWbStockHistoryProvider`/`IOzonStockHistoryProvider`) по одному снимку в
  конце каждого прошедшего дня, кроме текущего. Live-клиенты историю не
  отдают: она накапливается синхронизациями остатков.

### Отчёты и Mini App

- `ReportDocument` получил типизированные ветки `Assortment`, `Stocks`, `Ads` и
  `ReportFilters`; `POST /api/v1/reports` принимает типы
  `summary|assortment|stocks|ads` и фильтры `category/sku/warehouse/campaign`
  (сохраняются на `report_jobs`, валидируются по длине), а `ReportProcessor`
  строит документ теми же сервисами метрик. XLSX-экспорт добавляет листы:
  ассортимент — «Ассортимент», «По SKU», «По дням»; стоки — «Стоки», «По
  складам», «По SKU», «По дням»; реклама — «Реклама», «По кампаниям», «По
  SKU», «По дням». Метаданные (период, маркетплейс, фильтры) — в строках 1–5.
- Mini App: нижняя навигация из 4 вкладок («Сводка / Дашборды / Отчёты /
  Настройки»), хаб `/dashboards` и lazy-маршруты `/assortment`, `/stocks`,
  `/ads`; `BackButton` скрыт на корневых вкладках и возвращает с подэкранов на
  хаб/сводку; `start_param` поддерживает новые маршруты.
- Экраны используют общий паттерн фильтров (период/маркетплейс/категория/SKU +
  склад/кампания, чипы и сброс), `switchMap` с отменой устаревших запросов,
  очистку данных при смене фильтров, ошибку с «Повторить» и валидацию периода
  без HTTP. Экспорт создаёт отчёт с показанными фильтрами и переходит на
  `/reports`.
- `ChartFactory`/`LineChart` поддерживают формат серии `money | count` и
  `null`-точки (для ненаблюдаемых дней стоков), текстовую таблицу значений и
  пересчёт осей при обновлении; добавлены пайпы `appCount`/`appDecimal`.
  Таблицы дашбордов — доступные scroll-регионы с `caption`/`scope`,
  закреплённой первой колонкой и `tabular-nums`; общие стили дашбордов
  вынесены в глобальный `styles.scss`.

## Последствия

- Требуется применить миграцию `AddSprint5Dashboards`. Новые ключи
  конфигурации: `Metrics:Assortment:*`, `Integrations:Wb:AdvertBaseUrl`,
  `Integrations:Ozon:PerformanceBaseUrl`, `Integrations:Wb:AdsPerMinute`,
  `Integrations:Ozon:AdsPerMinute`.
- Метрики `ads`, `drr`, `roas` в реестре стали доступными; без рекламной
  синхронизации или при отсутствии Performance-ключа Ozon они возвращают
  нули/`null`, а дашборд показывает пустое состояние с подсказкой. Финансовые
  метрики (`commission`, `logistics`, `storage`, `acquiring`, `net_revenue`,
  `contribution_margin`) остаются `available = false` до синхронизации
  финансовых отчётов.
- Live-контракты WB Adv и Ozon Performance проверены WireMock-тестами и могут
  уточняться после подключения реальных токенов; mock-режим покрывает
  демонстрацию.
- История остатков ограничена retention снимков (90 дней по умолчанию); OOS и
  оборачиваемость считаются только по наблюдаемым дням, поэтому на старте
  накопления истории метрики могут быть неполными.

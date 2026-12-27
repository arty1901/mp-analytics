# Sprint 3 Implementation Plan — Metrics, P&L Summary, XLSX Reports, S3 and Telegram Bot

> **For agentic workers:** REQUIRED SUB-SKILL: use `executing-plans` to
> implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for
> tracking.

**Статус:** запланировано; ветка `feat/sprint-3-metrics-reports-bot`. Итог — в
`CHANGELOG.md`, решения — в ADR 0006.

**Goal:** семантический слой метрик и P&L-сводка WB+Ozon за период (с
динамикой, по маркетплейсам, дням, SKU и категориям), асинхронные XLSX-отчёты
в S3 с presigned-ссылками и историей, Telegram-бот с вебхуком и командами
`/start`, `/summary`, `/report` (отчёт файлом в чат), расписание дайджеста,
недельного отчёта и очистки отчётов. Результат спринта — отчёт в чате по
команде.

**Architecture:** детерминированный слой метрик в `MpAnalytics.Core.Metrics`
(реестр метрик, MSK-периоды, чистый расчёт из фактов, `SummaryMetricsService`)
→ `IMetricsRepository` в Infrastructure (EF Core, агрегация в памяти по
минимальным проекциям); XLSX (`ClosedXML`) и S3 (`AWSSDK.S3`) в Infrastructure
за интерфейсами `IReportExporter`/`IFileStorage`; отчёты — `report_jobs` +
фоновая очередь (`ReportJobDispatcher`/`ReportBackgroundWorker`) + `ReportProcessor`
в Core; Telegram — вебхук в Api, разбор команд в Core (`TelegramBotService`),
отправка через `ITelegramMessenger` (Infrastructure на `Telegram.Bot`);
расписание — Quartz-задачи в `MpAnalytics.Jobs`. Секреты (BotToken,
WebhookSecret, ключи S3) не попадают в логи и БД в открытом виде.

**Tech Stack:** .NET 10, EF Core 10 + Npgsql, Quartz.NET 3.22, ClosedXML
0.105.1, AWSSDK.S3 4.x, Telegram.Bot 22.x, WireMock.Net 2.x, xUnit,
Testcontainers (PostgreSQL 17 + Silo S3).

**Spec:** `docs/PLAN.md` (v1.1), FR-7.1, FR-7.2, FR-7.10, FR-9.1–9.4,
FR-10.1, FR-10.3–10.5, FR-6.4, разделы 6.1, 8, 9, 10, 11; ADR 0002, ADR 0005.

## Global Constraints

- Периоды и даты — МСК (фиксированный UTC+3 в `MoscowTime`), включительные
  `from`/`to` (`yyyy-MM-dd`); в БД время UTC (`timestamptz`). День заказа/продажи
  определяется переводом UTC-времени в МСК. Максимальная длина периода — 366
  дней (`MetricsLimits.MaxPeriodDays`), по умолчанию сводка/отчёт — последние
  30 дней включая сегодняшний день МСК.
- В P&L спринта 3 входят только метрики, для которых есть данные WB/Ozon после
  спринтов 1–2: GMV заказанный/выкупленный (нетто с учётом сторно), заказы,
  выкупы, отмены, возвраты, единицы, средний чек, COGS по `cost_history`, валовая
  прибыль (выкупленная выручка − COGS) и маржинальность. Комиссия, логистика,
  хранение, эквайринг, реклама, ДРР, ROAS, net revenue и contribution margin
  помечаются как недоступные («нет данных»: финансы/реклама МП не
  синхронизированы) и не вычисляются из догадок.
- COGS: для каждой строки продажи SKU нормализуется trim+upper; берётся версия
  `cost_history` с максимальной `effective_from <= даты продажи (МСК)`; COGS =
  `total_unit_cost × quantity` (сторно с отрицательным количеством уменьшает
  COGS). Если версии нет — единица учитывается в `unitsWithoutCost`, а
  `cogsComplete = unitsWithoutCost == 0`. Публичные `notAvailable` не включают
  COGS при `cogsComplete=true`.
- Количество в строках: `order_items.quantity` > 0; `sales.quantity` ненулевое
  (сторно — отрицательное, `IsStorno ⇒ Quantity < 0`). Денежные поля
  `finished_price` — сумма строки (для Ozon уже `price × quantity`), единичная
  цена = `finished_price / quantity`.
- XLSX (ClosedXML) в Infrastructure: только агрегаты, без ПДн; листы «Сводка»,
  «По SKU», «По дням», «По категориям». Асинхронная генерация: API создаёт
  `report_jobs`, ставит id в in-memory канал, background worker генерирует,
  загружает в S3 (`reports/{yyyy}/{MM}/{id}.xlsx`), отмечает `succeeded` с
  `expires_at = now + Reports:RetentionDays` (30 дней). Presigned URL — TTL
  `Reports:DownloadUrlTtlHours` (24 ч), отдаётся только для `succeeded` и
  неистёкших отчётов. Очистка: Quartz-задача удаляет объекты и переводит в
  `expired`.
- S3: секция `Storage` (`Endpoint`, `Bucket`, `AccessKey`, `SecretKey`,
  `Region`); в Development — значения compose по умолчанию
  (`http://localhost:9000`, bucket `mp-analytics`, `mp_analytics` /
  `mp_analytics_dev_password` — явно dev-only); в Production ключи только через
  окружение, опции валидируются на старте. Совместимость проверяется
  интеграционными тестами с контейнером Silo. Presigned URL строится от
  `Storage:Endpoint` (path-style).
- Telegram: вебхук `POST /telegram/webhook` (AllowAnonymous), заголовок
  `X-Telegram-Bot-Api-Secret-Token` сравнивается constant-time с
  `Telegram:WebhookSecret` (в Production обязателен, в Development — явный
  dev-placeholder); неверный/отсутствующий секрет → 401. Вебхук только
  валидирует, парсит минимальные поля `message` и ставит обновление в
  in-memory канал, отвечая 200; обработка — `TelegramUpdateWorker`. Команды:
  `/start`, `/help`, `/summary [дней]`, `/report [дней]`, принимается суффикс
  `@botusername`; дни 1..90, по умолчанию `/summary` — 7 дней, `/report` — 30.
  Доступ — только активным `allowed_users` с привязанным `telegram_user_id`
  (`from.id`). Сообщения > 4096 символов разбиваются; файл отчёта в чат
  отправляется при размере ≤ `Reports:BotMaxFileBytes` (20 МиБ), иначе и при
  ошибке `sendDocument` — ссылка (presigned URL). Токен бота, webhook secret,
  `initData`, `chat_id`/`telegram_user_id` не логируются и не возвращаются API;
  сообщения ошибок Telegram API — безопасные (без URL с токеном).
  `Telegram:ApiBaseUrl` — опциональный override хоста Bot API для WireMock и
  локальной демонстрации (по умолчанию `https://api.telegram.org`).
- Пакеты: `ClosedXML` 0.105.1, `AWSSDK.S3` 4.x, `Telegram.Bot` 22.x — только
  в `MpAnalytics.Infrastructure`, версии централизованно в
  `Directory.Packages.props`.
- Расписание: 8 Quartz-job'ов — существующие 5 + `daily-digest` (09:00 МСК),
  `weekly-report` (понедельник 09:00 МСК, Quartz day-of-week `2`),
  `report-cleanup` (03:45 МСК); crons в `Reports:Scheduling`, таймзона из
  `Sync:Scheduling:TimeZone`; общий выключатель `Sync:Scheduling:Enabled=false`.
  Дайджест — сводка за предыдущий день МСК всем активным пользователям с
  `telegram_user_id`; недельный отчёт — XLSX за прошлую неделю (пн–вс) с
  доставкой в чат (по одному `report_jobs` на получателя с `notify_chat_id`).
- Схема — только EF Core миграции: `AddLineQuantities`, `AddReportJobs`.
  Имена таблиц/колонок snake_case, ID — `Guid` v7, деньги — `numeric(18,2)`,
  время — `timestamptz` UTC, даты — `date`.
- В Development seed mock-себестоимости (`Dev:SeedMockCosts=true`) для 14 mock
  SKU WB/Ozon (детерминированные суммы, `effective_from = сегодня − 60 дней`),
  чтобы юнит-экономика в dev была полной; `Dev:SeedMockCosts` не влияет на
  Production.
- TDD: сначала падающий тест, затем минимальная реализация. Каждая задача
  заканчивается зелёными тестами и отдельным коммитом (conventional commits).
- Агент не коммитит и не пушит в `main`; пуш и merge — только по явному
  разрешению человека. В логах — только безопасные поля (без секретов, ПДн,
  сумм текстов сообщений).

## Review Focus

1. Формулы метрик: границы периода и дня МСК, сторно WB уменьшает GMV/единицы/
   COGS, Ozon `quantity=2` учитывается корректно, COGS выбирает версию на дату
   продажи (будущая версия не применяется), отсутствие COGS → `unitsWithoutCost`
   и `cogsComplete=false`; сравнение с предыдущим периодом той же длины;
   детерминированный порядок bySku/byCategory/series.
2. Отчёты: `report_jobs` создаётся только валидным запросом (тип, маркетплейс,
   период ≤ 366 дней); повторная обработка завершённого job не запускает
   генерацию; ошибка генерации/загрузки переводит job в `failed` с безопасным
   сообщением и без исключений наружу; presigned URL выдаётся только для
   `succeeded` до `expires_at`; очистка удаляет объект и помечает `expired`;
   брошенные `queued/running` закрываются при старте в Development.
3. XLSX: 4 листа с корректными заголовками и числовыми значениями, только
   агрегаты, файл открывается ClosedXML; русские форматы дат `дд.мм.гггг`.
4. S3: `IFileStorage` работает с Silo (path-style, presigned GET реально
   скачивается, отсутствующий ключ → null, повторное удаление идемпотентно,
   ensure bucket идемпотентен, ошибки не содержат секретов).
5. Бот: вебхук проверяет секрет constant-time и не логирует тело/секрет;
   неавторизованный `from.id` игнорируется без ответа; `/summary` и `/report`
   корректно считают период по МСК; `/report` создаёт job с `notify_chat_id`
   и отвечает подтверждением; доставка файла/ссылки обновляет `delivered_at`/
   `delivery_error`; ошибки Telegram API не раскрывают токен в логах/БД;
   длинные сообщения разбиваются ≤ 4096; ретраи на 429/5xx, без ретрая на
   400/401/403.
6. Расписание: 8 job-ключей, корректные crons и таймзона МСК; disabled-режим
   не запускает Quartz; дайджест и недельный отчёт не падают при отсутствии
   получателей и продолжают отправку остальным при ошибке одному адресату.

---

### Task 1: Line Quantities in Orders and Sales

**Files:**
- Modify: `backend/src/MpAnalytics.Core/Orders/{OrderItemDetails,OrderItem}.cs`,
  `backend/src/MpAnalytics.Core/Sales/{SaleDetails,Sale}.cs`
- Modify: `backend/src/MpAnalytics.Infrastructure/Sync/SyncUpsertStore.cs`
- Modify: `backend/src/MpAnalytics.Infrastructure/Sync/{WbSyncRunner,OzonSyncRunner}.cs`
- Modify: `backend/src/MpAnalytics.Infrastructure/Persistence/Configurations/{OrderItemConfiguration,SaleConfiguration}.cs`
- Create: migration `AddLineQuantities` (EF Core)
- Modify: `backend/tests/MpAnalytics.IntegrationTests/Sync/{SyncEndpointsTests,OzonSyncEndpointsTests}.cs`
- Create: `backend/tests/MpAnalytics.UnitTests/Orders/LineQuantityTests.cs`

**Interfaces:**
- `OrderItemDetails` и `SaleDetails` получают `int Quantity` (позиция перед
  `TotalPrice` или после `Barcode` — зафиксировать единообразно).
- `OrderItem.Quantity` (`int`): при создании/обновлении `<= 0` →
  `ArgumentOutOfRangeException`.
- `Sale.Quantity` (`int`): `== 0` → `ArgumentOutOfRangeException`;
  `IsStorno && Quantity > 0` и `!IsStorno && Quantity < 0` →
  `ArgumentOutOfRangeException`.
- `OrderSyncData`/`SaleSyncData` (internal records `SyncUpsertStore`) получают
  `int Quantity`.
- WB-раннер: заказы `Quantity = 1`; продажи `Quantity = sale.IsStorno ? -1 : 1`
  (в mock WB сторно-строки отрицательные).
- Ozon-раннер: заказы и продажи `Quantity = item.Quantity` (`Price` в строке —
  цена за единицу, `TotalPrice`/`FinishedPrice` — сумма строки
  `Price × Quantity`).
- БД: `order_items.quantity integer NOT NULL DEFAULT 1`,
  `sales.quantity integer NOT NULL DEFAULT 1` (миграция `AddLineQuantities`,
  существующие строки получают 1).

**Тесты:**
- Unit (`LineQuantityTests`): валидация `OrderItem`/`Sale` (ноль, знак сторно,
  положительное/отрицательное количество, обновление деталей).
- Integration: в WB-данных все `OrderItem.Quantity == 1`, продажи не-сторно
  `Quantity == 1`, сторно `Quantity == -1`; в Ozon-данных есть позиции и
  продажи с `Quantity == 2` (сумма строки = цена × количество), количество
  не изменилось после повторной синхронизации.

- [ ] **Step 1: Write failing unit tests for order/sale quantities**
- [ ] **Step 2: Add Quantity to domain models, sync data and runners**
- [ ] **Step 3: Add EF configuration, generate migration `AddLineQuantities`, verify model sync**
- [ ] **Step 4: Update sync integration tests for WB and Ozon quantities; green**
- [ ] **Step 5: Run full tests, format check and commit**

---

### Task 2: Semantic Metrics Layer, P&L Summary API and Dev Mock Costs

**Files:**
- Create: `docs/metrics.md` (реестр метрик: код, название, формула, источник,
  гранулярность, доступность)
- Create: `backend/src/MpAnalytics.Core/Metrics/{MoscowTime,MetricsLimits,MetricDefinition,MetricRegistry,MetricsQuery,MetricsFacts,PnlMetrics,MetricsSummary,SummaryMetricsCalculator,IMetricsRepository,SummaryMetricsService,MetricsValidation}.cs`
- Create: `backend/src/MpAnalytics.Core/Auth/Options/DevOptions.cs` (modify:
  `SeedMockCosts`)
- Create: `backend/src/MpAnalytics.Infrastructure/Persistence/MetricsRepository.cs`
- Create: `backend/src/MpAnalytics.Contracts/Dashboard/SummaryContracts.cs`
- Create: `backend/src/MpAnalytics.Contracts/Metrics/MetricContracts.cs`
- Create: `backend/src/MpAnalytics.Api/Dashboard/DashboardEndpoints.cs`
- Create: `backend/src/MpAnalytics.Api/Metrics/MetricsEndpoints.cs`
- Modify: `backend/src/MpAnalytics.Infrastructure/Integrations/IntegrationsServiceCollectionExtensions.cs`
  (регистрация `IMetricsRepository`, `SummaryMetricsService`)
- Modify: `backend/src/MpAnalytics.Api/Program.cs` (маппинг новых эндпоинтов)
- Modify: `backend/src/MpAnalytics.Api/Startup/DevelopmentDataInitializer.cs`,
  `backend/src/MpAnalytics.Api/appsettings.Development.json`
- Create: `backend/tests/MpAnalytics.UnitTests/Metrics/{MoscowTimeTests,SummaryMetricsCalculatorTests,SummaryMetricsServiceTests,MetricRegistryTests}.cs`
- Create: `backend/tests/MpAnalytics.IntegrationTests/Dashboard/DashboardEndpointsTests.cs`
- Create: `backend/tests/MpAnalytics.IntegrationTests/Metrics/MetricsEndpointsTests.cs`

**Interfaces:**
- `MoscowTime`: `Offset = +03:00`; `DateOnly ToDate(DateTimeOffset utc)`,
  `DateTimeOffset DayStartUtc(DateOnly day)`, `DateTimeOffset DayEndUtcExclusive(DateOnly day)`,
  `DateOnly Today(DateTimeOffset utc)`.
- `MetricsLimits.MaxPeriodDays = 366`.
- `MetricDefinition(string Code, string Title, string Formula, string Source,
  string Granularity, bool Available, string? Note)`; `MetricRegistry.All`
  содержит коды минимум: `gmv_ordered`, `gmv_bought`, `orders`, `buyouts`,
  `cancellations`, `returns`, `units_ordered`, `units_bought`,
  `average_check`, `cogs`, `gross_profit`, `gross_margin_percent`,
  `units_without_cost`; недоступные — `commission`, `logistics`, `storage`,
  `acquiring`, `ads`, `drr`, `roas`, `net_revenue`, `contribution_margin`
  (`Available = false`, `Note = "нет данных: финансы/реклама МП не синхронизированы"`).
- `MetricsFacts`:
  - `OrderLineFact(DateTimeOffset OrderedAt, decimal FinishedPrice, int Quantity,
    bool IsCanceled, string OrderNumber, Marketplace Marketplace, Guid ProductId,
    string? VendorCode)`;
  - `SaleLineFact(DateTimeOffset SoldAt, decimal FinishedPrice, int Quantity,
    bool IsStorno, Marketplace Marketplace, Guid ProductId, string? VendorCode)`;
  - `ProductFact(Guid Id, Marketplace Marketplace, string ExternalId,
    string? VendorCode, string? Title, string? Category)`;
  - `CostFact(string Sku, DateOnly EffectiveFrom, decimal Cost,
    decimal PackagingCost, decimal OtherCosts)` с `TotalUnitCost`.
- `PnlMetrics(decimal GmvOrdered, decimal GmvBought, int Orders, int Buyouts,
  int Cancellations, int Returns, int UnitsOrdered, int UnitsBought,
  decimal AverageCheck, decimal Cogs, decimal GrossProfit,
  decimal? GrossMarginPercent, int UnitsWithoutCost, bool CogsComplete)`.
- `SummaryMetricsResult(DateOnly From, DateOnly To, Marketplace? Marketplace,
  DateOnly PreviousFrom, DateOnly PreviousTo, PnlMetrics Current,
  PnlMetrics Previous, IReadOnlyList<MarketplaceMetrics> ByMarketplace,
  IReadOnlyList<DailyMetricsPoint> Series,
  IReadOnlyList<SkuMetricsRow> BySku,
  IReadOnlyList<CategoryMetricsRow> ByCategory)`.
- `SummaryMetricsCalculator.Calculate(facts, from, to, previousFrom,
  previousTo, marketplace)` — чистая функция:
  - `gmvOrdered = Σ order_items.finished_price` по `OrderedAt` в периоде;
    `orders` = число уникальных `OrderNumber`; `cancellations` = число
    отменённых строк; `unitsOrdered = Σ quantity`.
  - `gmvBought = Σ sales.finished_price` по `SoldAt` (сторно отрицательные —
    нетто); `buyouts` = число `!IsStorno`; `returns` = число `IsStorno`;
    `unitsBought = Σ quantity` (нетто).
  - `averageCheck = orders > 0 ? Round(gmvOrdered / orders, 2) : 0`.
  - COGS: версия по нормализованному SKU (`CostHistory.NormalizeSku`) с
    максимальной `EffectiveFrom <= дата продажи МСК`; `cogs += totalUnitCost × quantity`;
    если версии нет и `!IsStorno` → `unitsWithoutCost += quantity`;
    `cogsComplete = unitsWithoutCost == 0`.
  - `grossProfit = gmvBought − cogs`; `grossMarginPercent = gmvBought > 0 ?
    Round(grossProfit / gmvBought × 100, 2) : null`; деньги округляются до 2
    знаков (`AwayFromZero`).
  - `byMarketplace`: WB и Ozon (обе записи при `marketplace == null`, иначе
    одна), с нулями для пустых; `series`: все дни `from..to` включительно
    (пропуски — нули); `bySku`: строки с активностью, сортировка по
    `gmvBought desc, gmvOrdered desc, vendorCode`; `byCategory`: категория или
    «Без категории», сортировка по `gmvBought desc, category`.
- `IMetricsRepository.GetFactsAsync(DateOnly from, DateOnly to,
  Marketplace? marketplace, CancellationToken ct)` — выборка минимальных
  проекций за UTC-окно `[DayStartUtc(from), DayEndUtcExclusive(to))`
  (`OrderItems` + `Orders` + `Products`, `Sales` + `Products`, `Products` по
  задействованным id, `CostHistories` с `EffectiveFrom <= to`).
- `SummaryMetricsService.GetSummaryAsync(MetricsQuery query, CancellationToken ct)`:
  валидирует период (`from <= to`, длина ≤ `MetricsLimits.MaxPeriodDays`),
  вычисляет `previousFrom/previousTo` той же длины, одним запросом берёт факты
  за `[previousFrom, to]` и вызывает калькулятор.
- `MetricsValidation.TryParsePeriod(string? from, string? to, TimeProvider,
  out DateOnly fromDate, out DateOnly toDate, out string? error)` — общий
  разбор `yyyy-MM-dd` с дефолтом «последние 30 дней включая сегодня МСК»,
  проверкой `from <= to` и длины; сообщения ошибок: «Некорректная дата»,
  «Некорректный период», «Слишком большой период».
- HTTP (Bearer, `/api/v1/dashboard/summary?from=&to=&marketplace=`):
  200 `SummaryResponse` (`from`, `to`, `previousFrom`, `previousTo`,
  `marketplace`, `current`, `previous`, `byMarketplace`, `series`, `bySku`,
  `byCategory`, `notAvailable` — список `{ code, title, note }` для
  `Available == false` из `MetricRegistry`); 400 ProblemDetails; 401 без JWT;
  событие 2080 при расчёте.
- HTTP (Bearer, `GET /api/v1/metrics`): 200 `MetricDefinitionResponse[]` из
  `MetricRegistry.All`; 401 без JWT.
- Development seed: `Dev:SeedMockCosts=true` в Development; при
  `Integrations:Wb:Mode=Mock` и `Integrations:Ozon:Mode=Mock` создаёт/обновляет
  версии себестоимости (`effective_from = сегодня МСК − 60 дней`,
  `note = "dev mock"`) для 14 SKU mock-товаров: `TSH-BASIC-01` (516),
  `TSH-GRAPHIC-02` (596), `TSH-LONGSLEEVE-03` (676), `HD-BASIC-01` (1316),
  `HD-ZIP-02` (1596), `MUG-CERAMIC-01` (236), `MUG-COLOR-02` (276),
  `THERMO-500-01` (756), `THERMO-350-02` (596), `BAG-CANVAS-01` (196),
  `CAP-BASE-01` (396), `CAP-WINTER-02` (516), `OZON-MUG-COLOR-450` (276),
  `OZON-EXCLUSIVE-01` (636); `packaging = 45`, `other = 25`; лог-событие 2033
  (без секретов).

**Тесты:**
- Unit `MoscowTimeTests`: границы дня/суток (22:30 UTC → следующий день МСК),
  `DayStartUtc`/`DayEndUtcExclusive`, `Today`.
- Unit `SummaryMetricsCalculatorTests`: полный набор метрик, отмены, сторно
  (уменьшение GMV, units и COGS), выбор версии COGS на дату продажи и будущая
  версия, отсутствие COGS (`unitsWithoutCost`, `cogsComplete`), нулевая
  выручка (`grossMarginPercent == null`), округления, `byMarketplace`, серия
  дней с нулями, `bySku`, `byCategory`, предыдущий период.
- Unit `SummaryMetricsServiceTests`: запрос фактов за объединённое окно
  `previousFrom..to`, расчёт предыдущего периода той же длины, ошибки
  валидации периода.
- Unit `MetricRegistryTests`: уникальность кодов, наличие обязательных и
  недоступных метрик.
- Integration `DashboardEndpointsTests`: 401; пустой период (например
  2020-01-01..2020-01-02) — нули и 30-дневная серия при дефолтном периоде;
  контролируемый набор данных на уникальной дате (например 2024-03-15) в
  отдельных временных WB/Ozon аккаунтах (товары, заказы/позиции, продажи со
  сторно и `Quantity=2`, COGS-версии) — точные суммы, предыдущий период,
  `byMarketplace`, `series`, `bySku`, `byCategory`, фильтр `marketplace=wb`;
  после полной mock-синхронизации WB+Ozon сводка за 30 дней содержит данные
  обоих маркетплейсов; dev seed CostHistory присутствует; ошибки 400
  (некорректная дата, маркетплейс, `from > to`, период > 366 дней).
- Integration `MetricsEndpointsTests`: 401 и список определений с ожидаемыми
  кодами и `available`.

- [ ] **Step 1: Write `docs/metrics.md` and failing unit tests for MoscowTime, registry and calculator**
- [ ] **Step 2: Implement Core metrics types, calculator and SummaryMetricsService; green**
- [ ] **Step 3: Implement MetricsRepository and DI registrations**
- [ ] **Step 4: Write failing integration tests for summary and metrics endpoints**
- [ ] **Step 5: Implement contracts, endpoints, dev mock cost seed; green**
- [ ] **Step 6: Run full tests, format check and commit**

---

### Task 3: S3 File Storage

**Files:**
- Modify: `backend/Directory.Packages.props` (`AWSSDK.S3`)
- Modify: `backend/src/MpAnalytics.Infrastructure/MpAnalytics.Infrastructure.csproj`
- Create: `backend/src/MpAnalytics.Core/Storage/{StorageOptions,IFileStorage,StorageException}.cs`
- Create: `backend/src/MpAnalytics.Infrastructure/Storage/{S3FileStorage,StorageServiceCollectionExtensions}.cs`
- Modify: `backend/src/MpAnalytics.Api/Program.cs` (`AddStorage`),
  `backend/src/MpAnalytics.Api/appsettings.json`,
  `backend/src/MpAnalytics.Api/appsettings.Development.json`
- Modify: `backend/src/MpAnalytics.Api/Startup/DevelopmentDataInitializer.cs`
  (ensure bucket в Development, лог-событие 2034)
- Modify: `backend/tests/MpAnalytics.IntegrationTests/ApiFactory.cs` (контейнер
  Silo + конфигурация `Storage:*`)
- Create: `backend/tests/MpAnalytics.IntegrationTests/Storage/S3FileStorageTests.cs`
- Modify: `backend/tests/MpAnalytics.IntegrationTests/TestConfiguration.cs`

**Interfaces:**
- `StorageOptions` (секция `Storage`): `Endpoint` (абсолютный http/https URI),
  `Bucket`, `AccessKey`, `SecretKey`, `Region = "us-east-1"`, `UseSsl = false`?
  (http определяется схемой `Endpoint`), валидация на старте (`ValidateOnStart`):
  endpoint — абсолютный URI, bucket/ключи/регион непустые.
- `IFileStorage`:
  - `Task EnsureBucketAsync(CancellationToken ct)` — идемпотентно создаёт bucket;
  - `Task PutAsync(string key, ReadOnlyMemory<byte> content, string contentType, CancellationToken ct)`;
  - `Task<byte[]?> GetAsync(string key, CancellationToken ct)` — `null`, если
    объекта нет;
  - `Task DeleteAsync(string key, CancellationToken ct)` — идемпотентно;
  - `string GetPresignedDownloadUrl(string key, TimeSpan ttl)`;
  - `Task SetPrefixExpirationAsync(string prefix, int expirationDays, CancellationToken ct)` —
    lifecycle-правило истечения объектов по префиксу (для `reports/`).
- `S3FileStorage` (Infrastructure, singleton): `AmazonS3Client` с
  `BasicAWSCredentials` и `AmazonS3Config { ServiceURL = Endpoint,
  ForcePathStyle = true }`; ошибки оборачиваются в `StorageException` с
  безопасным сообщением без ключей; presigned URL — GET, path-style, с учётом
  `TimeProvider` (время истечения = now + ttl).
- Development config: в `appsettings.json` только `Storage:Endpoint`
  (`http://localhost:9000`) и `Storage:Bucket` (`mp-analytics`);
  `appsettings.Development.json` добавляет dev-ключи
  `AccessKey = "mp_analytics"`, `SecretKey = "mp_analytics_dev_password"`
  (совпадают с compose.yaml, не секреты). В Production ключи обязательны через
  окружение.
- `ApiFactory`: запускает контейнер Silo
  (`pgsty/silo:RELEASE.2026-12-26T00-00-00Z`, `server /data`, порт 9000, wait
  `/minio/health/live`, случайные `MINIO_ROOT_USER`/`MINIO_ROOT_PASSWORD`) и
  передаёт `Storage:Endpoint/AccessKey/SecretKey/Bucket` в конфигурацию хоста;
  контейнер останавливается в `DisposeAsync`.
- Development startup: `EnsureBucketAsync` для `Storage:Bucket`
  (лог-событие 2034).

**Тесты:**
- Integration (`S3FileStorageTests`): ensure bucket идемпотентен; put → get →
  совпадение байтов; get отсутствующего ключа → null; presigned URL
  скачивается обычным `HttpClient` и возвращает содержимое; delete идемпотентен
  (после удаления get → null); `SetPrefixExpirationAsync` не бросает и
  сохраняет правило (если Silo отдаёт lifecycle configuration — проверить
  наличие правила `reports/` со сроком 30 дней);
  ошибка подключения/неверный ключ → `StorageException` без секрета в тексте.
- Существующие интеграционные тесты проходят с новым контейнером в `ApiFactory`.

- [ ] **Step 1: Write failing S3 storage integration tests and add Silo to ApiFactory**
- [ ] **Step 2: Implement StorageOptions, IFileStorage, S3FileStorage and DI; green**
- [ ] **Step 3: Add Development ensure-bucket and config; update existing tests if needed**
- [ ] **Step 4: Run full tests, format check and commit**

---

### Task 4: XLSX Report Builder (ClosedXML)

**Files:**
- Modify: `backend/Directory.Packages.props` (`ClosedXML`),
  `backend/src/MpAnalytics.Infrastructure/MpAnalytics.Infrastructure.csproj`
- Create: `backend/src/MpAnalytics.Core/Reports/{ReportDocument,IReportExporter}.cs`
- Create: `backend/src/MpAnalytics.Infrastructure/Reports/XlsxReportExporter.cs`
- Create: `backend/tests/MpAnalytics.UnitTests/Reports/XlsxReportExporterTests.cs`

**Interfaces:**
- `ReportDocument(DateOnly From, DateOnly To, Marketplace? Marketplace,
  DateTimeOffset GeneratedAt, SummaryMetricsResult Metrics)`.
- `IReportExporter.Export(ReportDocument document)` → `byte[]` (XLSX).
- `XlsxReportExporter` (Infrastructure, singleton, ClosedXML):
  - Лист «Сводка»: заголовок, период (`дд.мм.гггг`), маркетплейс («Все»/WB/Ozon),
    дата формирования (МСК), таблица показателей (показатель, текущий период,
    предыдущий период): GMV заказанный, GMV выкупленный, Заказы, Выкупы, Отмены,
    Возвраты, Единиц заказано, Единиц выкуплено, Средний чек, COGS, Валовая
    прибыль, Маржинальность %, Единиц без себестоимости, COGS полная (да/нет),
    плюс разбивка по маркетплейсам WB/Ozon и примечание о недоступных
    показателях (комиссия, логистика, реклама и т.д. — нет данных).
  - Лист «По SKU»: колонки Маркетплейс, SKU, Название, Категория, Заказано ед.,
    GMV заказанный, Выкуплено ед., GMV выкупленный, Возвраты, COGS, Валовая
    прибыль, Маржинальность %, Ед. без себестоимости.
  - Лист «По дням»: Дата, GMV заказанный, GMV выкупленный, Заказы, Выкупы,
    Отмены, Возвраты, COGS, Валовая прибыль.
  - Лист «По категориям»: Категория, GMV заказанный, GMV выкупленный, Заказы,
    Выкупы, COGS, Валовая прибыль, Маржинальность %.
  - Деньги — числовой формат `#,##0.00`, проценты — `0.00`, даты — `dd.MM.yyyy`;
    только агрегаты; пустые строки не добавляются; названия маркетплейсов
    «WB»/«Ozon».

**Тесты:**
- Unit (`XlsxReportExporterTests`): экспорт модели с известными значениями;
  `XLWorkbook` открывает байты; порядок и имена листов; заголовки и ключевые
  значения «Сводка» (текущий/предыдущий период, маркетплейсы); строки «По SKU»,
  «По дням», «По категориям» (количество строк и значения); числовые ячейки
  действительно числа, маржинальность пустая при `null`; отсутствие данных →
  листы с заголовками и пустыми таблицами без исключений.

- [ ] **Step 1: Write failing unit tests for XlsxReportExporter**
- [ ] **Step 2: Add ClosedXML, implement ReportDocument/IReportExporter and XlsxReportExporter; green**
- [ ] **Step 3: Register exporter in DI; run tests and format check; commit**

---

### Task 5: Report Jobs, Pipeline, Reports API and Cleanup Service

**Files:**
- Create: `backend/src/MpAnalytics.Core/Reports/{ReportJob,ReportStatus,ReportJobRepository,ReportOptions,ReportResults,ReportService,ReportProcessor,ReportCleanupService}.cs`
- Create: `backend/src/MpAnalytics.Infrastructure/Persistence/{ReportJobRepository,Configurations/ReportJobConfiguration}.cs`
- Modify: `backend/src/MpAnalytics.Infrastructure/Persistence/AppDbContext.cs`,
  `backend/src/MpAnalytics.Infrastructure/Integrations/IntegrationsServiceCollectionExtensions.cs`,
  `backend/src/MpAnalytics.Infrastructure/Reports/XlsxReportExporter.cs` (DI)
- Create: `backend/src/MpAnalytics.Infrastructure/Reports/ReportingServiceCollectionExtensions.cs`
  (`AddReporting(configuration)`: options `Reports`, repository, services, exporter)
- Create: migration `AddReportJobs` (EF Core)
- Create: `backend/src/MpAnalytics.Contracts/Reports/ReportContracts.cs`
- Create: `backend/src/MpAnalytics.Api/Reports/{ReportEndpoints,ReportResponseMapper,ReportJobDispatcher,ReportBackgroundWorker}.cs`
- Modify: `backend/src/MpAnalytics.Api/Program.cs` (DI, `AddReporting`,
  маппинг эндпоинтов, hosted worker),
  `backend/src/MpAnalytics.Api/Startup/DevelopmentDataInitializer.cs`
  (ensure bucket + lifecycle `reports/` с `Reports:RetentionDays`, закрытие
  брошенных report jobs, лог-событие 2095),
  `backend/src/MpAnalytics.Api/appsettings.json`,
  `backend/src/MpAnalytics.Api/appsettings.Development.json`
- Create: `backend/tests/MpAnalytics.UnitTests/Reports/{ReportJobTests,ReportServiceTests,ReportProcessorTests,ReportCleanupServiceTests}.cs`
- Create: `backend/tests/MpAnalytics.IntegrationTests/Reports/ReportEndpointsTests.cs`

**Interfaces:**
- Таблица `report_jobs` (миграция `AddReportJobs`): `id` (Guid v7), `type`
  varchar(32), `marketplace` varchar(16) nullable, `period_from` date,
  `period_to` date, `status` varchar(16), `object_key` text nullable,
  `file_name` text nullable, `size_bytes` bigint nullable, `error` text nullable,
  `requested_by` uuid nullable (без FK), `notify_chat_id` bigint nullable,
  `created_at` timestamptz, `started_at` timestamptz nullable, `completed_at`
  timestamptz nullable, `expires_at` timestamptz nullable, `delivered_at`
  timestamptz nullable, `delivery_error` text nullable; индексы
  `ix_report_jobs_created_at` (desc) и частичный/композитный по
  `(status, expires_at)` для очистки.
- `ReportStatus { Queued, Running, Succeeded, Failed, Expired }` (в БД
  `queued`/`running`/`succeeded`/`failed`/`expired`).
- `ReportJob`: `Create(type, marketplace, periodFrom, periodTo, requestedBy,
  notifyChatId, now)` (статус `queued`), `Start(now)`, `Complete(objectKey,
  fileName, sizeBytes, expiresAt, now)`, `Fail(error, now)`, `Expire(now)`,
  `RecordDelivery(now)`, `RecordDeliveryError(error)`; проверки переходов
  (`Start` только из `Queued`, `Complete`/`Fail` только из `Running`,
  `Expire` только из `Succeeded`).
- `ReportOptions` (секция `Reports`): `RetentionDays = 30`,
  `MaxPeriodDays = 366`, `DownloadUrlTtlHours = 24`,
  `BotMaxFileBytes = 20 * 1024 * 1024`, `Scheduling`:
  `DailyDigestCron = "0 0 9 * * ?"`, `WeeklyReportCron = "0 0 9 ? * 2"`,
  `ReportCleanupCron = "0 45 3 * * ?"`. Валидация на старте: положительные
  сроки/размеры, `MaxPeriodDays` ≤ 366, crons непустые.
- `IReportJobRepository`: `AddAsync`, `FindByIdAsync(id, ct)`,
  `ListRecentAsync(limit, ct)`, `FindExpiredAsync(now, ct)`,
  `FailAbandonedAsync(now, ct)` (переводит `queued`/`running` в `failed` с
  сообщением «Приложение перезапущено до формирования отчёта.»),
  `SaveChangesAsync(ct)`; при конфликте уникальности — не применимо.
- `ReportService`: `CreateAsync(ReportCreateRequest request, ct)` →
  `ReportCreateResult(ReportCreateStatus { Created, InvalidType, InvalidPeriod }, ReportJob?)`;
  тип по умолчанию `"summary"`, иначе `InvalidType`; период `from <= to`,
  длина ≤ `ReportOptions.MaxPeriodDays`; `GetAsync(id)`, `ListAsync(limit=50)`,
  `GetDownloadUrl(ReportJob job)` (presigned TTL из `DownloadUrlTtlHours`,
  только для `Succeeded` с `ObjectKey` и `ExpiresAt > now`, иначе null).
- `ReportProcessor.ProcessAsync(Guid jobId, CancellationToken ct)` →
  `ReportExecutionResult(Status { NotFound, Skipped, Succeeded, Failed },
  ReportJob? Job, byte[]? Content)`:
  - `Queued` → `Start(now)` → `SummaryMetricsService.GetSummaryAsync` →
    `ReportDocument(from, to, marketplace, now, summary)` →
    `IReportExporter.Export` → `IFileStorage.PutAsync` (ключ
    `reports/{yyyy}/{MM}/{id}.xlsx`, имя
    `report-summary-{from:yyyy-MM-dd}_{to:yyyy-MM-dd}.xlsx`, contentType
    OOXML) → `Complete(..., expiresAt = now + RetentionDays)` → `Succeeded`
    с `Content`;
  - любое исключение: `Fail("Не удалось сформировать отчёт.", now)`, сигнатура
    возвращает `Failed` (детали исключения логирует worker, в БД и ответы —
    только безопасное сообщение).
  - job не в `Queued` → `Skipped`/`NotFound` без побочных эффектов.
- `ReportCleanupService.CleanupAsync(CancellationToken ct)` →
  `ReportCleanupResult(int Expired, int Failed)`: для `Succeeded` с
  `ExpiresAt <= now` удаляет объект из `IFileStorage` и вызывает `Expire(now)`;
  ошибка удаления — счётчик `Failed`, job остаётся `Succeeded` для повтора.
- API (Bearer, `/api/v1/reports`):
  - `POST /api/v1/reports` `{ type?, marketplace?, dateFrom?, dateTo? }`
    (даты `yyyy-MM-dd`): дефолты `type="summary"`, `marketplace=null`,
    `dateTo = сегодня МСК`, `dateFrom = dateTo − 29 дней`; 202 + `Location:
    /api/v1/reports/{id}` + `ReportJobResponse`; 400 ProblemDetails «Неизвестный
    тип отчёта» / «Неизвестный маркетплейс» / «Некорректная дата» /
    «Некорректный период» / «Слишком большой период»; событие 2090.
  - `GET /api/v1/reports` → последние 50 `ReportJobResponse[]` (новые первыми);
  - `GET /api/v1/reports/{id:guid}` → 200 `ReportJobResponse` / 404 «Отчёт не
    найден»;
  - `ReportJobResponse`: `id`, `type`, `marketplace`, `periodFrom`, `periodTo`,
    `status`, `fileName`, `sizeBytes`, `downloadUrl` (presigned для
    `succeeded` до `expires_at`), `error`, `requestedBy`, `createdAt`,
    `startedAt`, `completedAt`, `expiresAt`, `deliveredAt`, `deliveryError`.
- `ReportJobDispatcher` (singleton, `Channel<Guid>`, `TryEnqueue`) и
  `ReportBackgroundWorker` (`BackgroundService`): dequeue → scope →
  `ReportProcessor.ProcessAsync`; логи 2091 (succeeded с `reportId`, `sizeBytes`,
  `durationMs`), 2092 (failed с `reportId` и безопасной ошибкой); при
  исключении — лог 2093 без чувствительных данных.
- Development startup: `IFileStorage.EnsureBucketAsync`,
  `SetPrefixExpirationAsync("reports/", Reports:RetentionDays)` (best-effort с
  предупреждением при отказе), `FailAbandonedAsync` для report jobs (лог 2095).

**Тесты:**
- Unit `ReportJobTests`: начальное состояние, переходы и запрет недопустимых
  переходов, `Expire`, `RecordDelivery`/`RecordDeliveryError`.
- Unit `ReportServiceTests` (фейковый репозиторий): создание валидного job
  (`requestedBy`, `notifyChatId`), дефолтный тип, `InvalidType`, `InvalidPeriod`
  (from > to, > MaxPeriodDays), `GetAsync`/`ListAsync`, `GetDownloadUrl`
  (succeeded/expired/failed/running/timing).
- Unit `ReportProcessorTests` (фейковые репозиторий, метрики, экспортер,
  storage): успех (статус, ключ, имя, размер, `ExpiresAt`, вызов put),
  экспортер бросает → `Failed` с безопасным сообщением, storage бросает →
  `Failed`, повторный вызов для `Succeeded` → `Skipped` без побочных эффектов,
  отсутствующий job → `NotFound`.
- Unit `ReportCleanupServiceTests`: просроченный succeeded удаляется и
  переходит в `Expired`, непросроченный не трогается, ошибка delete → `Failed`
  и статус сохраняется.
- Integration `ReportEndpointsTests`: 401; 404; `POST` → 202 + Location + job
  в `queued/running`, затем polling до `succeeded`; `sizeBytes > 0`;
  `downloadUrl` скачивается через `HttpClient` и является XLSX (открывается
  ClosedXML, 4 листа, заголовки); `GET /api/v1/reports` содержит созданный
  отчёт первым; валидации 400 с русскими `title`; `expiresAt` ≈ now + 30 дней;
  `ReportCleanupService.CleanupAsync` после просрочки (`ExpiresAt` сдвигается в
  БД) удаляет объект и переводит в `expired` (`downloadUrl == null`);
  mock-данные для отчёта — после полной WB+Ozon синхронизации.

- [ ] **Step 1: Write failing unit tests for ReportJob, ReportService, ReportProcessor and cleanup**
- [ ] **Step 2: Implement Core reports model/services and ReportOptions; green**
- [ ] **Step 3: Add EF configuration, repository, migration `AddReportJobs` and DI**
- [ ] **Step 4: Write failing integration tests for reports API and pipeline**
- [ ] **Step 5: Implement contracts, endpoints, dispatcher/worker and dev startup; green**
- [ ] **Step 6: Run full tests, format check and commit**

---

### Task 6: Telegram Bot Webhook, `/start`, `/summary`, `/report` and Report Delivery

**Files:**
- Modify: `backend/Directory.Packages.props` (`Telegram.Bot`),
  `backend/src/MpAnalytics.Infrastructure/MpAnalytics.Infrastructure.csproj`
- Modify: `backend/src/MpAnalytics.Core/Auth/Options/TelegramOptions.cs`
  (`WebhookSecret`, `ApiBaseUrl`)
- Modify: `backend/src/MpAnalytics.Api/Auth/AuthServiceCollectionExtensions.cs`
  (валидация `WebhookSecret` обязателен в Production, `ApiBaseUrl` — абсолютный
  URL при наличии)
- Create: `backend/src/MpAnalytics.Core/Bot/{TelegramIncomingUpdate,TelegramMessageSplitter,BotCommandResult,SummaryTextFormatter,ITelegramMessenger,TelegramApiException,TelegramBotService,ReportDeliveryService}.cs`
- Create: `backend/src/MpAnalytics.Infrastructure/Telegram/{TelegramBotMessenger,TelegramServiceCollectionExtensions}.cs`
- Create: `backend/src/MpAnalytics.Api/Bot/{TelegramUpdateDispatcher,TelegramWebhookEndpoints,TelegramUpdateWorker}.cs`
- Modify: `backend/src/MpAnalytics.Api/Reports/ReportBackgroundWorker.cs`
  (после `Succeeded` с `NotifyChatId != null` — `ReportDeliveryService`, логи
  2096–2098), `backend/src/MpAnalytics.Api/Program.cs`
- Modify: `backend/src/MpAnalytics.Api/appsettings.json`,
  `backend/src/MpAnalytics.Api/appsettings.Development.json`
  (`Telegram:WebhookSecret = "dev-webhook-secret-not-for-production"`)
- Modify: `backend/tests/MpAnalytics.IntegrationTests/{ApiFactory,TestConfiguration}.cs`
  (WireMock Bot API, `Telegram:ApiBaseUrl`, `Telegram:WebhookSecret`)
- Create: `backend/tests/MpAnalytics.UnitTests/Bot/{TelegramMessageSplitterTests,SummaryTextFormatterTests,TelegramBotServiceTests,ReportDeliveryServiceTests}.cs`
- Create: `backend/tests/MpAnalytics.IntegrationTests/Bot/TelegramWebhookTests.cs`
- Modify: `backend/tests/MpAnalytics.IntegrationTests/Sync/SyncLoggingTests.cs`
  (или создать `Bot/TelegramLoggingTests.cs`) — проверить отсутствие секретов и
  идентификаторов Telegram в логах.

**Interfaces:**
- `TelegramOptions`: `WebhookSecret` (string, по умолчанию `""`), `ApiBaseUrl`
  (string?, по умолчанию `null` → `https://api.telegram.org`).
- `TelegramIncomingUpdate(long UpdateId, long ChatId, long UserId, string? Text)`.
- `TelegramMessageSplitter.Split(string text, int maxLength = 4096)` →
  `IReadOnlyList<string>`: сначала режет по `\n\n`, затем по `\n`, затем по
  пробелам, длинные фрагменты — жёстко; пустых чанков нет.
- `ITelegramMessenger`: `Task SendMessageAsync(long chatId, string text,
  CancellationToken ct)`; `Task SendDocumentAsync(long chatId, string fileName,
  byte[] content, string? caption, CancellationToken ct)`; при ошибке —
  `TelegramApiException` (Core) с безопасным сообщением и `int? StatusCode`
  (без токена и URL).
- `TelegramBotMessenger` (Infrastructure, singleton): создаёт `TelegramBotClient`
  с `TelegramBotClientOptions(botToken, baseUrl)`; отправляет через
  `SendMessage` (по чанкам из `TelegramMessageSplitter`) и `SendDocument`
  (`InputFile.FromStream`); ретраи до 3 попыток с задержкой на 429/5xx/сетевые
  ошибки/таймауты, без ретрая на 400/401/403; любые исключения Telegram.Bot
  перехватываются и заменяются `TelegramApiException` (внутренние сообщения с
  URL токена не пробрасываются и не логируются).
- `TelegramBotService.HandleAsync(TelegramIncomingUpdate update, CancellationToken ct)`
  → `BotCommandResult(TelegramBotOutcome { Handled, Unauthorized, Ignored }, string?
  Command)`:
  - пользователь ищется по `allowed_users.telegram_user_id` (активный); не
    найден/неактивен → `Unauthorized` без ответа;
  - команда выделяется из первого слова (`/summary@vladawbbot` → `summary`);
  - `/start`, `/help` → приветствие и список команд (`/summary [дней]` —
    сводка, по умолчанию 7; `/report [дней]` — XLSX-отчёт файлом, по умолчанию
    30);
  - `/summary [дней]` (1..90) → `SummaryMetricsService.GetSummaryAsync` за
    период, заканчивающийся сегодняшним днём МСК, `SummaryTextFormatter.Format`
    → `ITelegramMessenger.SendMessageAsync`;
  - `/report [дней]` (1..90) → `ReportService.CreateAsync` (`type=summary`,
    `requestedBy = allowedUser.Id`, `notifyChatId = update.ChatId`) и
    подтверждение «Формирую XLSX-отчёт за …»;
  - неверные дни → понятное сообщение об ошибке; неизвестная команда →
    подсказка со списком команд; свободный текст → краткая подсказка;
  - `SummaryTextFormatter.Format(SummaryMetricsResult summary)`: период
    `дд.мм.гггг – дд.мм.гггг`, GMV заказанный/выкупленный, заказы, выкупы,
    отмены, возвраты, средний чек, COGS, валовая прибыль, маржинальность,
    сравнение с предыдущим периодом (изменение в %), строки по WB/Ozon,
    предупреждение «COGS неполная: N ед. без себестоимости» при
    `UnitsWithoutCost > 0`; суммы в ₽ с разделителями тысяч (ru-RU).
- `ReportDeliveryService.DeliverAsync(ReportJob job, byte[] content, ct)` →
  `ReportDeliveryOutcome { Skipped, DeliveredFile, DeliveredLink, Failed }`:
  только для `Succeeded` с `NotifyChatId`; если `content.LongLength <=
  BotMaxFileBytes` — `SendDocumentAsync` (caption с периодом) и
  `RecordDelivery(now)`; при `TelegramApiException` или превышении размера —
  `SendMessageAsync` с presigned URL (TTL `DownloadUrlTtlHours`) и
  `RecordDelivery(now)`; если и ссылка не отправилась — `RecordDeliveryError`
  безопасным сообщением, `Failed`.
- Webhook `POST /telegram/webhook` (AllowAnonymous):
  - заголовок `X-Telegram-Bot-Api-Secret-Token` сравнивается constant-time
    (сравнение SHA-256 значений) с `TelegramOptions.WebhookSecret`; нет/неверен
    → 401 «Неверный секрет вебхука» (без логирования присланного значения);
  - невалидный JSON → 400; обновления без `message.from.id`/`message.chat.id`
    (например `callback_query`) → 200 без обработки;
  - валидное сообщение → `TelegramUpdateDispatcher.TryEnqueue` и 200 OK;
    событие 2110 «Telegram webhook update queued» (без текста, id и chat id).
- `TelegramUpdateWorker` (`BackgroundService`): обрабатывает очередь в scope;
  логи 2111 (Handled: `command`, `allowedUserId`), 2112 (Unauthorized),
  2113 (Ignored), 2114 (ошибка обработки: `reportId`/команда и безопасное
  сообщение, без стектрейса с секретами; исключение TelegramBotMessenger уже
  безопасное).

**Тесты:**
- Unit `TelegramMessageSplitterTests`: короткий текст не режется, длинный
  режется на чанки ≤ 4096 с приоритетом переносов, жёсткий разрез длинного
  токена, нет пустых чанков.
- Unit `SummaryTextFormatterTests`: содержит период, суммы/показатели,
  сравнение %, строки WB/Ozon, предупреждение о неполной COGS, корректное
  отсутствие маржи при нулевой выручке.
- Unit `TelegramBotServiceTests` (фейковые allowlist/summary/report/messenger):
  unauthorized → без отправки; `/start`, `/help`; `/summary` (период 7 дней),
  `/summary 14`, `/summary@bot`, неверные дни; `/report` (30 дней, `notifyChatId`
  и `requestedBy`), `/report 14`, неверные дни; неизвестная команда; свободный
  текст; неактивный пользователь.
- Unit `ReportDeliveryServiceTests`: файл ≤ 20 МиБ → `sendDocument` и
  `DeliveredAt`; ошибка `sendDocument` → fallback-ссылка и `DeliveredAt`;
  файл > 20 МиБ → ссылка без `sendDocument`; обе ошибки → `DeliveryError` и
  `Failed`; без `notify_chat_id`/не succeeded → `Skipped`.
- Integration `TelegramWebhookTests` (ApiFactory + WireMock Bot API):
  неверный/отсутствующий секрет → 401 и ни одного запроса к Bot API;
  невалидный JSON → 400; `/start` → WireMock получает `sendMessage` с
  командами; `/summary` → `sendMessage` с текстом сводки; `/report 7` → 200,
  отчёт доходит до `succeeded`, WireMock получает `sendDocument` с
  `report-summary-...xlsx`, `deliveredAt` заполнен; неизвестный `from.id` →
  запросов к Bot API нет; `/summary` при ответе Bot API 500 (после ретраев) →
  сообщение не падает и логи не содержат токен/секрет/telegram id.
- Integration `TelegramLoggingTests` (или расширение `SyncLoggingTests`):
  после вебхука `/start` и `/summary` в перехваченных логах нет bot token,
  webhook secret, текста сообщения, `chat_id` и `telegram_user_id`.

- [ ] **Step 1: Write failing unit tests for splitter, formatter, bot service and delivery**
- [ ] **Step 2: Add Telegram options validation and Core bot types/services; green**
- [ ] **Step 3: Implement TelegramBotMessenger (Telegram.Bot) and DI; WireMock unit-level check via ApiFactory config**
- [ ] **Step 4: Write failing integration tests for webhook, commands and delivery**
- [ ] **Step 5: Implement dispatcher, webhook endpoint, worker and report delivery hook; green**
- [ ] **Step 6: Run full tests, format check and commit**

---

### Task 7: Scheduled Digest, Weekly Report and Report Cleanup Jobs

**Files:**
- Create: `backend/src/MpAnalytics.Core/Bot/TelegramDigestService.cs`
- Modify: `backend/src/MpAnalytics.Core/Auth/IAllowlistRepository.cs`
  (`ListActiveWithTelegramUserIdAsync`) и
  `backend/src/MpAnalytics.Infrastructure/Persistence/AllowedUserRepository.cs`
- Modify: `backend/src/MpAnalytics.Core/Reports/ReportOptions.cs`
  (если `Scheduling` ещё не добавлен — добавить)
- Create: `backend/src/MpAnalytics.Jobs/Reports/{DailyDigestJob,WeeklyReportJob,ReportCleanupJob}.cs`
- Modify: `backend/src/MpAnalytics.Jobs/Sync/{SyncSchedulerHostedService,SyncScheduling,JobsServiceCollectionExtensions}.cs`
- Modify: `backend/src/MpAnalytics.Jobs/MpAnalytics.Jobs.csproj` (если нужна
  ссылка на Core/Infrastructure — уже есть)
- Modify: `backend/src/MpAnalytics.Infrastructure/Reports/ReportingServiceCollectionExtensions.cs`
  (регистрация `TelegramDigestService`)
- Modify: `backend/tests/MpAnalytics.UnitTests/Sync/SyncSchedulerTests.cs`
- Create: `backend/tests/MpAnalytics.UnitTests/Bot/TelegramDigestServiceTests.cs`
- Create: `backend/tests/MpAnalytics.UnitTests/Sync/ReportsSchedulingTests.cs`

**Interfaces:**
- `IAllowlistRepository.ListActiveWithTelegramUserIdAsync(ct)` →
  `IReadOnlyList<AllowedUser>` (активные, `telegram_user_id != null`).
- `TelegramDigestService`:
  - `SendDailyDigestAsync(ct)` → `int sent`: период — предыдущий день МСК
    (сегодня МСК − 1); сводка считается один раз; текст с заголовком «Дайджест
    за {дд.мм.гггг}» + `SummaryTextFormatter`; отправка каждому активному
    получателю; ошибка одному получателю (`TelegramApiException`) не прерывает
    остальных; возвращает число успешных отправок;
  - `ScheduleWeeklyReportsAsync(ct)` → `int created`: период — прошлая полная
    неделя (понедельник–воскресенье) относительно сегодняшнего дня МСК; для
    каждого получателя создаёт `ReportJob` через `ReportService.CreateAsync`
    (`type=summary`, `requestedBy = user.Id`, `notifyChatId = user.TelegramUserId`)
    и возвращает число созданных job; исключение по одному получателю не
    прерывает цикл (job не создан → пропуск).
- Quartz jobs:
  - `DailyDigestJob` (ключ `daily-digest`) → `TelegramDigestService.SendDailyDigestAsync`;
    лог 2120 «Daily digest finished: sent={Sent}»;
  - `WeeklyReportJob` (ключ `weekly-report`) → `ScheduleWeeklyReportsAsync`;
    лог 2121 «Weekly reports queued: count={Count}»;
  - `ReportCleanupJob` (ключ `report-cleanup`) → `ReportCleanupService.CleanupAsync`;
    лог 2122 «Report cleanup finished: expired={Expired}, failed={Failed}».
  - `SyncSchedulerHostedService` планирует 8 job'ов: 5 существующих +
    `daily-digest` (`Reports:Scheduling:DailyDigestCron`), `weekly-report`
    (`Reports:Scheduling:WeeklyReportCron`), `report-cleanup`
    (`Reports:Scheduling:ReportCleanupCron`); таймзона — из
    `Sync:Scheduling:TimeZone`; `Sync:Scheduling:Enabled=false` отключает все
    8; валидация новых cron при старте (`SyncScheduling.Validate` или
    `ReportsScheduling.Validate`; невалидный cron → `InvalidOperationException`).
  - `JobsServiceCollectionExtensions` регистрирует 3 новых job'а transient.

**Тесты:**
- Unit `TelegramDigestServiceTests` (фейковые репозитории/сводка/отчёты/
  messenger): дайджест за предыдущий день МСК всем получателям; пустой список
  → 0 и нет отправок; ошибка одному → остальные получили, счётчик верный;
  недельный отчёт — период прошлой недели (проверить для четверга и
  понедельника), по job на получателя с `notifyChatId`; пустой список → 0.
- Unit `ReportsSchedulingTests`: `CronExpression` для `DailyDigestCron` даёт
  09:00 МСК ежедневно; `WeeklyReportCron` — понедельник 09:00 МСК; валидация
  отклоняет невалидный cron; `Timezone` из SyncOptions.
- Unit `SyncSchedulerTests`: обновить до 8 job-ключей; триггеры
  `daily-digest`, `weekly-report`, `report-cleanup` вызывают фейковые
  `TelegramDigestService`/`ReportCleanupService`; disabled-режим не резолвит
  Quartz (существующий тест).

- [ ] **Step 1: Write failing unit tests for digest service and scheduling**
- [ ] **Step 2: Implement ListActiveWithTelegramUserIdAsync and TelegramDigestService; green**
- [ ] **Step 3: Implement Quartz jobs, scheduler wiring and options validation; green**
- [ ] **Step 4: Run full tests, format check and commit**

---

### Task 8: Documentation and Verification

**Files:**
- Create: `docs/adr/0006-metrics-reports-s3-bot.md`
- Modify: `docs/adr/README.md`, `README.md`, `CHANGELOG.md`,
  `docs/tasks/sprint-3.md`, `docs/metrics.md` (актуализировать статусы),
  `scripts/seed-demo.sh` (печать P&L-сводки и создание отчёта в демо)

- [ ] **Step 1: Write ADR 0006 (семантические метрики и MSK-периоды, P&L без
  выдуманных финансов, S3-хранилище и lifecycle, отчёты и presigned URL,
  Telegram-бот/webhook/доставка, расписание, ограничения)**
- [ ] **Step 2: Update README (эндпоинты dashboard/metrics/reports/webhook,
  конфиг Storage/Reports/Telegram, демо, ограничения спринта 3), CHANGELOG,
  ADR index**
- [ ] **Step 3: Run full verification**
  - `dotnet restore backend/MpAnalytics.sln`
  - `dotnet build backend/MpAnalytics.sln -c Release`
  - `dotnet test backend/MpAnalytics.sln -c Release --no-build`
  - `dotnet format backend/MpAnalytics.sln --verify-no-changes`
  - `dotnet ef migrations has-pending-model-changes --project backend/src/MpAnalytics.Infrastructure --startup-project backend/src/MpAnalytics.Api --no-build --configuration Release`
  - `docker compose config --quiet`
- [ ] **Step 4: Demonstrate on local Postgres + Silo (Docker): seed WB+Ozon mock
  data + mock costs, `GET /api/v1/dashboard/summary`, create XLSX-report via
  API and download by presigned URL, exercise `POST /telegram/webhook` for
  `/start`, `/summary`, `/report` against a local Bot API mock (Telegram:ApiBaseUrl),
  verify S3 object in Silo and logs without secrets; stop API/containers**
- [ ] **Step 5: Update checkboxes and commit**

---

## Out of Scope for Sprint 3

- Импорт себестоимости XLSX/1С и UI ручного ввода COGS (спринт 7); в спринте 3 —
  API, модель и dev-seed.
- Финансовые отчёты/транзакции WB и Ozon: комиссия, логистика, хранение,
  эквайринг, удержания, штрафы, ДРР, ROAS, net revenue, contribution margin —
  помечаются как недоступные до синхронизации финансов и рекламы (спринты 5/7).
- Воронка, реклама, отзывы/вопросы, поиск, возвраты Ozon, поставки, цены
  конкурентов, ABC/XYZ, OOS/days of cover — дашборды спринтов 5 и 7.
- Команды бота `/ask`, `/alerts`, `/sync`, `/settings`, inline-кнопки и приём
  файлов (спринт 6+); `setWebhook`/`deleteWebhook` — регистрация вебхука
  вручную/при деплое (туннель появится позже).
- UI Mini App (дашборды, отчёты, настройки) — спринт 4; AI-слой — спринт 6.
- Аутентификация S3 через IAM-роли, мультибакетность, CDN — вне спринта.
- Материализованные витрины/metrics marts: в спринте 3 агрегация выполняется в
  Core по минимальным проекциям фактов за период; оптимизация под большие
  объёмы — при необходимости позже.

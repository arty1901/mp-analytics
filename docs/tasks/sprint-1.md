# Sprint 1 Implementation Plan — Wildberries Connector

> **For agentic workers:** REQUIRED SUB-SKILL: use `executing-plans` to
> implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for
> tracking.

**Статус:** реализовано 2026-12-27 в ветке `feat/sprint-1-wb-connector`; итог —
в `CHANGELOG.md`, решения — в ADR 0004.

**Goal:** коннектор Wildberries с шифрованным хранением токена, каталогом,
ценами, остатками, заказами/продажами, журналом `sync_runs`, raw-слоем и
mock-режимом. В Development после ручной синхронизации в БД лежат данные WB
за 30 дней.

**Architecture:** абстракция `IWbClient` в `MpAnalytics.Core`, две реализации в
`MpAnalytics.Infrastructure`: HTTP-клиент (`LiveWbClient`) и детерминированный
генератор фикстур (`MockWbClient`); выбор режима — конфигом
`Integrations:Wb:Mode`. Оркестрация синхронизации — `WbSyncRunner` в
Infrastructure; расписание — Quartz-задачи в `MpAnalytics.Jobs`; HTTP-слой —
тонкие эндпоинты в `MpAnalytics.Api`. Токен WB хранится только в
зашифрованном виде (AES-256-GCM) в `accounts.encrypted_credentials`.

**Tech Stack:** .NET 10, EF Core 10 + Npgsql, Quartz.NET 3.22,
WireMock.Net 2.x (тесты HTTP-клиента), xUnit, Testcontainers.

**Spec:** `docs/PLAN.md` (v1.1), FR-2.1–2.3, FR-4.1–4.4, раздел 5.1.

## Global Constraints

- План спринта 1: `токен, каталог, цены, остатки, заказы/продажи, sync_runs;
  mock-режим`; результат — данные WB за 30 дней в БД.
- Схема — через EF Core миграцию: `accounts`, `products`, `prices_snapshot`,
  `stocks_snapshot`, `orders`, `order_items`, `sales`, `sync_runs`,
  `raw_payloads`. Имена таблиц/колонок — snake_case; ID — `Guid` v7; деньги —
  `numeric(18,2)`; проценты — `numeric(8,2)`; время — `timestamptz` UTC.
- Все таблицы данных привязаны к `account_id` (NFR-9: второй кабинет/маркетплейс
  добавляется без переделки схемы).
- Токены WB/Ozon и прочие секреты не логируются и не возвращаются из API.
  Шифрование at rest: AES-256-GCM, ключ `Security:TokenEncryptionKey` (base64,
  32 байта); в Production обязателен и задаётся через окружение; в Development
  допускается явно помеченный фиктивный ключ.
- `initData`, JWT, токены, username и Telegram ID не попадают в логи; логируем
  только внутренние ID, стадии, счётчики и причины ошибок.
- Синхронизация идемпотентна: upsert по естественным ключам; заголовок заказа
  пересчитывается из позиций. Защита от параллельного запуска — уникальный
  частичный индекс `sync_runs(account_id) WHERE status = 'running'`.
- Raw-слой: сырые ответы API сохраняются в `raw_payloads` (jsonb) с
  `expires_at = fetched_at + 90 дней`; очистка — Quartz-задача.
- Расписание (Quartz, МСК): полная синхронизация раз в сутки (по умолчанию
  03:00), заказы/остатки — каждые 30 минут в рабочие часы (09:00–21:00);
  расписание отключается конфигом (`Sync:Scheduling:Enabled`).
- Mock-режим детерминирован относительно `TimeProvider` и покрывает 30 дней;
  mock-клиент реализует тот же контракт, что и live-клиент (пагинация,
  фильтрация по `lastChangeDate`).
- Live-клиент: заголовок `Authorization: <token>` без `Bearer`, rate limiting
  по методам, retry/backoff на 429/5xx/сетевые ошибки с учётом `Retry-After`,
  пагинация карточек и цен; ошибки — `WbApiException` без токена в сообщении.
- TDD: сначала падающий тест, затем минимальная реализация. Каждая задача
  заканчивается зелёными тестами и отдельным коммитом.
- Агент не коммитит и не пушит в `main`; пуш и merge — только по явному
  разрешению человека.

## Review Focus

1. Токен WB никогда не попадает в БД в открытом виде, в ответы API и в логи;
   замена/удаление токена работают без раскрытия сохранённого значения.
2. Защита от параллельных синхронизаций: второй запуск (API или Quartz)
   получает отказ/пропуск, в БД не появляется двух `running`-запусков; после
   рестарта процесса «зависшие» запуски закрываются как `failed`.
3. Идемпотентность: повторная синхронизация не плодит дубликаты товаров,
   заказов, позиций и продаж; обновления заказов (отмена) и продаж (возврат
   `R...`/`isStorno`) корректно перезаписывают существующие строки.
4. Mock-режим создаёт реалистичный набор за 30 дней, с несколькими складами,
   отменами, возвратами и нулевыми остатками; результаты детерминированы.
5. Live-клиент не ретраит 401/403, уважает `Retry-After`, не логирует токен,
   корректно обрабатывает пагинацию и пустые ответы.
6. Сырые ответы сохраняются в raw-слой с TTL 90 дней и очищаются по расписанию.

---

### Task 1: Domain Model, EF Schema and Migration

**Files:**
- Create: `backend/src/MpAnalytics.Core/Accounts/{Marketplace,Account,IAccountRepository,ISecretProtector,SecurityOptions}.cs`
- Create: `backend/src/MpAnalytics.Core/Catalog/{Product,PriceSnapshot,StockSnapshot}.cs`
- Create: `backend/src/MpAnalytics.Core/Orders/{Order,OrderItem}.cs`
- Create: `backend/src/MpAnalytics.Core/Sales/Sale.cs`
- Create: `backend/src/MpAnalytics.Core/Sync/{SyncRun,SyncRunStatus,SyncRunType,SyncTrigger,SyncCounts,ISyncRunRepository}.cs`
- Create: `backend/src/MpAnalytics.Core/Raw/{RawPayload,IRawPayloadRepository}.cs`
- Create: `backend/src/MpAnalytics.Infrastructure/Persistence/Configurations/{Account,Product,PriceSnapshot,StockSnapshot,Order,OrderItem,Sale,SyncRun,RawPayload}Configuration.cs`
- Create: `backend/src/MpAnalytics.Infrastructure/Persistence/Migrations/*_AddWbIntegration.cs`
- Modify: `AppDbContext.cs`
- Create: `backend/tests/MpAnalytics.UnitTests/Accounts/AccountTests.cs`
- Create: `backend/tests/MpAnalytics.UnitTests/Sync/SyncRunTests.cs`

**Interfaces:**
- `Account`: `Create(marketplace, name, now)`, `SetCredentials(encryptedCredentials, now)`,
  `RemoveCredentials(now)`, `HasCredentials`; поля `EncryptedCredentials`,
  `CredentialsUpdatedAt`, `IsActive`.
- `IAccountRepository`: `FindDefaultAsync(marketplace, ct)`, `FindByIdAsync(id, ct)`,
  `GetOrCreateDefaultAsync(marketplace, now, ct)`, `SaveAsync(account, ct)`.
- `ISecretProtector`: `string Protect(string plaintext)`,
  `bool TryUnprotect(string protectedValue, out string plaintext)`.
- `Product`: `Create(...)`, `UpdateDetails(vendorCode, barcodes, title, brand, category, now)`;
  естественный ключ `(account_id, marketplace, external_id)`.
- `PriceSnapshot` — уникальность `(product_id, captured_at)`;
  `StockSnapshot` — `(product_id, warehouse_name, captured_at)`.
- `Order` — уникальность `(account_id, external_id)`; `OrderItem` —
  `(order_id, external_id)` и `(account_id, external_id)`.
- `Sale` — уникальность `(account_id, external_id)`.
- `SyncRun`: `Start(accountId, type, trigger, now)`, `Complete(counts, now)`,
  `Fail(errorMessage, counts, now)`, `FailAbandoned(now)`; статусы
  `running`/`succeeded`/`failed`; типы `full`/`orders_stocks`; триггеры
  `manual`/`scheduled`; частичный уникальный индекс на `account_id` при
  `status = 'running'`.
- `RawPayload`: `Create(accountId, syncRunId, endpoint, requestKey, payload,
  fetchedAt, expiresAt)`; `payload` — `jsonb`.
- `IRawPayloadRepository`: `DeleteExpiredAsync(now, ct)`.

- [x] **Step 1: Write failing unit tests for Account and SyncRun entities**
- [x] **Step 2: Implement entities and repository interfaces**
- [x] **Step 3: Add EF configurations and DbSets**
- [x] **Step 4: Generate migration `AddWbIntegration` and verify model in sync**
- [x] **Step 5: Run unit tests and commit**

---

### Task 2: Secret Protection, WB Token Service and Settings API

**Files:**
- Create: `backend/src/MpAnalytics.Infrastructure/Security/AesGcmSecretProtector.cs`
- Create: `backend/src/MpAnalytics.Core/Accounts/{WbTokenService,WbTokenResults,WbCredentialsCodec}.cs`
- Create: `backend/src/MpAnalytics.Infrastructure/Persistence/AccountRepository.cs`
- Create: `backend/src/MpAnalytics.Contracts/Wb/WbTokenContracts.cs`
- Create: `backend/src/MpAnalytics.Api/Wb/WbSettingsEndpoints.cs`
- Create: `backend/tests/MpAnalytics.UnitTests/Security/AesGcmSecretProtectorTests.cs`
- Create: `backend/tests/MpAnalytics.UnitTests/Accounts/WbTokenServiceTests.cs`
- Create: `backend/tests/MpAnalytics.IntegrationTests/WbTokenEndpointsTests.cs`
- Modify: `appsettings.json`, `appsettings.Development.json`, `TestConfiguration.cs`

**Interfaces:**
- `AesGcmSecretProtector`: AES-256-GCM, случайный nonce 12 байт, формат
  `v1.<base64(nonce|tag|ciphertext)>`; tamper/чужой ключ → `TryUnprotect`
  возвращает `false`; открытый текст не содержится в шифротексте.
- `WbCredentialsCodec`: JSON `{"token":"..."}`.
- `WbTokenService`: `SetTokenAsync(token?, ct)` → `Updated | EmptyToken | Rejected`
  (пустой токен → `EmptyToken`; `IWbClient.ValidateTokenAsync` вернул `false` →
  `Rejected`, существующий токен не меняется; успех — шифрует, создаёт/обновляет
  дефолтный WB-аккаунт); `GetStatusAsync(ct)`; `RemoveTokenAsync(ct)`
  (идемпотентно, снимает креды и деактивирует аккаунт).
- HTTP (все требуют Bearer, иначе 401):
  - `GET /api/v1/settings/wb/token` → `{ configured, isActive, updatedAt }`;
  - `PUT /api/v1/settings/wb/token` `{ token }` → 200 статус;
    пустой → 400; отклонённый → 400 ProblemDetails; недоступность WB → 502;
  - `DELETE /api/v1/settings/wb/token` → 204.
- Конфиг `Security:TokenEncryptionKey`: base64 32 байта; в Production
  обязателен; в Development задан явно помеченным placeholder-ключом.

- [x] **Step 1: Write failing unit tests for protector and token service**
- [x] **Step 2: Implement protector, codec, service, repository, options**
- [x] **Step 3: Write failing integration tests for settings endpoints**
- [x] **Step 4: Implement endpoints and DI wiring**
- [x] **Step 5: Run tests and commit**

---

### Task 3: WB Client Abstraction, Live Client and Mock Mode

**Files:**
- Create: `backend/src/MpAnalytics.Core/Wb/{IWbClient,WbModels,WbOptions,WbApiException}.cs`
- Create: `backend/src/MpAnalytics.Infrastructure/Integrations/Wb/{LiveWbClient,WbHttpExecutor,WbRateLimiter,MockWbClient,WbIntegrationServiceCollectionExtensions}.cs`
- Create: `backend/tests/MpAnalytics.UnitTests/Wb/MockWbClientTests.cs`
- Create: `backend/tests/MpAnalytics.IntegrationTests/Wb/LiveWbClientTests.cs` (WireMock)
- Modify: `Directory.Packages.props`, `MpAnalytics.IntegrationTests.csproj`

**Interfaces:**
- `IWbClient`:
  - `Task<bool> ValidateTokenAsync(token, ct)` — `GET {common}/ping`;
  - `Task<WbCardsPage> GetCardsAsync(token, WbCardsCursor? cursor, limit, ct)` —
    `POST {content}/content/v2/get/cards/list`;
  - `Task<WbPricesPage> GetPricesAsync(token, offset, limit, ct)` —
    `GET {prices}/api/v2/list/goods/filter`;
  - `Task<WbDataPage<WbStock>> GetStocksAsync(token, dateFrom, ct)` —
    `GET {statistics}/api/v1/supplier/stocks`;
  - `Task<WbDataPage<WbOrder>> GetOrdersAsync(token, dateFrom, ct)` —
    `GET {statistics}/api/v1/supplier/orders`;
  - `Task<WbDataPage<WbSale>> GetSalesAsync(token, dateFrom, ct)` —
    `GET {statistics}/api/v1/supplier/sales`.
  - Каждая страница/ответ содержит `RawJson` для raw-слоя.
- `WbOptions` (`Integrations:Wb`): `Mode` (`Mock`/`Live`), базовые URL хостов,
  таймаут, `MaxRetries`, `RetryBaseDelay`, размеры страниц, лимиты запросов
  в минуту по методам (cards/prices/stocks/orders/sales).
- `LiveWbClient`: header `Authorization: <token>`; retry на 429/5xx/сетевые
  ошибки и таймауты (не ретраит 401/403/400); `Retry-After`; rate limiter по
  методам; парсинг ответов WB (включая варианты формата цены) в модели.
- `MockWbClient`: 12 товаров, 3 склада, детерминированные остатки/цены,
  заказы и продажи за окно до 30 дней с отменами и возвратами (`R...`,
  `isStorno`); фильтрация по `lastChangeDate >= dateFrom`; пагинация карточек
  и цен.

**Тесты:**
- Unit (mock): детерминированность; пагинация карточек/цен без потерь и
  дублей; фильтр по `dateFrom`; 30-дневное окно содержит заказы и продажи;
  есть отмены, возвраты, нулевые остатки; `RawJson` валиден.
- Integration (WireMock): заголовок авторизации и тело/параметры запросов;
  пагинация по курсору и offset; парсинг всех пяти ответов; retry после
  429/500; `Retry-After`; отсутствие retry на 401 → `ValidateTokenAsync`
  возвращает `false`; 403 → `false`; прочие ошибки → `WbApiException` без
  токена в сообщении.
- Integration: эндпоинты `/api/v1/settings/wb/token` (шифрование в БД, замена,
  удаление, 400/502, 401) — `WbTokenEndpointsTests`.

- [x] **Step 1: Write failing unit tests for MockWbClient**
- [x] **Step 2: Implement IWbClient models, options and MockWbClient; green**
- [x] **Step 3: Write failing WireMock tests for LiveWbClient**
- [x] **Step 4: Implement LiveWbClient, rate limiter and DI switch; green**
- [x] **Step 5: Commit**

---

### Task 4: Synchronization Core, 30-Day Backfill and Sync API

**Files:**
- Create: `backend/src/MpAnalytics.Core/Sync/{SyncOptions,SyncStartResult,IWbSyncRunner,SyncStatus,ISyncStatusService}.cs`
- Create: `backend/src/MpAnalytics.Infrastructure/Persistence/{SyncRunRepository,SyncStatusService,RawPayloadRepository}.cs`
- Create: `backend/src/MpAnalytics.Infrastructure/Sync/{WbSyncRunner,WbSyncWindow}.cs`
- Create: `backend/src/MpAnalytics.Contracts/Sync/SyncContracts.cs`
- Create: `backend/src/MpAnalytics.Api/Sync/{SyncEndpoints,SyncRunQueue,SyncBackgroundWorker}.cs`
- Modify: `Program.cs`, `Startup/DevelopmentDataInitializer.cs`,
  `Core/Auth/Options/DevOptions.cs`, `appsettings*.json`
- Create: `scripts/seed-demo.sh`
- Create: `backend/tests/MpAnalytics.UnitTests/Sync/{SyncCountsTests,SyncWindowTests}.cs`
- Create: `backend/tests/MpAnalytics.IntegrationTests/Sync/{SyncEndpointsTests,SyncConcurrencyTests,SyncLoggingTests}.cs`

**Interfaces:**
- `IWbSyncRunner`:
  - `StartAsync(type, trigger, ct)` → `Started | NotConfigured | AlreadyRunning`;
  - `ExecuteAsync(runId, ct)` — выполняет запуск, обновляет `sync_runs`;
  - `RunNowAsync(type, trigger, ct)` — старт + синхронное выполнение (для Quartz).
- Окно заказов/продаж: первый запуск — `now - InitialBackfillDays` (30 дней);
  последующие — `max(last successful finished_at) - OverlapMinutes`; не раньше
  `now - InitialBackfillDays`.
- Этапы: `Full` — карточки → цены → остатки → заказы → продажи;
  `OrdersStocks` — остатки → заказы → продажи. Каждый ответ/страница пишется в
  `raw_payloads` (`wb.cards`, `wb.prices`, `wb.stocks`, `wb.orders`,
  `wb.sales`) с TTL `RawRetentionDays` (90).
- Upsert: товары по `(account_id, marketplace, external_id)`, снимки цен/остатков
  по естественному ключу с `captured_at = run.started_at`, заказы/позиции по
  `gNumber`/`srid` с пересчётом заголовка, продажи по `saleID`.
- Ошибка стадии → `sync_runs.status = failed`, сообщение без секретов,
  счётчики частично сохранены.
- HTTP (Bearer):
  - `POST /api/v1/sync` `{ "type": "full" | "orders_stocks" }` (по умолчанию
    `full`) → 202 `{ runId, type, status, startedAt }`; не настроен WB или уже
    идёт запуск → 409 ProblemDetails; неизвестный тип → 400;
  - `GET /api/v1/sync/status` → аккаунт (без секретов), активный/последний
    запуск, последние успешные по типам, последние 10 запусков, свежесть
    данных (`productsUpdatedAt`, `pricesCapturedAt`, `stocksCapturedAt`,
    `ordersSyncedAt`, `salesSyncedAt`).
- Development: при старте «зависшие» `running`-запуски переводятся в `failed`;
  при `Dev:SeedMockWbAccount=true` создаётся WB-аккаунт с mock-токеном
  (через `WbTokenService`), если креды ещё не заданы.
- `scripts/seed-demo.sh`: dev-auth → ручная синхронизация → опрос статуса
  через curl.

**Тесты:**
- Unit: `SyncCounts`; окно синхронизации (первый/повторный запуск, кламп
  назад/вперёд).
- Integration: ручная синхронизация в mock-режиме — 202 → succeeded, в БД
  товары/цены/остатки/заказы/позиции/продажи за 30 дней, `raw_payloads` с TTL;
  повторный запуск идемпотентен; параллельный запуск отклоняется (409 и
  уникальный индекс); статус отражает свежесть; без аккаунта → 409; без JWT →
  401; в логах нет токена.

- [x] **Step 1: Write failing unit tests for counts/window**
- [x] **Step 2: Implement repositories, status service and sync runner**
- [x] **Step 3: Write failing integration tests for sync API and idempotency**
- [x] **Step 4: Implement API endpoints, queue/worker, dev seed, demo script**
- [x] **Step 5: Run tests and commit**

---

### Task 5: Quartz Scheduling and Raw Payload Retention

**Files:**
- Create: `backend/src/MpAnalytics.Jobs/Sync/{WbFullSyncJob,WbOrdersStocksSyncJob,RawPayloadCleanupJob,SyncSchedulerHostedService,SyncScheduling,JobsServiceCollectionExtensions}.cs`
- Modify: `Program.cs`, `Directory.Packages.props`, `MpAnalytics.Jobs.csproj`,
  `appsettings.json`, `TestConfiguration.cs`, `ApiFactory.cs`
- Create: `backend/tests/MpAnalytics.UnitTests/Sync/{SchedulingOptionsTests,SyncSchedulerTests}.cs`
- Create: `backend/tests/MpAnalytics.IntegrationTests/Sync/RawPayloadCleanupTests.cs`

**Interfaces:**
- Quartz 3.x (`Quartz`, `Quartz.Extensions.Hosting`); планировщик запускает
  `SyncSchedulerHostedService`, который читает `IOptions<SyncOptions>` на старте
  хоста (поэтому `Sync:Scheduling:Enabled=false` полностью отключает Quartz).
  Cron в `Sync:Scheduling`:
  `Enabled`, `TimeZone` (`Europe/Moscow`), `FullSyncCron` (`0 0 3 * * ?`),
  `OrdersStocksCron` (`0 0/30 9-21 * * ?`), `RawCleanupCron` (`0 30 3 * * ?`).
- `WbFullSyncJob` → `IWbSyncRunner.RunNowAsync(Full, Scheduled)`;
  `WbOrdersStocksSyncJob` → `RunNowAsync(OrdersStocks, Scheduled)`;
  `RawPayloadCleanupJob` → `IRawPayloadRepository.DeleteExpiredAsync(now)`.
- В тестах `Sync:Scheduling:Enabled=false` (через `ApiFactory`), чтобы Quartz не
  влиял на интеграционные тесты.

**Тесты:**
- Unit: валидация опций расписания (cron/таймзона) и парсинг cron-выражений
  Quartz (`CronExpression.IsValidExpression`).
- Integration: `DeleteExpiredAsync` удаляет только просроченные raw-записи.

- [x] **Step 1: Write failing tests**
- [x] **Step 2: Implement Quartz jobs and registration**
- [x] **Step 3: Wire startup/options/tests config; green**
- [x] **Step 4: Commit**

---

### Task 6: Documentation and Verification

**Files:**
- Create: `docs/adr/0004-wb-connector-and-sync.md`
- Modify: `README.md`, `CHANGELOG.md`, `AGENTS.md` (если нужно), `docs/tasks/sprint-1.md`

- [x] **Step 1: Write ADR 0004 (шифрование токенов, коннектор, sync/raw/mock,
  расписание)**
- [x] **Step 2: Update README (конфиг, эндпоинты, демо mock-синхронизации,
  ограничения спринта 1) и CHANGELOG**
- [x] **Step 3: Run full verification**
  - `dotnet restore backend/MpAnalytics.sln`
  - `dotnet build backend/MpAnalytics.sln -c Release`
  - `dotnet test backend/MpAnalytics.sln -c Release --no-build`
  - `dotnet format backend/MpAnalytics.sln --verify-no-changes`
  - `dotnet ef migrations has-pending-model-changes --project backend/src/MpAnalytics.Infrastructure --startup-project backend/src/MpAnalytics.Api --no-build --configuration Release`
  - `docker compose config --quiet`
- [x] **Step 4: Demonstrate mock sync on local Postgres (optional when Docker
  available), update checkboxes and commit**

---

## Out of Scope for Sprint 1

- Ozon-коннектор, сопоставление SKU (авто/ручное), COGS — спринт 2.
- Воронка, реклама, финансы, отзывы/вопросы, возвраты, поставки, тарифы WB —
  последующие спринты.
- Метрики/дашборды, XLSX-отчёты, S3, бот и AI — спринт 3+.
- Mini App UI настроек токена и синхронизации — спринт 4; API уже готово.
- Реальные токены WB и продакшен-секреты; аудит в отдельной таблице
  `audit_log` (пока — структурированные логи без секретов).

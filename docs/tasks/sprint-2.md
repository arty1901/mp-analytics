# Sprint 2 Implementation Plan — Ozon Connector, Unified Catalog and COGS

> **For agentic workers:** REQUIRED SUB-SKILL: use `executing-plans` to
> implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for
> tracking.

**Статус:** реализовано 2026-12-27 в ветке `feat/sprint-2-ozon-catalog-cogs`.
Итог — в `CHANGELOG.md`, решения — в ADR 0005.

**Goal:** Ozon-коннектор с шифрованным хранением `Client-Id` + `Api-Key`
(и опционального ключа Performance), каталогом, ценами, остатками и
отправлениями FBO/FBS, mock-режимом и расписанием; единый каталог WB+Ozon с
автосопоставлением по артикулу/баркоду, ручным подтверждением/разъединением и
историей привязок; COGS-модель (история себестоимости с датой начала действия,
без импорта файлов). В Development после синхронизации WB и Ozon в БД лежат
данные обоих маркетплейсов за 30 дней, а mock-товары автоматически
сопоставлены.

**Architecture:** абстракция `IOzonClient` в `MpAnalytics.Core` (две реализации
в `MpAnalytics.Infrastructure`: `LiveOzonClient` и `MockOzonClient`, выбор —
`Integrations:Ozon:Mode`); общий ретрай-исполнитель HTTP-запросов для WB и
Ozon; обобщённый `ISyncRunner` + базовый `MarketplaceSyncRunner` с общим
`SyncUpsertStore` и отдельными `WbSyncRunner`/`OzonSyncRunner`; единый каталог
в `product_links`/`product_link_history`; COGS в `cost_history`; HTTP-слой —
тонкие эндпоинты в `MpAnalytics.Api`; расписание — Quartz-задачи в
`MpAnalytics.Jobs`. Секреты Ozon хранятся только зашифрованными тем же
`ISecretProtector` (AES-256-GCM).

**Tech Stack:** .NET 10, EF Core 10 + Npgsql, Quartz.NET 3.22,
WireMock.Net 2.x, xUnit, Testcontainers.

**Spec:** `docs/PLAN.md` (v1.1), FR-3.1–3.3, FR-4.1–4.4, FR-5.1–5.3, FR-6.1–6.4,
разделы 5.2, 9, 10; ADR 0004.

## Global Constraints

- План спринта 2: `Ozon-коннектор; сопоставление SKU (авто + ручное);
  COGS-модель (без импорта)`; результат — единый каталог WB+Ozon.
- Креды Ozon: `Client-Id` + `Api-Key` (Seller, обязательны) и `PerformanceApiKey`
  (опционален, хранится для будущей рекламы). Формат после расшифровки — JSON
  `{"clientId":"...","apiKey":"...","performanceApiKey":"..."}`; шифрование —
  тот же `v1.<base64>` AES-256-GCM. Ключи не возвращаются API и не логируются
  (в логах нет ни `Api-Key`, ни `Client-Id`).
- Live-клиент Ozon: хост `https://api-seller.ozon.ru`, заголовки `Client-Id` и
  `Api-Key`, почти все методы — POST JSON. Методы по PLAN §5.2:
  `POST /v3/product/list`, `POST /v3/product/info/list`,
  `POST /v5/product/info/prices`, `POST /v4/product/info/stocks`,
  `POST /v3/posting/fbo/list`, `POST /v4/posting/fbs/list`. Retry/backoff на
  429/5xx/сетевые ошибки/таймауты с учётом `Retry-After`, без ретрая на
  401/403/400; rate limiting по методам; ошибки — `OzonApiException` без
  ключей в сообщении.
- Mock-режим Ozon детерминирован относительно `TimeProvider`, покрывает 30 дней
  и повторяет контракт live-клиента (курсорная/offset-пагинация, фильтрация по
  датам). Mock-товары Ozon частично пересекаются с mock-товарами WB по
  артикулу/баркоду для демонстрации автосопоставления.
- Синхронизация Ozon использует те же таблицы и `sync_runs`, что и WB
  (привязка к `account_id`); типы запусков те же (`full`/`orders_stocks`),
  backfill 30 дней, окно с перекрытием 10 минут, идемпотентные upsert,
  raw-слой (`ozon.*`) с TTL 90 дней. Параллельные запуски запрещены на уровне
  аккаунта (WB и Ozon независимы). API `POST /api/v1/sync` и
  `GET /api/v1/sync/status` получают поле/параметр `marketplace`
  (`wb` по умолчанию, `ozon`), обратная совместимость с WB сохраняется.
- Единый каталог: `product_links` связывает товар WB и товар Ozon; статусы
  `suggested` (авто, ждёт подтверждения) → `confirmed` (подтверждено/вручную)
  → `unlinked` (разъединено). Правило `vendor_code` (trim, регистронезависимо)
  или `barcode` (точное совпадение, приоритетнее артикула); при
  неоднозначности (несколько кандидатов у товара) автосопоставление пропускает
  товар; разъединённая пара автоматически повторно не предлагается. Ручное
  подтверждение, разъединение и ручная связка пишут `product_link_history`
  (действие, правило, автор — `sub` JWT или system). Автосопоставление
  запускается после полной синхронизации (WB/Ozon) и вручную через API.
- COGS-модель: `cost_history` хранит версии себестоимости по SKU (нормализация
  trim + upper) с `effective_from` (`date`), `cost`, `packaging_cost`,
  `other_costs`, `note`, автором и временем; уникальность `(sku, effective_from)`
  (повторная запись на ту же дату обновляет версию). Суммы — `numeric(18,2)`,
  не отрицательные, не более 2 знаков после запятой. Импорт XLSX/1С и UI —
  вне спринта; доступен ручной API.
- Схема — только через EF Core миграции: `AddCatalogLinks` (Task 3) и
  `AddCostHistory` (Task 4). Имена таблиц/колонок — snake_case; ID — `Guid` v7;
  деньги — `numeric(18,2)`; время — `timestamptz` UTC; даты — `date`.
- TDD: сначала падающий тест, затем минимальная реализация. Каждая задача
  заканчивается зелёными тестами и отдельным коммитом (conventional commits).
- Агент не коммитит и не пушит в `main`; пуш и merge — только по явному
  разрешению человека.

## Review Focus

1. Ключи Ozon никогда не попадают в БД в открытом виде, в ответы API и в логи;
   отклонённые/пустые/недоступный Ozon не затирают сохранённые креды;
   `PerformanceApiKey` необязателен и не раскрывается (только `hasPerformanceKey`).
2. Live-клиент Ozon не ретраит 401/403, уважает `Retry-After`, передаёт
   `Client-Id`/`Api-Key` только в заголовках, корректно обрабатывает обе формы
   ответа списка отправлений (массив и `{postings, has_next}`), пагинацию и
   пустые ответы; сообщения ошибок не содержат ключей.
3. Синхронизация Ozon идемпотентна и не ломает данные WB: повторный запуск не
   плодит товары/заказы/позиции/продажи; снимки цен/остатков пишутся с
   `captured_at = started_at`; параллельный запуск отклоняется в рамках
   аккаунта, но не блокирует другой маркетплейс; ошибка стадии сохраняет
   частичные счётчики; рестарт закрывает зависшие запуски.
4. Автосопоставление: корректные правила, нормализация артикула, приоритет
   баркода, пропуск неоднозначных пар, отсутствие повторного предложения после
   разъединения, идемпотентность повторного запуска (активные привязки не
   дублируются).
5. Ручные операции каталога: подтверждение только `suggested`; разъединение
   активно; ручная связка проверяет маркетплейсы/занятость/существование;
   история содержит все действия и автора; API отдаёт 400/404/409 корректно.
6. COGS: валидация (пустой SKU, отрицательные суммы, > 2 знаков), история
   версий, выбор актуальной версии на дату (`effective_from <= date`), будущая
   дата не становится текущей, идемпотентное обновление версии той же даты.

---

### Task 1: Ozon Client Abstraction, Mock and Live Clients, Shared HTTP Retry

**Files:**
- Create: `backend/src/MpAnalytics.Core/Ozon/{OzonCredentials,OzonModels,OzonOptions,IOzonClient,IOzonCredentialsValidator,IOzonRateLimiter,OzonApiException}.cs`
- Create: `backend/src/MpAnalytics.Infrastructure/Integrations/Common/ApiRequestExecutor.cs`
- Create: `backend/src/MpAnalytics.Infrastructure/Integrations/Ozon/{MockOzonClient,LiveOzonClient,OzonJsonParser,OzonRateLimiter,OzonIntegrationServiceCollectionExtensions}.cs`
- Create: `backend/src/MpAnalytics.Infrastructure/Integrations/IntegrationsServiceCollectionExtensions.cs`
- Modify: `LiveWbClient.cs`, `WbIntegrationServiceCollectionExtensions.cs`, `Program.cs`, `appsettings.json`, `appsettings.Development.json`
- Create: `backend/tests/MpAnalytics.UnitTests/Ozon/{MockOzonClientTests,OzonRateLimiterTests}.cs`
- Create: `backend/tests/MpAnalytics.IntegrationTests/Ozon/LiveOzonClientTests.cs`

**Interfaces:**
- `OzonCredentials(string ClientId, string ApiKey, string? PerformanceApiKey)`;
  `OzonCredentialsCodec`: `Serialize(OzonCredentials)`, `TryParse(string)`.
- `IOzonClient : IOzonCredentialsValidator`:
  - `Task<bool> ValidateCredentialsAsync(OzonCredentials credentials, ct)` —
    `POST /v3/product/list` с `limit=1`; 401/403 → `false`;
  - `Task<OzonProductsPage> GetProductsAsync(credentials, string? lastId, int limit, ct)` —
    `POST /v3/product/list` (`filter.visibility=ALL`, `last_id`, `limit`);
    элементы `OzonProductListItem(ProductId, OfferId, Archived)`, `NextLastId`;
  - `Task<OzonProductInfoPage> GetProductInfoAsync(credentials, IReadOnlyList<long> productIds, ct)` —
    `POST /v3/product/info/list` (`product_id` массивами строк);
    `OzonProductInfo(ProductId, OfferId, Sku, Name, Brand, Barcodes, Category)`;
  - `Task<OzonPricesPage> GetPricesAsync(credentials, string? cursor, int limit, ct)` —
    `POST /v5/product/info/prices` (`cursor`, `limit`, `filter.visibility=ALL`);
    `OzonPrice(ProductId, OfferId, Price, DiscountPercent, FinalPrice, Currency)`
    (Price = `old_price`, если он больше текущей цены, иначе текущая;
    `FinalPrice` = текущая; скидка считается как в WB);
  - `Task<OzonStocksPage> GetStocksAsync(credentials, string? cursor, int limit, ct)` —
    `POST /v4/product/info/stocks`; `OzonProductStock(ProductId, OfferId,
    WarehouseName, Quantity)`, где `WarehouseName` = `FBO`/`FBS` (из `type`),
    `Quantity` = `present`;
  - `Task<OzonPostingsPage> GetPostingsAsync(credentials, OzonPostingType type,
    DateTimeOffset since, DateTimeOffset to, int offset, int limit, ct)` —
    `Fbo` → `POST /v3/posting/fbo/list`, `Fbs` → `POST /v4/posting/fbs/list`;
    тело `{dir:"ASC", filter:{since,to}, limit, offset, with:{analytics_data:false,
    financial_data:false}}`; `OzonPosting(PostingNumber, Status, InProcessAt,
    ShipmentDate?, DeliveringDate?, Items: OzonPostingItem(ProductId, OfferId,
    Sku, Name, Quantity, Price))`, `HasMore`. Парсер принимает и `result: [...]`,
    и `result: { postings: [...], has_next }`.
  - Каждая страница/ответ содержит `RawJson`.
- `OzonOptions` (`Integrations:Ozon`): `Mode` (`Mock`/`Live`, по умолчанию
  `Live`), `BaseUrl` (`https://api-seller.ozon.ru`), `RequestTimeout` (30s),
  `MaxRetries` (3), `RetryBaseDelay` (1s), `ProductsPageSize`,
  `InfoBatchSize`, `PricesPageSize`, `StocksPageSize`, `PostingsPageSize`
  (по умолчанию 1000), лимиты в минуту `ProductsPerMinute`,
  `ProductInfoPerMinute`, `PricesPerMinute`, `StocksPerMinute`,
  `PostingsPerMinute`; `IsMock`.
- `ApiRequestExecutor` (Infrastructure/Integrations/Common): общий для
  `LiveWbClient` и `LiveOzonClient` цикл retry/backoff/`Retry-After`, rate-limit
  перед каждой попыткой, чтение тела, классификация ошибок через фабрику
  исключений провайдера; `LiveWbClient` сохраняет поведение и сообщения
  («Wildberries API …»), `LiveOzonClient` — «Ozon API …» и `OzonApiException`.
- `MockOzonClient`: 12 товаров (product_id 300001–300012, offer_id/баркоды как
  у WB mock для 10 товаров по артикулу, 1 по баркоду, 1 уникальный), 30-дневная
  история отправлений FBO/FBS (`delivered`/`cancelled`/в пути), цены и остатки
  FBO/FBS; детерминизм по `TimeProvider`; пагинация `last_id`/cursor/offset.
- `AddOzonIntegration(configuration)`: валидация `OzonOptions` на старте,
  регистрация `OzonRateLimiter`, `MockOzonClient`, `AddHttpClient<LiveOzonClient>`,
  `IOzonClient`, `IOzonCredentialsValidator`; `AddIntegrations(configuration)` —
  общие регистрации (security, аккаунты, sync-репозитории, статус) + вызов
  `AddWbIntegration` и `AddOzonIntegration`; `Program.cs` вызывает
  `AddIntegrations`.

**Тесты:**
- Unit (`MockOzonClientTests`): детерминированность; пагинация товаров, цен,
  остатков и отправлений без потерь/дублей; фильтр по `since`/`to`; 30-дневное
  окно содержит delivered и cancelled; `RawJson` валиден для обеих форм
  ответа; validation принимает непустые креды и отклоняет пустые.
- Unit (`OzonRateLimiterTests`): пейсинг одного метода, независимость методов,
  отмена ожидания.
- Integration (WireMock): заголовки `Client-Id`/`Api-Key` и тела запросов всех
  шести методов; парсинг ответов (включая строковые числа/цены, оба формата
  `result`, `has_next`); отсутствие ретрая и `false` на 401/403; retry на
  500/429 с `Retry-After` и сетевым ошибкам; `OzonApiException` без ключей в
  сообщении; невалидный JSON → `OzonApiException`.

- [x] **Step 1: Write failing unit tests for MockOzonClient and OzonRateLimiter**
- [x] **Step 2: Implement Core Ozon models/options/interfaces and MockOzonClient; green**
- [x] **Step 3: Write failing WireMock tests for LiveOzonClient**
- [x] **Step 4: Extract ApiRequestExecutor, implement LiveOzonClient/parser/rate limiter and DI; green**
- [x] **Step 5: Run tests and commit**

---

### Task 2: Ozon Credentials Service, Settings API and Dev Seed

**Files:**
- Create: `backend/src/MpAnalytics.Core/Ozon/OzonCredentialsService.cs`
- Create: `backend/src/MpAnalytics.Contracts/Ozon/OzonCredentialsContracts.cs`
- Create: `backend/src/MpAnalytics.Api/Ozon/OzonSettingsEndpoints.cs`
- Modify: `Program.cs`, `OzonIntegrationServiceCollectionExtensions.cs`, `DevOptions.cs`, `DevelopmentDataInitializer.cs`, `appsettings.Development.json`, `TestConfiguration.cs` (если нужно)
- Create: `backend/tests/MpAnalytics.UnitTests/Ozon/OzonCredentialsServiceTests.cs`
- Create: `backend/tests/MpAnalytics.IntegrationTests/Ozon/OzonCredentialsEndpointsTests.cs`

**Interfaces:**
- `OzonCredentialsService(accounts, validator, protector, timeProvider)`:
  - `SetCredentialsAsync(clientId?, apiKey?, performanceApiKey?, ct)` →
    `Updated | EmptyCredentials | Rejected`: пустой `clientId` или `apiKey` →
    `EmptyCredentials` (существующие креды не меняются); валидатор вернул
    `false` → `Rejected` (не меняются); успех — создаёт/обновляет дефолтный
    Ozon-аккаунт, шифрует JSON, `PerformanceApiKey` опционален;
  - `GetStatusAsync(ct)` → `OzonAccountStatus(Configured, IsActive,
    HasPerformanceKey, UpdatedAt)` — `HasPerformanceKey` вычисляется из
    расшифрованных кредов, при ошибке расшифровки `false`;
  - `RemoveCredentialsAsync(ct)` — идемпотентно снимает креды и деактивирует.
- HTTP (Bearer, иначе 401):
  - `GET /api/v1/settings/ozon/credentials` → `{ configured, isActive,
    hasPerformanceKey, updatedAt }`;
  - `PUT /api/v1/settings/ozon/credentials` `{ clientId, apiKey,
    performanceApiKey? }` → 200 статус; пусто → 400 ProblemDetails «Не указаны
    Client-Id и Api-Key»; отклонено → 400 «Ключи Ozon отклонены»; Ozon
    недоступен (`OzonApiException`) → 502 «Ozon API недоступен»;
  - `DELETE /api/v1/settings/ozon/credentials` → 204.
- Development: `Dev:SeedMockOzonAccount=true` при `Integrations:Ozon:Mode=Mock`
  создаёт Ozon-аккаунт с mock-кредами, если креды не заданы (лог без секретов).
- Логи эндпоинтов (события 2050–2053) не содержат ключей.

**Тесты:**
- Unit: codec (round-trip, необязательный performance-ключ), сервис (успех,
  пустые, отклонённые, ошибка валидатора не меняет креды, статус,
  `hasPerformanceKey`, удаление).
- Integration: 401 без токена; жизненный цикл (в БД `v1.…` без plaintext,
  ответы без ключей, замена, удаление, `hasPerformanceKey`); пустые/отклонённые
  → 400 и креды сохранены; недоступность → 502 и креды сохранены.

- [x] **Step 1: Write failing unit tests for codec and service**
- [x] **Step 2: Implement service and DI; green**
- [x] **Step 3: Write failing integration tests for endpoints and dev seed**
- [x] **Step 4: Implement endpoints, dev seed and config; green**
- [x] **Step 5: Run tests and commit**

---

### Task 3: Unified Catalog — Product Links, Auto-Matching and Manual API

**Files:**
- Create: `backend/src/MpAnalytics.Core/Catalog/{ProductLink,ProductLinkStatus,ProductLinkMatchRule,ProductLinkHistory,ProductLinkHistoryAction,ProductLinkPair,CatalogView,ProductMatcher,ProductCatalogService,IProductLinkRepository}.cs`
- Create: `backend/src/MpAnalytics.Infrastructure/Persistence/{ProductLinkRepository,CatalogQueryMapper}.cs`
- Create: `backend/src/MpAnalytics.Infrastructure/Persistence/Configurations/{ProductLinkConfiguration,ProductLinkHistoryConfiguration}.cs`
- Create: `backend/src/MpAnalytics.Infrastructure/Persistence/Migrations/*_AddCatalogLinks.cs`
- Create: `backend/src/MpAnalytics.Contracts/Catalog/CatalogContracts.cs`
- Create: `backend/src/MpAnalytics.Api/Catalog/CatalogEndpoints.cs`
- Modify: `AppDbContext.cs`, `IntegrationsServiceCollectionExtensions.cs`, `Program.cs`
- Create: `backend/tests/MpAnalytics.UnitTests/Catalog/{ProductMatcherTests,ProductLinkTests,ProductCatalogServiceTests}.cs`
- Create: `backend/tests/MpAnalytics.IntegrationTests/Catalog/CatalogEndpointsTests.cs`

**Interfaces:**
- Таблицы:
  - `product_links`: `id`, `wb_product_id` (FK products, not null), `ozon_product_id`
    (FK products, not null), `status` (`suggested`/`confirmed`/`unlinked`),
    `match_rule` (`vendor_code`/`barcode`/`manual`), `created_at`, `updated_at`,
    `confirmed_at` (nullable). Частичные уникальные индексы
    `ux_product_links_active_wb` на `wb_product_id` и `ux_product_links_active_ozon`
    на `ozon_product_id` при `status <> 'unlinked'`.
  - `product_link_history`: `id`, `link_id` (FK `product_links`), `action`
    (`suggested`/`confirmed`/`unlinked`/`manual_linked`), `match_rule`,
    `actor_user_id` (nullable Guid, без FK), `created_at`.
- `ProductLink`: `CreateSuggested(wbId, ozonId, rule, now)`,
  `CreateManual(wbId, ozonId, now)` (статус `confirmed`, правило `manual`),
  `Confirm(now)` (только `suggested`), `Unlink(now)` (только активная),
  `IsActive`.
- `ProductMatcher.Match(wbProducts, ozonProducts, unlinkedPairs)`:
  - нормализация артикула: trim + upper invariant;
  - кандидаты: баркод (пересечение нормализованных баркодов) приоритетнее
    артикула; пары из `unlinkedPairs` отбрасываются заранее (`DismissedSkipped`);
  - товар с > 1 кандидатом пропускается целиком (`AmbiguousSkipped` считает
    уникальные такие товары);
  - результат — детерминированный список `ProductMatchSuggestion(WbProductId,
    OzonProductId, Rule)`.
- `ProductCatalogService`:
  - `AutoMatchAsync(ct)` → `AutoMatchResult(Suggested, AmbiguousSkipped,
    DismissedSkipped)`: берёт товары без активных привязок, запускает матчер,
    создаёт `suggested`-привязки + историю `suggested`;
  - `GetLinksAsync(status?, ct)` (null → `suggested`+`confirmed`),
    `GetLinkAsync(linkId)`, `GetUnmatchedAsync()`, `GetHistoryAsync(linkId)`;
  - `ConfirmLinkAsync(linkId, actorUserId, ct)` — `suggested` → `confirmed`
    (+история), уже `confirmed` — идемпотентно без новой записи, `unlinked` →
    конфликт, нет связи → not found;
  - `UnlinkAsync(linkId, actorUserId, ct)` — активная → `unlinked`
    (+история), уже `unlinked` — идемпотентно;
  - `LinkManuallyAsync(wbProductId, ozonProductId, actorUserId, ct)` — проверяет
    существование и маркетплейсы, занятость продуктов активными привязками
    (конфликт), создаёт `confirmed` + историю `manual_linked`; повторная связка
    ранее разъединённой пары создаёт новую запись.
- HTTP (Bearer, группа `/api/v1/catalog`):
  - `GET /catalog/links?status=suggested|confirmed|unlinked` (по умолчанию
    активные) → `CatalogLinkResponse[]` с товарами WB/Ozon;
  - `GET /catalog/links/{id}` → 200/404;
  - `GET /catalog/links/{id}/history` → `CatalogLinkHistoryResponse[]` (200/404);
  - `POST /catalog/links` `{ wbProductId, ozonProductId }` → 201/400/404/409;
  - `POST /catalog/links/{id}/confirm` → 200/404/409;
  - `DELETE /catalog/links/{id}` → 204 (идемпотентно)/404;
  - `POST /catalog/auto-match` → 200 `AutoMatchResponse`;
  - `GET /catalog/unmatched` → `{ wb: [...], ozon: [...] }`;
  - автор действий — `sub` из JWT (`Guid?`), логи без чувствительных данных
    (события 2060–2064).

**Тесты:**
- Unit: матчер (артикул с разным регистром/пробелами, баркод, приоритет
  баркода, неоднозначность с двух сторон, разъединённые пары, пустые
  артикулы/баркоды); `ProductLink` (переходы, ошибки); сервис на фейковом
  репозитории (создание suggested + история, подтверждение/идемпотентность/
  конфликт, разъединение, ручная связка/конфликты, исключение занятых товаров
  из auto-match).
- Integration: на уникальных товарах, вставленных в БД (не зависеть от порядка
  тестов): auto-match создаёт `suggested` для пары по артикулу и по баркоду,
  пропускает неоднозначную пару; `GET /catalog/links`/`unmatched`/history;
  confirm пишет историю и меняет статус, повторный confirm идемпотентен;
  unlink убирает из активных и автосопоставление повторно не предлагает;
  ручная связка создаёт `confirmed`, конфликтующие/некорректные связки →
  409/400/404; 401 без JWT; миграция применяется (модель в синхроне).

- [x] **Step 1: Write failing unit tests for matcher, entity and service**
- [x] **Step 2: Implement Core catalog model, matcher and service; green**
- [x] **Step 3: Add EF configurations, repository, migration `AddCatalogLinks`**
- [x] **Step 4: Write failing integration tests for catalog endpoints**
- [x] **Step 5: Implement contracts, endpoints, DI; green; commit**

---

### Task 4: COGS Model — Cost History, Service and API

**Files:**
- Create: `backend/src/MpAnalytics.Core/Costs/{CostHistory,ICostHistoryRepository,CostHistoryService,CostResults}.cs`
- Create: `backend/src/MpAnalytics.Infrastructure/Persistence/{CostHistoryRepository,Configurations/CostHistoryConfiguration}.cs`
- Create: `backend/src/MpAnalytics.Infrastructure/Persistence/Migrations/*_AddCostHistory.cs`
- Create: `backend/src/MpAnalytics.Contracts/Costs/CostContracts.cs`
- Create: `backend/src/MpAnalytics.Api/Costs/CostEndpoints.cs`
- Modify: `AppDbContext.cs`, `IntegrationsServiceCollectionExtensions.cs`, `Program.cs`
- Create: `backend/tests/MpAnalytics.UnitTests/Costs/{CostHistoryTests,CostHistoryServiceTests}.cs`
- Create: `backend/tests/MpAnalytics.IntegrationTests/Costs/CostEndpointsTests.cs`

**Interfaces:**
- Таблица `cost_history`: `id`, `sku` (varchar(128), нормализован trim+upper),
  `cost` `numeric(18,2)`, `packaging_cost` `numeric(18,2)`,
  `other_costs` `numeric(18,2)`, `effective_from` `date`, `note` text nullable,
  `created_by` uuid nullable, `created_at` `timestamptz`, `updated_at`
  `timestamptz` nullable; уникальность `(sku, effective_from)`.
- `CostHistory`: `Create(sku, cost, packaging, other, effectiveFrom, note,
  createdBy, now)`, `Update(...)`, `TotalUnitCost = Cost + PackagingCost +
  OtherCosts`; `NormalizeSku` (trim + upper invariant, непустой, ≤ 128).
  Валидация сумм: `>= 0`, не более 2 знаков после запятой, в пределах
  `numeric(18,2)`.
- `CostHistoryService`:
  - `SetCostAsync(sku?, cost, packaging, other, effectiveFrom?, note?,
    actorUserId?, ct)` → `Updated | EmptySku | InvalidValues`: дата по
    умолчанию — текущая UTC-дата; существующая версия `(sku, effective_from)`
    обновляется (с `updated_at`), новая — создаётся; возвращает запись;
  - `GetCurrentAsync(DateOnly onDate, ct)` → по одной последней версии на SKU
    с `effective_from <= onDate`;
  - `GetSkuAsync(sku, ct)` → `{ sku, current (на сегодня), history[] }` или
    `null`, если записей нет; история — по убыванию `effective_from`.
- HTTP (Bearer, `/api/v1/costs`):
  - `PUT /costs/{sku}` `{ cost, packagingCost, otherCosts, effectiveFrom?,
    note? }` → 200 `CostHistoryResponse`; 400 ProblemDetails при пустом SKU/
    некорректных суммах;
  - `GET /costs?effectiveOn=yyyy-MM-dd` → текущие себестоимости (по умолчанию
    на сегодня UTC); некорректная дата → 400;
  - `GET /costs/{sku}` → `{ sku, current, history }`; 404 если SKU не найден;
  - `totalUnitCost` в ответах; логирование событий 2070–2072 без чувствительных
    данных.

**Тесты:**
- Unit: валидация/нормализация SKU, сумм (отрицательные, 3 знака, слишком
  большие), переходы `Update`/`TotalUnitCost`; сервис на фейковом репозитории
  (upsert одной даты, выбор текущей версии по дате, будущая версия не текущая,
  история по убыванию, пустой SKU, невалидные значения).
- Integration: PUT создаёт/обновляет версию; GET списка учитывает
  `effectiveOn` (будущая дата не попадает); GET по SKU возвращает current и
  history; нормализация регистра в пути; 400/404; 401 без JWT; миграция
  применяется.

- [x] **Step 1: Write failing unit tests for CostHistory and service**
- [x] **Step 2: Implement Core model/service and EF config + repository**
- [x] **Step 3: Generate migration `AddCostHistory` and verify model in sync**
- [x] **Step 4: Write failing integration tests for cost endpoints**
- [x] **Step 5: Implement contracts/endpoints/DI; green; commit**

---

### Task 5: Sync Generalization, Ozon Sync Pipeline and Sync API

**Files:**
- Create: `backend/src/MpAnalytics.Core/Sync/{ISyncRunner,IOzonSyncRunner,SyncWindow}.cs`; remove `IWbSyncRunner`-дубли (оставить `IWbSyncRunner : ISyncRunner`), заменить `WbSyncWindow` на `SyncWindow`
- Create: `backend/src/MpAnalytics.Infrastructure/Sync/{MarketplaceSyncRunner,SyncUpsertStore,SyncProgress,OzonSyncRunner}.cs`
- Modify: `backend/src/MpAnalytics.Infrastructure/Sync/WbSyncRunner.cs` (наследует базу, общий upsert-стор), `Persistence/SyncStatusService.cs`, `Core/Sync/ISyncStatusService.cs`, `Persistence/SyncRunRepository.cs` (если нужно)
- Modify: `backend/src/MpAnalytics.Contracts/Sync/SyncContracts.cs`, `Api/Sync/{SyncEndpoints,SyncResponseMapper,SyncRunDispatcher,SyncBackgroundWorker}.cs`
- Modify: `Api/Program.cs`, `Api/Startup/DevelopmentDataInitializer.cs`
- Modify: `scripts/seed-demo.sh`
- Create: `backend/tests/MpAnalytics.UnitTests/Sync/SyncUpsertStoreTests.cs` (если выделить чистую маппинг-логику), обновить `SyncWindowTests.cs`
- Create: `backend/tests/MpAnalytics.IntegrationTests/Sync/OzonSyncEndpointsTests.cs`
- Modify: `backend/tests/MpAnalytics.IntegrationTests/Wb/WbTestApi.cs` / создать `Ozon/OzonTestApi.cs`

**Interfaces:**
- `ISyncRunner` (`Marketplace`, `StartAsync`, `ExecuteAsync`, `RunNowAsync`);
  `IWbSyncRunner : ISyncRunner`, `IOzonSyncRunner : ISyncRunner`.
- `MarketplaceSyncRunner` (база): `StartAsync` (поиск дефолтного аккаунта
  маркетплейса, `TryStartAsync`, `AlreadyRunning`/`NotConfigured`),
  `RunNowAsync`, `ExecuteAsync` (проверка статуса, расшифровка кредов через
  `ISecretProtector`, `SyncWindow.ComputeOrdersFrom`, вызов
  `ExecuteStagesAsync(run, account, credentialsJson, ordersFrom, progress, ct)`,
  `run.Complete`, при ошибке — `run.Fail` с частичными счётчиками; сообщения
  логов с префиксом маркетплейса: «WB sync run …» / «Ozon sync run …»;
  «<WB|Ozon> credentials cannot be decrypted.»). После стадий `Full` вызывает
  `ProductCatalogService.AutoMatchAsync` и логирует результат.
- `SyncUpsertStore` (Infrastructure): единые идемпотентные upsert-методы для
  товаров, снимков цен/остатков (`captured_at = run.StartedAt`), заказов/позиций
  (пересчёт заголовка из позиций) и продаж по `(account_id, marketplace,
  external_id)` и естественным ключам; создание placeholder-товаров для
  ссылок из цен/остатков/заказов/продаж.
- `OzonSyncRunner`:
  - `Full`: каталог (`/v3/product/list` + `/v3/product/info/list` батчами) →
    цены → остатки → отправления FBO+FBS → продажи из `delivered`-отправлений;
    `OrdersStocks`: остатки → отправления/продажи;
  - маппинг: Product.ExternalId = Ozon `product_id`, VendorCode = `offer_id`,
    Barcodes из info, Title = `name`, Brand = `brand`, Category = название
    категории (или `category_id`, если имени нет); остатки — склады `FBO`/`FBS`
    (`present`); заказы — `posting_number`, позиции — `{posting_number}:{product_id}`,
    `IsCanceled` для `cancelled`/`not_accepted`; продажи — только `delivered`
    (по позиции, `OrderNumber = posting_number`, `SoldAt = delivering_date ??
    in_process_at`);
  - окно отправлений — `SyncWindow.ComputeOrdersFrom` (backfill 30 дней,
    перекрытие 10 минут), `since=ordersFrom`, `to=now`;
  - raw endpoints: `ozon.products`, `ozon.product_info`, `ozon.prices`,
    `ozon.stocks`, `ozon.postings.fbo`, `ozon.postings.fbs` (TTL 90 дней).
- Sync API:
  - `POST /api/v1/sync` `{ type?, marketplace? }` (`marketplace`: `wb` по
    умолчанию, `ozon`; неизвестный → 400) → тот же 202/400/409-контракт
    (`NotConfigured` → 409 «Wildberries не настроен» / «Ozon не настроен»);
  - `GET /api/v1/sync/status?marketplace=ozon` → статус соответствующего
    аккаунта (по умолчанию `wb`); неизвестный маркетплейс → 400;
  - `SyncRunDispatcher` передаёт `(RunId, Marketplace)`; `SyncBackgroundWorker`
    выбирает `ISyncRunner` по маркетплейсу;
  - `ISyncStatusService.GetAsync(Marketplace, ct)`.
- Development: seed Ozon mock-аккаунта; `scripts/seed-demo.sh` синхронизирует
  WB и Ozon (mock), ждёт оба запуска, печатает счётчики и число
  suggested/confirmed привязок каталога.
- Рефактор WB-раннера не меняет его поведение и контрактны (все прежние
  тесты WB зелёные).

**Тесты:**
- Unit: `SyncWindow` (переименование, прежние сценарии); при необходимости —
  чистая логика маппинга/матчинга.
- Integration (`OzonSyncEndpointsTests`): полный запуск Ozon mock — 202 →
  succeeded, 12 товаров (offer_id/barcodes/title), 12 цен (old/final/скидка),
  24 остатка FBO/FBS, заказы/позиции за 30 дней (есть отменённые), продажи
  только по delivered, `raw_payloads` (`ozon.*`, TTL 90 дней), статус
  `?marketplace=ozon` (аккаунт ozon, свежесть), статус WB не затронут;
  повторный запуск идемпотентен (+12 цен, +24 остатка, заказы/продажи без
  дублей); `orders_stocks` пропускает каталог/цены; активный WB-запуск не
  блокирует Ozon (и наоборот); Ozon не настроен → 409; неизвестный
  маркетплейс → 400; ошибка стадии (`FailingOzonClient` на отправлениях) →
  failed с частичными счётчиками и сообщением без ключей; повреждённые креды →
  «Ozon credentials cannot be decrypted.»; в логах/ответах нет `Api-Key` и
  `Client-Id`.

- [x] **Step 1: Write failing unit tests for SyncWindow rename/ISyncRunner contract if needed**
- [x] **Step 2: Refactor WB sync into MarketplaceSyncRunner + SyncUpsertStore; existing tests green**
- [x] **Step 3: Add OzonSyncRunner and sync API marketplace support**
- [x] **Step 4: Write failing integration tests for Ozon sync; implement; green**
- [x] **Step 5: Update dev seed, demo script and run all tests; commit**

---

### Task 6: Quartz Scheduling for Ozon

**Files:**
- Create: `backend/src/MpAnalytics.Jobs/Sync/{OzonFullSyncJob,OzonOrdersStocksSyncJob}.cs`
- Modify: `backend/src/MpAnalytics.Jobs/Sync/{SyncSchedulerHostedService,JobsServiceCollectionExtensions}.cs`
- Modify: `backend/tests/MpAnalytics.UnitTests/Sync/SyncSchedulerTests.cs`
- Create: `backend/tests/MpAnalytics.UnitTests/Sync/OzonSchedulerTests.cs` (или расширить существующий)

**Interfaces:**
- `OzonFullSyncJob` → `IOzonSyncRunner.RunNowAsync(Full, Scheduled)`; ключ
  `ozon-full-sync`, cron `Sync:Scheduling:FullSyncCron` (03:00 МСК).
- `OzonOrdersStocksSyncJob` → `IOzonSyncRunner.RunNowAsync(OrdersStocks,
  Scheduled)`; ключ `ozon-orders-stocks-sync`, cron `OrdersStocksCron`.
- Расписание запускает 5 job'ов: 2 WB, 2 Ozon, очистка raw; `RawCleanupCron`
  без изменений; `Sync:Scheduling:Enabled=false` отключает всё; логи событий
  2046–2049.

**Тесты:**
- Unit: планировщик содержит 5 job-ключей; TriggerJob для `ozon-orders-stocks-sync`
  вызывает `IOzonSyncRunner` с `OrdersStocks`/`Scheduled`; disabled-режим
  по-прежнему не резолвит Quartz; валидация cron/таймзоны без изменений.

- [x] **Step 1: Write failing scheduler test for Ozon jobs**
- [x] **Step 2: Implement Ozon jobs and scheduling; green**
- [x] **Step 3: Run tests and commit**

---

### Task 7: Documentation and Verification

**Files:**
- Create: `docs/adr/0005-ozon-connector-catalog-and-cogs.md`
- Modify: `docs/adr/README.md`, `README.md`, `CHANGELOG.md`, `docs/tasks/sprint-2.md`,
  `scripts/seed-demo.sh` (если не завершён в Task 5)

- [x] **Step 1: Write ADR 0005 (креды Ozon, общий retry, клиент/mock Ozon,
  обобщённый sync, единый каталог/правила автосопоставления, COGS-модель)**
- [x] **Step 2: Update README (конфиг, эндпоинты Ozon/catalog/costs, демо,
  ограничения спринта 2) и CHANGELOG**
- [x] **Step 3: Run full verification**
  - `dotnet restore backend/MpAnalytics.sln`
  - `dotnet build backend/MpAnalytics.sln -c Release`
  - `dotnet test backend/MpAnalytics.sln -c Release --no-build`
  - `dotnet format backend/MpAnalytics.sln --verify-no-changes`
  - `dotnet ef migrations has-pending-model-changes --project backend/src/MpAnalytics.Infrastructure --startup-project backend/src/MpAnalytics.Api --no-build --configuration Release`
  - `docker compose config --quiet`
- [x] **Step 4: Demonstrate WB+Ozon mock sync, auto-matching and COGS on local
  Postgres (Docker), update checkboxes and commit**

---

## Out of Scope for Sprint 2

- Импорт себестоимости из XLSX/1С и UI ручного ввода (спринт 7); в спринте 2 —
  модель, сервис и ручной API.
- Воронка, аналитика (Premium-флаги), реклама Performance, финансы/транзакции,
  отзывы/вопросы, возвраты, отчёты, поставки и цены конкурентов Ozon — в
  последующих спринтах (Feature flags Premium появятся вместе с методами).
- Верификация реального Ozon API: формат запросов/ответов фиксируется тестами
  на WireMock; mock-режим не требует ключей.
- UI каталога/себестоимости в Mini App, семантический слой метрик, дашборды,
  XLSX-отчёты, бот, AI — спринт 3+.

# ADR 0005 — Коннектор Ozon, единый каталог WB+Ozon и COGS-модель

- Статус: Принято
- Дата: 2026-12-27
- Опирается на: ADR 0004

## Контекст

Спринт 2 (FR-3.1–3.3, FR-4.1–4.4, FR-5.1–5.3, FR-6.1–6.4) добавляет второй
маркетплейс — Ozon: шифрованное хранение `Client-Id` + `Api-Key` (и
опционального ключа Performance), синхронизацию каталога, цен, остатков и
отправлений FBO/FBS, mock-режим и расписание Quartz. Поверх данных WB и Ozon
строится единый каталог с автосопоставлением и ручным управлением привязками,
а также COGS-модель (история себестоимости по SKU с датой начала действия, без
импорта файлов). Реального токена Ozon на старте спринта нет, поэтому
демонстрационный путь — детерминированный mock за 30 дней с пересечением
mock-товаров WB и Ozon.

## Решение

### Креды Ozon

- Креды Ozon (`Client-Id`, `Api-Key`, опциональный `PerformanceApiKey`)
  шифруются тем же `ISecretProtector` (AES-256-GCM, `v1.<base64>`), что и
  токен WB. После расшифровки — JSON
  `{"clientId":"...","apiKey":"...","performanceApiKey":"..."}`
  (`OzonCredentialsCodec`).
- `OzonCredentialsService`: пустой `clientId`/`apiKey` → `EmptyCredentials`;
  валидатор вернул `false` (401/403 на `POST /v3/product/list` с `limit=1`) →
  `Rejected`; в обоих случаях существующие креды не затираются и аккаунт не
  создаётся. Успех создаёт/обновляет дефолтный Ozon-аккаунт с шифрованным
  значением. `GetStatusAsync` отдаёт `configured`, `isActive`,
  `hasPerformanceKey`, `updatedAt` (сами ключи не возвращаются).
  `RemoveCredentialsAsync` идемпотентно очищает креды и деактивирует аккаунт.
- HTTP (Bearer): `GET/PUT/DELETE /api/v1/settings/ozon/credentials`. Ошибки —
  `ProblemDetails`: 400 «Не указаны Client-Id и Api-Key» / «Ключи Ozon
  отклонены», 502 «Ozon API недоступен». Ключи не логируются (события
  2050–2053) и не попадают в сообщения ошибок.
- В Development при `Integrations:Ozon:Mode=Mock` и `Dev:SeedMockOzonAccount=true`
  создаётся Ozon-аккаунт с mock-кредами (`dev-mock-ozon-client` /
  `dev-mock-ozon-api-key` / `dev-mock-ozon-performance-key`), если креды не
  заданы.

### Клиент Ozon и общий HTTP retry

- Абстракция `IOzonClient : IOzonCredentialsValidator` в
  `MpAnalytics.Core.Ozon`; выбор реализации — `Integrations:Ozon:Mode` (`Mock`
  в Development, `Live` по умолчанию), опции и лимиты — `Integrations:Ozon`.
- `LiveOzonClient`: хост `https://api-seller.ozon.ru`, заголовки `Client-Id` и
  `Api-Key`, тела — POST JSON. Методы: `POST /v3/product/list`,
  `POST /v3/product/info/list` (батчи по `InfoBatchSize`),
  `POST /v5/product/info/prices`, `POST /v4/product/info/stocks`,
  `POST /v3/posting/fbo/list`, `POST /v4/posting/fbs/list`. Пагинация: товары
  — `last_id`, цены/остатки — `cursor`, отправления — `offset`/`limit`.
  Парсер `OzonJsonParser` терпим к обеим формам ответа списка отправлений
  (`result: [...]` и `result: { postings, has_next }`), строковым числам и
  ценам.
- Общий `ApiRequestExecutor` (Infrastructure) вынесен из `LiveWbClient` и
  используется обоими live-клиентами: rate limiting по методам перед каждой
  попыткой, экспоненциальный backoff с `Retry-After` (до 60 с) на
  429/500/502/503/504/сетевые ошибки/таймауты, без ретрая на 400/401/403.
  Провайдер-специфичные сообщения и исключения создаются фабрикой:
  `WbApiException` («Wildberries API …») и `OzonApiException` («Ozon API …»).
  Сырой JSON каждого ответа/страницы возвращается в моделях для raw-слоя.
- `MockOzonClient` детерминирован относительно `TimeProvider`: 12 товаров
  (`product_id` 300001–300012), из них 10 совпадают с mock-товарами WB по
  `offer_id`, 1 (`OZON-MUG-COLOR-450`) — по баркоду, 1
  (`OZON-EXCLUSIVE-01`) уникален; цены, остатки FBO/FBS и 30-дневные
  отправления FBO/FBS (`delivered`/`cancelled`/`delivering`). Ожидаемый
  результат автосопоставления — 10 привязок по `vendor_code`, 1 по `barcode`,
  1 несопоставленный товар Ozon и 1 WB.

### Обобщённая синхронизация

- Введён общий контракт `ISyncRunner` (`Marketplace`, `StartAsync`,
  `ExecuteAsync`, `RunNowAsync`); `IWbSyncRunner` и `IOzonSyncRunner`
  наследуют его. `MarketplaceSyncRunner` (Infrastructure) содержит общий
  жизненный цикл запуска: поиск дефолтного аккаунта, `TryStartAsync`,
  расшифровка кредов, `SyncWindow` (переименован из `WbSyncWindow`),
  обновление счётчиков через `SyncProgress`, `Complete`/`Fail` с частичными
  счётчиками, логи с префиксом маркетплейса и автосопоставление каталога
  после `Full`-запуска. `WbSyncRunner` и `OzonSyncRunner` реализуют только
  маппинг страниц и порядок стадий.
- `SyncUpsertStore` вынес общие идемпотентные upsert'ы товаров, снимков
  цен/остатков (`captured_at = run.StartedAt`), заказов/позиций (заголовок
  заказа пересчитывается из позиций) и продаж; placeholder-товары создаются
  для ссылок из цен/остатков/отправлений. Естественные ключи и таблицы
  спринта 1 не изменились — данные WB и Ozon разделяются `account_id` и
  `marketplace`.
- `OzonSyncRunner`: `Full` — каталог (`/v3/product/list` +
  `/v3/product/info/list` батчами) → цены → остатки → отправления FBO+FBS →
  продажи; `OrdersStocks` — остатки → отправления/продажи. Маппинг:
  `ExternalId = product_id`, `VendorCode = offer_id`, баркоды из info,
  `Title = name`, `Brand = brand`, категория — имя категории или
  `category_id`; склады остатков — `FBO`/`FBS` (`present`); заказы —
  `posting_number`, позиции `{posting_number}:{product_id}`, отменённые
  статусы `cancelled`/`not_accepted`; продажи — только `delivered`, по
  позиции, `OrderNumber = posting_number`, `SoldAt = delivering_date ??
  in_process_at`. Окно отправлений — то же, что у WB (backfill 30 дней,
  перекрытие 10 минут). Raw endpoints: `ozon.products`, `ozon.product_info`,
  `ozon.prices`, `ozon.stocks`, `ozon.postings.fbo`, `ozon.postings.fbs`,
  TTL 90 дней.
- Sync API: `POST /api/v1/sync` принимает `{ type?, marketplace? }`
  (`wb` по умолчанию, `ozon`; неизвестный → 400), `GET /api/v1/sync/status`
  принимает `?marketplace=wb|ozon` (по умолчанию `wb`). Очередь
  `SyncRunDispatcher` передаёт `(RunId, Marketplace)`, фоновый воркер выбирает
  `ISyncRunner` по маркетплейсу. Защита от параллельных запусков — на уровне
  аккаунта: активный WB-запуск не блокирует Ozon и наоборот. `NotConfigured` →
  409 «Wildberries не настроен» / «Ozon не настроен». Ответ 202 для Ozon
  указывает `Location: /api/v1/sync/status?marketplace=ozon`.
- Quartz: добавлены `OzonFullSyncJob` (ключ `ozon-full-sync`, cron
  `FullSyncCron`) и `OzonOrdersStocksSyncJob` (`ozon-orders-stocks-sync`, cron
  `OrdersStocksCron`); всего 5 job'ов (2 WB, 2 Ozon, очистка raw).
  `Sync:Scheduling:Enabled=false` по-прежнему отключает всё расписание.

### Единый каталог WB+Ozon

- Миграция `AddCatalogLinks`: таблицы `product_links` (`wb_product_id` и
  `ozon_product_id` — FK на `products`, `status`
  `suggested`/`confirmed`/`unlinked`, `match_rule`
  `vendor_code`/`barcode`/`manual`, `created_at`, `updated_at`,
  `confirmed_at`) и `product_link_history` (`link_id` FK, `action`
  `suggested`/`confirmed`/`unlinked`/`manual_linked`, `match_rule`,
  `actor_user_id` nullable без FK, `created_at`). Частичные уникальные индексы
  `ux_product_links_active_wb` и `ux_product_links_active_ozon` при
  `status <> 'unlinked'` гарантируют, что у товара не более одной активной
  привязки; история разъединённых пар сохраняется.
- `ProductMatcher` (Core, чистая логика): нормализация артикула — trim + upper
  invariant; кандидаты по баркоду приоритетнее кандидатов по артикулу; пары из
  ранее разъединённых отбрасываются до проверки неоднозначности; товар с более
  чем одним кандидатом пропускается целиком; результат детерминирован.
- `ProductCatalogService`: `AutoMatchAsync` берёт товары без активных привязок,
  создаёт `suggested`-привязки и записи истории `suggested`; при гонке за
  уникальный индекс — одна повторная попытка. Ручные операции:
  `ConfirmLinkAsync` (только `suggested`, повторный confirm идемпотентен,
  `unlinked` → конфликт), `UnlinkAsync` (идемпотентно), `LinkManuallyAsync`
  (создаёт `confirmed` с правилом `manual`, проверяет существование,
  маркетплейсы и занятость). Автосопоставление запускается после полной
  синхронизации WB или Ozon и вручную через API.
- HTTP (Bearer, `/api/v1/catalog`): `GET /links?status=`, `GET /links/{id}`,
  `GET /links/{id}/history`, `POST /links`, `POST /links/{id}/confirm`,
  `DELETE /links/{id}` (204 идемпотентно), `POST /auto-match`,
  `GET /unmatched`. Автор действий — `sub` из JWT (`Guid?`); ошибки —
  `ProblemDetails` 400/404/409; события 2060–2063.

### COGS-модель

- Миграция `AddCostHistory`: таблица `cost_history` (`id`, `sku`
  varchar(128), `cost`, `packaging_cost`, `other_costs` `numeric(18,2)`,
  `effective_from` `date`, `note` nullable, `created_by` nullable uuid,
  `created_at`, `updated_at` nullable; уникальность `(sku, effective_from)`).
- `CostHistory`: SKU нормализуется trim + upper invariant, непустой, ≤ 128
  символов; суммы неотрицательны, не более 2 знаков после запятой и в пределах
  `numeric(18,2)`; `TotalUnitCost = Cost + PackagingCost + OtherCosts`. Запись
  на ту же `(sku, effective_from)` обновляет версию (с `updated_at`,
  сохраняя `created_by`/`created_at`).
- `CostHistoryService`: `SetCostAsync` (дата по умолчанию — сегодня UTC),
  `GetCurrentAsync(onDate)` — последняя версия на SKU с
  `effective_from <= onDate`, `GetSkuAsync` — текущая на сегодня версия и вся
  история по убыванию дат. Будущая версия не становится текущей.
- HTTP (Bearer, `/api/v1/costs`): `PUT /{sku}` (upsert версии), `GET /`
  с `?effectiveOn=yyyy-MM-dd` (по умолчанию сегодня UTC; некорректная дата →
  400), `GET /{sku}` (404 «Себестоимость не найдена»). Импорт XLSX/1С и UI —
  вне спринта 2; доступен ручной API.

## Последствия

- Реальный ключ Ozon ещё не проверялся: форматы запросов/ответов и
  retry-поведение зафиксированы тестами на WireMock; при появлении токена
  нужно сверить реальные ответы Seller API и лимиты. `PerformanceApiKey`
  хранится зашифрованным, но пока не используется (реклама — позже).
- Категория товара Ozon берётся из ответа `info/list`; если API возвращает
  только `category_id`, в `Category` пишется он.
- Остатки Ozon пишутся как `present` по складам FBO/FBS без разбивки по
  конкретным складам; заказы и продажи строятся по отправлениям, без
  финансовых транзакций и возвратов (следующие спринты).
- Привязки каталога — пара WB↔Ozon; несколько кабинетов одного маркетплейса
  и SKU-группы (одна себестоимость на несколько товаров) пока не моделируются.
  COGS хранится по SKU (`vendor_code`) без привязки к `product_id`.
- Автосопоставление запускается только после полной синхронизации и вручную;
  фоновой задачи пересчёта нет. Сопоставление WB↔Ozon и COGS доступны только
  через API — UI появится в спринте 4/7.
- `GET/PUT/DELETE /api/v1/settings/ozon/credentials`, sync-, catalog- и
  cost-эндпоинты доступны любому пользователю allowlist (ролей нет); отдельная
  таблица `audit_log` не вводилась — события пишутся в структурированные логи
  без секретов.
- Воронка, реклама, финансы/транзакции, отзывы/вопросы, возвраты, отчёты,
  поставки и цены конкурентов Ozon, импорт COGS, дашборды, XLSX, бот и AI — в
  последующих спринтах.

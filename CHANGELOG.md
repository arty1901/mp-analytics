# Changelog

Все значимые изменения проекта. Формат — [Keep a Changelog](https://keepachangelog.com/ru/1.1.0/).

## [Unreleased]

### Added

- Bootstrap монорепозитория: `.gitignore`, `.editorconfig`, `global.json`,
  локальный `dotnet-ef`, README, AGENTS.md, CHANGELOG и ADR.
- Локальная инфраструктура: PostgreSQL 17 и S3-совместимое хранилище Silo в
  `compose.yaml`, скрипты `scripts/dev-up.sh` и `scripts/dev-down.sh`.
- План спринта 0 — `docs/tasks/sprint-0.md`.
- Backend: solution из проектов `Api`, `Core`, `Infrastructure`, `Ai`, `Jobs`,
  `Contracts` и тестовых проектов; health-check `/health` и OpenAPI
  `/openapi/v1.json`; структурированные JSON-логи консоли.
- PostgreSQL/EF Core: контекст данных и миграция `InitialCreate` с таблицей
  `allowed_users`, уникальными индексами и concurrency token для
  `telegram_user_id`.
- Авторизация Mini App: валидация Telegram `initData` (включая `signature`),
  привязка allowlist по `username`/`telegram_user_id`, JWT на 1 час,
  эндпоинты `/api/v1/auth/telegram`, `/api/v1/auth/dev` (только Development)
  и `/api/v1/me`; dev-seed пользователя в Development.
- Angular 22 Mini App: определение Telegram, `ready()`/`expand()`, заглушка
  вне Telegram, маршрут «Сводка», Angular Material, hash-роутинг, прокси
  `/api` и `/health`, unit-тесты на Vitest, ESLint и Prettier.
- CI (`.github/workflows/ci.yml`): backend (build, tests, format), frontend
  (lint, format, tests, build), валидация `compose.yaml`; Dependabot для
  NuGet, npm и GitHub Actions.
- ADR 0001 (стек и структура), ADR 0002 (локальный S3), ADR 0003
  (аутентификация и allowlist).
- Спринт 1 (коннектор Wildberries): план `docs/tasks/sprint-1.md`, ADR 0004.
- Миграция `AddWbIntegration`: таблицы `accounts`, `products`,
  `prices_snapshot`, `stocks_snapshot`, `orders`, `order_items`, `sales`,
  `sync_runs` (частичный уникальный индекс активного запуска на аккаунт),
  `raw_payloads`; `Guid` v7, `numeric(18,2)` для денег, `timestamptz` UTC.
- Шифрованное хранение токена WB (AES-256-GCM, `Security:TokenEncryptionKey`),
  проверка валидности через `/ping`, замена и удаление; API
  `GET/PUT/DELETE /api/v1/settings/wb/token` (Bearer, токен не возвращается).
- WB-коннектор за `IWbClient`: `LiveWbClient` (пагинация карточек и цен,
  rate limiting по методам, retry/backoff с `Retry-After`, WireMock-тесты) и
  детерминированный `MockWbClient` (12 товаров, 3 склада, 30 дней заказов и
  продаж с отменами и возвратами); переключение `Integrations:Wb:Mode`.
- Синхронизация `WbSyncRunner`: типы `full`/`orders_stocks`, первый backfill
  30 дней, инкрементальное окно с перекрытием 10 минут, идемпотентные upsert,
  raw-слой с TTL 90 дней, защита от параллельных запусков (409), восстановление
  зависших `running`-запусков при старте в Development; API `POST /api/v1/sync`
  (202, фоновая очередь) и `GET /api/v1/sync/status` (счётчики, свежесть).
- Quartz-расписание: полная синхронизация ежедневно 03:00 МСК, заказы/остатки
  каждые 30 минут 09:00–21:00 МСК, очистка просроченных `raw_payloads`;
  отключается `Sync:Scheduling:Enabled=false`.
- Development: seed WB-аккаунта с mock-токеном (`Dev:SeedMockWbAccount`) и
  скрипт `scripts/seed-demo.sh` для демонстрации 30-дневной синхронизации.
- Спринт 2 (Ozon, единый каталог WB+Ozon, COGS): план `docs/tasks/sprint-2.md`,
  ADR 0005.
- Шифрованное хранение кредов Ozon (`Client-Id`, `Api-Key`, опциональный
  `PerformanceApiKey`, AES-256-GCM через общий `ISecretProtector`), валидация
  через Seller API, API `GET/PUT/DELETE /api/v1/settings/ozon/credentials`
  (ключи не возвращаются и не логируются); в Development — seed Ozon-аккаунта
  с mock-кредами (`Dev:SeedMockOzonAccount`).
- Ozon-коннектор за `IOzonClient`: `LiveOzonClient` (заголовки `Client-Id`/
  `Api-Key`, методы `/v3/product/list`, `/v3/product/info/list`,
  `/v5/product/info/prices`, `/v4/product/info/stocks`,
  `/v3/posting/fbo/list`, `/v4/posting/fbs/list`, WireMock-тесты) и
  детерминированный `MockOzonClient` (12 товаров, цены, остатки FBO/FBS,
  30 дней отправлений FBO/FBS); общий с WB `ApiRequestExecutor` (retry/backoff,
  `Retry-After`, rate limiting); переключение `Integrations:Ozon:Mode`.
- Обобщённая синхронизация: `ISyncRunner`, `IWbSyncRunner : ISyncRunner`,
  `IOzonSyncRunner`, базовый `MarketplaceSyncRunner` и общий
  `SyncUpsertStore`; `OzonSyncRunner` (каталог, цены, остатки, отправления,
  продажи только по `delivered`, raw-слой `ozon.*` с TTL 90 дней);
  `POST /api/v1/sync` и `GET /api/v1/sync/status` поддерживают `marketplace`
  (`wb` по умолчанию, `ozon`), параллельные запуски независимы по аккаунтам.
- Quartz-задачи Ozon: `ozon-full-sync` (ежедневно 03:00 МСК) и
  `ozon-orders-stocks-sync` (каждые 30 минут 09:00–21:00 МСК); всего 5 job'ов.
- Единый каталог WB+Ozon: миграция `AddCatalogLinks` (`product_links` с
  частичными уникальными индексами активных привязок, `product_link_history`),
  автосопоставление по баркоду (приоритет) и артикулу (trim, регистронезависимо)
  с пропуском неоднозначных товаров и разъединённых пар, ручные операции
  confirm/unlink/manual link, история с автором из JWT, API `/api/v1/catalog`
  (`links`, `links/{id}`, `history`, `confirm`, `auto-match`, `unmatched`);
  автосопоставление запускается после полной синхронизации.
- COGS-модель: миграция `AddCostHistory` (`cost_history`, уникальность
  `(sku, effective_from)`), версии себестоимости с `effective_from`,
  нормализация SKU (trim + upper), валидация сумм (`numeric(18,2)`, не
  отрицательны, ≤ 2 знаков), выбор актуальной версии на дату, API
  `/api/v1/costs` (`PUT /{sku}`, `GET /?effectiveOn=`, `GET /{sku}`).
- `scripts/seed-demo.sh` синхронизирует WB и Ozon (mock) и печатает сводку
  каталога (suggested/confirmed/несопоставленные товары).
- Спринт 3 (метрики, P&L, XLSX-отчёты в S3, Telegram-бот): план
  `docs/tasks/sprint-3.md`, ADR 0006, реестр метрик `docs/metrics.md`.
- Количество единиц в позициях: миграция `AddLineQuantities`
  (`order_items.quantity`, `sales.quantity`; WB — 1 и -1 для сторно, Ozon —
  количество из отправления); GMV, COGS и счётчики единиц считаются по
  количеству, сторно уменьшает нетто.
- Семантический слой метрик и P&L: МСК-периоды (`MoscowTime`, включительные
  даты, по умолчанию 30 дней, максимум 366, предыдущий период той же длины),
  `MetricRegistry` (13 доступных метрик и 9 финансовых/рекламных с
  `available = false`), чистый `SummaryMetricsCalculator`,
  `SummaryMetricsService`, `MetricsRepository` (EF Core, один запрос фактов),
  API `GET /api/v1/dashboard/summary` (периоды, маркетплейсы, дни, SKU,
  категории, `notAvailable`) и `GET /api/v1/metrics`; dev-seed mock-COGS для
  14 SKU (`Dev:SeedMockCosts`).
- S3-хранилище: `IFileStorage` / `S3FileStorage` (AWSSDK.S3, `ForcePathStyle`),
  настройки `Storage:*`, идемпотентное создание бакета, lifecycle-правило
  `reports/` на 30 дней, presigned GET-ссылки, `StorageException` без секретов;
  в Development бакет и правило создаются при старте; интеграционные тесты
  поднимают Silo рядом с PostgreSQL.
- XLSX-отчёты: `ReportDocument`, `IReportExporter`, `XlsxReportExporter`
  (ClosedXML 0.105.1) с листами «Сводка», «По SKU», «По дням», «По
  категориям».
- Асинхронные отчёты: миграция `AddReportJobs` (`report_jobs` со статусами
  `queued`/`running`/`succeeded`/`failed`/`expired`, индексы), `ReportService`,
  `ReportProcessor` (S3-ключ `reports/{yyyy}/{MM}/{id}.xlsx`, имя
  `report-summary-{from}_{to}[-wb|-ozon].xlsx`), `ReportCleanupService`,
  in-memory очередь `ReportJobDispatcher` + `ReportBackgroundWorker`; API
  `/api/v1/reports` (`POST /` 202 + `Location`, `GET /`, `GET /{id}` с
  presigned-ссылкой на 24 часа только для `succeeded` и неистёкших); при
  старте Development зависшие `queued`/`running` помечаются `failed`.
- Telegram-бот: `Telegram:WebhookSecret` (обязателен в Production) и
  `Telegram:ApiBaseUrl` (override Bot API), `POST /telegram/webhook` с
  constant-time проверкой `X-Telegram-Bot-Api-Secret-Token` (SHA-256) и
  `ProblemDetails` 401/400, `TelegramUpdateDispatcher` +
  `TelegramUpdateWorker`; команды `/start`, `/help`, `/summary [дней]`,
  `/report [дней]` (1..90, по умолчанию 7/30) с проверкой allowlist по
  `telegram_user_id`; `SummaryTextFormatter`; `TelegramMessageSplitter`
  (чанки ≤ 4096); `TelegramBotMessenger` на Telegram.Bot 22.x (ретраи до 3
  попыток на 429/5xx/сеть, безопасный `TelegramApiException` без URL токена);
  `ReportDeliveryService` — XLSX-файл в чат (≤ 20 МиБ) или presigned-ссылка,
  фиксация `delivered_at`/`delivery_error`.
- Quartz-расписание отчётов: `daily-digest` (`Reports:Scheduling:DailyDigestCron`,
  `0 0 9 * * ?` — дайджест за предыдущий день МСК, 09:00 МСК), `weekly-report`
  (`WeeklyReportCron`, `0 0 9 ? * 2` — отчёт за прошлую неделю пн–вс,
  понедельник 09:00 МСК), `report-cleanup` (`ReportCleanupCron`,
  `0 45 3 * * ?`); всего 8 job'ов, часовой пояс `Sync:Scheduling:TimeZone`,
  валидация cron'ов при старте (`ReportsScheduling`), `Sync:Scheduling:Enabled=false`
  отключает всё расписание; `TelegramDigestService` рассылает дайджест и
  создаёт недельные отчёты каждому активному получателю.
- `scripts/seed-demo.sh` дополнительно печатает P&L-сводку и создаёт
  XLSX-отчёт через API, печатая presigned-ссылку.

### Changed

- Локальное S3-хранилище — Silo вместо MinIO (ADR 0002); `docs/PLAN.md`
  обновлён до версии 1.1.

### Security

- Проверка `initData` с constant-time сравнением HMAC, ограничением возраста
  `auth_date` и кодом ответа 401/403 без раскрытия деталей.
- JWT-ключ в Production обязателен и задаётся через окружение; в Development
  используется эфемерный ключ; `initData`, токены и персональные данные не
  логируются.
- Зафиксированы `Microsoft.Bcl.Cryptography` 10.0.16 (устранение
  high-severity advisory в транзитивной зависимости) и
  `Microsoft.EntityFrameworkCore.Relational` 10.0.16 (согласование версий).
- Токен WB хранится только в зашифрованном виде (AES-256-GCM, случайный
  nonce, AAD версии формата); ключ шифрования в Production обязателен и
  задаётся через окружение. Токен не возвращается API и не попадает в логи
  (покрыто тестами); сообщения ошибок WB-клиента и `sync_runs` не содержат
  токен.
- Креды Ozon (`Client-Id`, `Api-Key`, `PerformanceApiKey`) хранятся только
  зашифрованными тем же AES-256-GCM; не возвращаются API (только
  `hasPerformanceKey`), не попадают в логи, ответы ошибок, сообщения
  `sync_runs` и `raw_payloads` (покрыто тестами). Пустые/отклонённые ключи и
  недоступность Ozon API не затирают сохранённые креды.
- Секрет вебхука Telegram сравнивается constant-time по SHA-256; неверный
  секрет → 401 без логирования присланного значения. Логи бота не содержат
  bot token, webhook secret, текст сообщения, `chat_id` и `telegram_user_id`
  (покрыто тестами); ошибки Telegram API заменяются безопасным
  `TelegramApiException` без внутреннего исключения и URL с токеном.
- Ключи S3 (`Storage:AccessKey`/`SecretKey`) в Production обязательны и
  задаются через окружение; ошибки хранилища оборачиваются в `StorageException`
  без секретов. Presigned-ссылки на отчёты выдаются только для `succeeded` и
  неистёкших job'ов с ограниченным TTL (24 часа по умолчанию).
- Новые внешние пакеты с централизованными версиями: `ClosedXML` 0.105.1,
  `AWSSDK.S3` 4.1.100.2, `Telegram.Bot` 22.10.5.2.

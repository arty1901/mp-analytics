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

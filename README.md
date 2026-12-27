# MP Analytics

Telegram-бот и Telegram Mini App для аналитики продавца на Wildberries и Ozon:
дашборды, отчёты XLSX, алерты и ИИ-аналитика.

Спецификация — [docs/PLAN.md](docs/PLAN.md). Значимые решения —
[docs/adr/](docs/adr/), планы задач — [docs/tasks/](docs/tasks/).

## Текущее состояние

Спринт 0: монорепозиторий, локальный стенд (PostgreSQL + S3), скелет .NET 10
API с health-check и OpenAPI, миграция `allowed_users`, валидация Telegram
`initData`, allowlist + JWT + dev-auth, скелет Angular 22 с заглушкой
«Сводка», CI.

Спринт 1: коннектор Wildberries — шифрованное хранение токена (AES-256-GCM),
валидация/замена/удаление через `/api/v1/settings/wb/token`, каталог, цены,
остатки, заказы и продажи, журнал `sync_runs`, raw-слой с TTL 90 дней,
ручная синхронизация и статус (`POST /api/v1/sync`, `GET /api/v1/sync/status`),
Quartz-расписание (полная — ежедневно, заказы/остатки — каждые 30 минут в
рабочие часы МСК), mock-режим с 30-дневными фикстурами. Онлайн-клиент WB и
mock-клиент покрыты тестами; следующий шаг — спринт 2 (Ozon, SKU, COGS).

## Стек

| Слой | Технологии |
|---|---|
| Backend | .NET 10, ASP.NET Core Minimal API, EF Core 10, Npgsql, JWT Bearer, Quartz.NET, AES-256-GCM |
| БД | PostgreSQL 17 |
| Файлы | S3-совместимое хранилище; локально Silo (см. ADR 0002) |
| Frontend | Angular 22, Angular Material, Vitest, ESLint, Prettier, hash-роутинг |
| Тесты | xUnit, Testcontainers, WireMock.Net; Playwright — в следующих спринтах |
| Инфраструктура | Docker Compose, GitHub Actions, Dependabot |

## Структура

```
docs/
  PLAN.md               спецификация (источник правды)
  adr/                  архитектурные решения
  tasks/                планы задач и спринтов
backend/
  MpAnalytics.sln
  src/MpAnalytics.Api/            хост, REST API, auth, health, OpenAPI
  src/MpAnalytics.Core/           домен, initData, allowlist, опции
  src/MpAnalytics.Infrastructure/ EF Core, PostgreSQL, репозитории, миграции
  src/MpAnalytics.Ai/             задел под ИИ-слой
  src/MpAnalytics.Jobs/           задел под Quartz-задачи
  src/MpAnalytics.Contracts/      DTO
  tests/MpAnalytics.UnitTests/
  tests/MpAnalytics.IntegrationTests/
web/                              Angular 22 Mini App
scripts/                          dev-up.sh, dev-down.sh, seed-demo.sh
compose.yaml                      PostgreSQL 17 + S3 (Silo)
.github/workflows/ci.yml          backend, frontend, compose
```

## Требования

- .NET SDK 10.0.401 (зафиксирован в `global.json`);
- Node.js 24.15+ (зафиксировано в `.nvmrc`);
- Docker Engine/Desktop с Docker Compose;
- локальный `dotnet-ef` восстанавливается командой `dotnet tool restore`.

## Быстрый старт

### 1. Локальная инфраструктура

```bash
cp .env.example .env   # необязательно: в compose есть значения по умолчанию
./scripts/dev-up.sh    # PostgreSQL 17 + S3 (Silo), ждёт healthcheck
```

По умолчанию PostgreSQL доступен на `localhost:5432` (БД `mp_analytics`,
пользователь `postgres` / пароль `postgres`), S3 API — на
`http://localhost:9000`, консоль — на `http://localhost:9001`. Порт и
доступы меняются через `.env` (см. `.env.example`). Данные лежат в named
volumes; `./scripts/dev-down.sh --volumes` удаляет их.

### 2. Backend

```bash
dotnet tool restore
dotnet run --project backend/src/MpAnalytics.Api
```

В Development API слушает `http://localhost:5080`, при старте применяет
миграции, создаёт dev-запись allowlist (`dev`) и при
`Dev:SeedMockWbAccount=true` (по умолчанию в Development) — WB-аккаунт с
mock-токеном, если креды ещё не заданы. Доступные адреса:

- `GET http://localhost:5080/health` — health-check API и PostgreSQL;
- `GET http://localhost:5080/openapi/v1.json` — OpenAPI;
- `POST http://localhost:5080/api/v1/auth/dev` — dev-токен (только
  Development);
- `GET http://localhost:5080/api/v1/me` — текущий пользователь по
  `Authorization: Bearer <token>`;
- `GET/PUT/DELETE http://localhost:5080/api/v1/settings/wb/token` — статус,
  установка/замена (`{ "token": "..." }`) и удаление токена WB (Bearer);
- `POST http://localhost:5080/api/v1/sync` (`{ "type": "full" }` или
  `"orders_stocks"`, по умолчанию `full`) — ручная синхронизация (Bearer, 202);
- `GET http://localhost:5080/api/v1/sync/status` — активный/последний запуск,
  счётчики, свежесть данных (Bearer).

Пример проверки авторизации:

```bash
curl -X POST http://localhost:5080/api/v1/auth/dev
curl -H "Authorization: Bearer <accessToken>" http://localhost:5080/api/v1/me
```

### Демонстрация mock-синхронизации WB (30 дней данных)

В Development включён mock-режим (`Integrations:Wb:Mode=Mock`). Запустите API и
выполните:

```bash
./scripts/seed-demo.sh
```

Скрипт делает dev-auth, запускает полную синхронизацию и ждёт завершения,
печатая счётчики (`products`, `prices`, `stocks`, `orders`, `sales`). В
PostgreSQL появятся 12 товаров, снимки цен и остатков по 3 складам, заказы и
продажи за 30 дней (с отменами и возвратами), записи `sync_runs` и
`raw_payloads`. Ручной вариант через curl:

```bash
TOKEN=$(curl -fsS -X POST http://localhost:5080/api/v1/auth/dev | python3 -c 'import json,sys; print(json.load(sys.stdin)["accessToken"])')
curl -fsS -X POST http://localhost:5080/api/v1/sync -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" -d '{"type":"full"}'
curl -fsS http://localhost:5080/api/v1/sync/status -H "Authorization: Bearer $TOKEN"
```

Проверить данные можно в PostgreSQL:

```bash
docker compose exec postgres psql -U postgres -d mp_analytics -c \
  "select (select count(*) from products) as products, (select count(*) from orders) as orders, (select count(*) from sales) as sales, (select count(*) from raw_payloads) as raw_payloads;"
```

### 3. Frontend

```bash
cd web
npm ci
npm start
```

Angular dev server — `http://localhost:4200`, запросы `/api` и `/health`
проксируются на `http://localhost:5080` (`web/proxy.conf.json`). Вне
Telegram приложение показывает заглушку «Откройте приложение через
Telegram»; внутри Telegram — маршрут «Сводка». Реальный вход в Mini App
появится в спринте 4.

## Конфигурация

Backend читает стандартные .NET-конфиги; секреты задаются переменными
окружения (двойное подчёркивание — разделитель секций):

| Ключ | Значение |
|---|---|
| `ConnectionStrings:Postgres` | Строка подключения к PostgreSQL. В Development задана в `appsettings.Development.json`. |
| `Telegram:BotToken` | Токен бота. В Development — явно фиктивный placeholder; в Production обязателен. |
| `Security:TokenEncryptionKey` | Base64-ключ AES-256-GCM (ровно 32 байта) для шифрования токенов WB/Ozon at rest. В Production обязателен и задаётся только через секреты; в Development — явно помеченный placeholder. |
| `Integrations:Wb:Mode` | `Mock` (Development, фикстуры за 30 дней) или `Live` (HTTP-клиент WB, по умолчанию вне Development). |
| `Integrations:Wb:*` | Базовые URL хостов WB, таймаут, `MaxRetries`, `RetryBaseDelay`, размеры страниц `CardsPageSize`/`PricesPageSize`, лимиты запросов в минуту `CardsPerMinute`/`PricesPerMinute`/`StocksPerMinute`/`OrdersPerMinute`/`SalesPerMinute`. |
| `Sync:InitialBackfillDays` | Глубина первого backfill заказов/продаж (по умолчанию 30 дней). |
| `Sync:OverlapMinutes` | Перекрытие окна инкрементальной синхронизации (по умолчанию 10 минут). |
| `Sync:RawRetentionDays` | TTL записей `raw_payloads` (по умолчанию 90 дней). |
| `Sync:Scheduling:*` | `Enabled`, `TimeZone` (`Europe/Moscow`), `FullSyncCron` (`0 0 3 * * ?` — ежедневно 03:00 МСК), `OrdersStocksCron` (`0 0/30 9-21 * * ?` — каждые 30 минут 09:00–21:00 МСК), `RawCleanupCron` (`0 30 3 * * ?`). |
| `Dev:SeedMockWbAccount` | В Development создавать WB-аккаунт с mock-токеном при старте (в Development — `true`). |
| `Telegram:InitDataMaxAge` | Максимальный возраст `initData`. Формат .NET `TimeSpan`; 24 часа = `1.00:00:00`. |
| `Jwt:SigningKey` | Ключ подписи JWT (не менее 32 байт). В Production обязателен и задаётся только через секреты. В Development при отсутствии генерируется эфемерный ключ. |
| `Jwt:Issuer`, `Jwt:Audience`, `Jwt:Lifetime` | Параметры JWT; по умолчанию `mp-analytics`, `mp-analytics-api`, 1 час. |
| `Dev:AllowlistUsername` | Имя dev-пользователя, создаваемого в Development (по умолчанию `dev`). |

Переменные окружения: `ConnectionStrings__Postgres`, `Telegram__BotToken`,
`Jwt__SigningKey`, `Security__TokenEncryptionKey`, `Integrations__Wb__Mode` и
другие ключи через `__`. Значения из `.env` используются только Docker Compose
и не подставляются в .NET-конфигурацию.

В Production запуск без `Telegram:BotToken`, `Jwt:SigningKey` или
`Security:TokenEncryptionKey` завершается ошибкой валидации опций. Миграции в
Development применяются автоматически; в Production их нужно запускать явно.
В Development при рестарте «зависшие» `sync_runs` со статусом `running`
помечаются `failed`.

## Миграции

```bash
dotnet ef migrations add <Name> \
  --project backend/src/MpAnalytics.Infrastructure \
  --startup-project backend/src/MpAnalytics.Api \
  --output-dir Persistence/Migrations
```

Миграции создаются только через EF Core. Сгенерированные файлы сохраняют
исходную форму (block namespace/BOM) — это исключение настроено в
`.editorconfig` для папки `Migrations`.

## Проверки

```bash
# backend
dotnet restore backend/MpAnalytics.sln
dotnet build backend/MpAnalytics.sln -c Release --no-restore
dotnet test backend/MpAnalytics.sln -c Release --no-build
dotnet format backend/MpAnalytics.sln --verify-no-changes --no-restore

# frontend
cd web
npm ci
npm run lint
npm run format:check
npm test -- --watch=false
npm run build
```

Интеграционные тесты поднимают PostgreSQL 17 через Testcontainers, поэтому
нужен запущенный Docker. CI (`.github/workflows/ci.yml`) выполняет эти же
проверки и валидирует `compose.yaml`. Сборка Docker-образов появится вместе с
deploy-артефактами.

## Ограничения спринта 1

- Нет аудита входов/действий в отдельной таблице `audit_log`, rate limiting
  auth-эндпоинтов и CSP-заголовков (события токена и синхронизации — в
  структурированных логах).
- Angular ещё не раздаётся из API/Caddy, не выполняет вход по `initData` и не
  содержит UI настроек/синхронизации — это спринт 4.
- Нет Dockerfile, `compose.prod.yaml`, Caddy и реального Telegram-туннеля.
- Реальный токен WB ещё не проверялся: формат запросов/ответов и лимиты
  зафиксированы тестами на WireMock; mock-режим не требует токена.
- Ozon-коннектор, сопоставление SKU WB/Ozon, COGS — спринт 2. Воронка,
  реклама, финансы, отзывы/вопросы, возвраты, поставки и тарифы WB — в
  последующих спринтах.
- Расписание Quartz использует in-memory job store (один инстанс API);
  расписание отключается `Sync:Scheduling:Enabled=false`.

## Документация

- [docs/PLAN.md](docs/PLAN.md) — требования, архитектура, план;
- [docs/tasks/sprint-0.md](docs/tasks/sprint-0.md) — план спринта 0;
- [docs/tasks/sprint-1.md](docs/tasks/sprint-1.md) — план спринта 1;
- [docs/adr/](docs/adr/) — принятые архитектурные решения (0001–0004);
- [AGENTS.md](AGENTS.md) — правила работы для AI-агентов;
- [CHANGELOG.md](CHANGELOG.md) — история изменений.

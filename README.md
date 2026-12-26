# MP Analytics

Telegram-бот и Telegram Mini App для аналитики продавца на Wildberries и Ozon:
дашборды, отчёты XLSX, алерты и ИИ-аналитика.

Спецификация — [docs/PLAN.md](docs/PLAN.md). Значимые решения —
[docs/adr/](docs/adr/), планы задач — [docs/tasks/](docs/tasks/).

## Текущее состояние

Спринт 0 реализован: монорепозиторий, локальный стенд (PostgreSQL + S3),
скелет .NET 10 API с health-check и OpenAPI, миграция `allowed_users`,
валидация Telegram `initData`, allowlist + JWT + dev-auth, скелет Angular 22
с заглушкой «Сводка», CI. Авторизация покрыта unit- и интеграционными
тестами. Следующий шаг — спринт 1 (коннектор Wildberries).

## Стек

| Слой | Технологии |
|---|---|
| Backend | .NET 10, ASP.NET Core Minimal API, EF Core 10, Npgsql, JWT Bearer |
| БД | PostgreSQL 17 |
| Файлы | S3-совместимое хранилище; локально Silo (см. ADR 0002) |
| Frontend | Angular 22, Angular Material, Vitest, ESLint, Prettier, hash-роутинг |
| Тесты | xUnit, Testcontainers; WireMock.Net и Playwright — в следующих спринтах |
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
scripts/                          dev-up.sh, dev-down.sh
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
миграции и создаёт dev-запись allowlist (`dev`). Доступные адреса:

- `GET http://localhost:5080/health` — health-check API и PostgreSQL;
- `GET http://localhost:5080/openapi/v1.json` — OpenAPI;
- `POST http://localhost:5080/api/v1/auth/dev` — dev-токен (только
  Development);
- `GET http://localhost:5080/api/v1/me` — текущий пользователь по
  `Authorization: Bearer <token>`.

Пример проверки:

```bash
curl -X POST http://localhost:5080/api/v1/auth/dev
curl -H "Authorization: Bearer <accessToken>" http://localhost:5080/api/v1/me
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
| `Telegram:InitDataMaxAge` | Максимальный возраст `initData`. Формат .NET `TimeSpan`; 24 часа = `1.00:00:00`. |
| `Jwt:SigningKey` | Ключ подписи JWT (не менее 32 байт). В Production обязателен и задаётся только через секреты. В Development при отсутствии генерируется эфемерный ключ. |
| `Jwt:Issuer`, `Jwt:Audience`, `Jwt:Lifetime` | Параметры JWT; по умолчанию `mp-analytics`, `mp-analytics-api`, 1 час. |
| `Dev:AllowlistUsername` | Имя dev-пользователя, создаваемого в Development (по умолчанию `dev`). |

Переменные окружения: `ConnectionStrings__Postgres`, `Telegram__BotToken`,
`Jwt__SigningKey`. Значения из `.env` используются только Docker Compose и
не подставляются в .NET-конфигурацию.

В Production запуск без `Telegram:BotToken` или `Jwt:SigningKey` завершается
ошибкой валидации опций. Миграции в Development применяются автоматически;
в Production их нужно запускать явно.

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

## Ограничения спринта 0

- Нет аудита входов/действий, rate limiting auth-эндпоинтов и CSP-заголовков.
- Angular ещё не раздаётся из API/Caddy и не выполняет вход по `initData` —
  это спринт 4.
- Нет Dockerfile, `compose.prod.yaml`, Caddy и реального Telegram-туннеля.
- Реальные токены WB/Ozon, бот-токен и себестоимость появятся позже;
  предусмотрены placeholder-значения и mock-режим в следующих спринтах.

## Документация

- [docs/PLAN.md](docs/PLAN.md) — требования, архитектура, план;
- [docs/tasks/sprint-0.md](docs/tasks/sprint-0.md) — план спринта 0;
- [docs/adr/](docs/adr/) — принятые архитектурные решения (0001–0003);
- [AGENTS.md](AGENTS.md) — правила работы для AI-агентов;
- [CHANGELOG.md](CHANGELOG.md) — история изменений.

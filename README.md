# MP Analytics

Telegram-бот и Telegram Mini App для аналитики продавца на Wildberries и Ozon:
дашборды, отчёты XLSX, алерты и ИИ-аналитика.

Спецификация и единый источник правды — [docs/PLAN.md](docs/PLAN.md).
План текущего спринта — [docs/tasks/sprint-0.md](docs/tasks/sprint-0.md),
значимые решения — [docs/adr/](docs/adr/).

## Стек

| Слой | Технологии |
|---|---|
| Backend | .NET 10, ASP.NET Core Minimal API, EF Core 10, Npgsql |
| БД | PostgreSQL 17 |
| Файлы | S3-совместимое хранилище (локально Silo, см. ADR 0002) |
| Frontend | Angular 22, Angular Material, Chart.js, hash-роутинг |
| Тесты | xUnit, Testcontainers, WireMock.Net, Playwright |
| Инфраструктура | Docker Compose, GitHub Actions |

## Структура репозитория

```
docs/                 спецификация, ADR, планы задач
scripts/              локальные скрипты
backend/              .NET solution и проекты
web/                  Angular Mini App
compose.yaml          локальные PostgreSQL и S3
```

Структура backend и web наполняется в спринте 0.

## Требования

- .NET SDK 10.0.401 (версия зафиксирована в `global.json`);
- Node.js 24.15+ (поддерживается 26.x);
- Docker Desktop / Docker Engine с Docker Compose;
- `dotnet tool restore` для локального `dotnet-ef`.

## Локальная инфраструктура

```bash
cp .env.example .env   # необязательно: есть значения по умолчанию
./scripts/dev-up.sh    # PostgreSQL 17 + S3 (Silo) с ожиданием healthcheck
./scripts/dev-down.sh  # остановить; --volumes удалит данные
```

По умолчанию:

- PostgreSQL — `localhost:5432`, БД `mp_analytics`, пользователь `postgres`
  (пароль `postgres`, только для локальной разработки);
- S3 API — `http://localhost:9000`, консоль — `http://localhost:9001`,
  доступы из `.env.example`.

## Документация

- [docs/PLAN.md](docs/PLAN.md) — требования, архитектура, план реализации;
- [docs/tasks/sprint-0.md](docs/tasks/sprint-0.md) — текущий спринт;
- [docs/adr/](docs/adr/) — принятые архитектурные решения;
- [AGENTS.md](AGENTS.md) — правила работы для AI-агентов;
- [CHANGELOG.md](CHANGELOG.md) — история изменений.

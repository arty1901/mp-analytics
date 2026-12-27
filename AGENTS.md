# AGENTS.md

Краткая инструкция для AI-агентов, работающих с репозиторием mp-analytics.

## Источник правды

1. [docs/PLAN.md](docs/PLAN.md) — требования, архитектура и план продукта.
2. [docs/tasks/](docs/tasks/) — письменные ТЗ на задачи.
3. [docs/adr/](docs/adr/) — принятые архитектурные решения.
4. [docs/metrics.md](docs/metrics.md) — реестр метрик (появится в спринте 3).

Если реализация расходится со спецификацией, сначала зафиксируйте решение в
ADR (или в ledger текущей задачи), затем обновляйте код. Не переписывайте
спецификацию молча.

## Структура

```
backend/
  MpAnalytics.sln
  Directory.Build.props
  Directory.Packages.props
  src/MpAnalytics.{Api,Core,Infrastructure,Ai,Jobs,Contracts}
  tests/MpAnalytics.{UnitTests,IntegrationTests}
web/                  Angular 22 Mini App
docs/                 PLAN.md, tasks/, adr/
scripts/              dev-up.sh, dev-down.sh
compose.yaml          PostgreSQL 17 + Silo (S3)
.github/              CI, Dependabot
```

Зависимости проектов: `Api → Core, Infrastructure, Ai, Jobs, Contracts`;
`Infrastructure → Core, Contracts`; `Ai → Core`; `Jobs → Core,
Infrastructure`; `Contracts` без зависимостей. Циклы запрещены.

## Команды

```bash
# локальная инфраструктура
./scripts/dev-up.sh
./scripts/seed-demo.sh
./scripts/dev-down.sh

# backend
dotnet tool restore
dotnet restore backend/MpAnalytics.sln
dotnet build backend/MpAnalytics.sln -c Release
dotnet test backend/MpAnalytics.sln -c Release --no-build
dotnet format backend/MpAnalytics.sln --verify-no-changes
dotnet run --project backend/src/MpAnalytics.Api

# миграции
dotnet ef migrations add <Name> \
  --project backend/src/MpAnalytics.Infrastructure \
  --startup-project backend/src/MpAnalytics.Api \
  --output-dir Persistence/Migrations

# frontend
cd web
npm ci
npm run lint
npm run format:check
npm test -- --watch=false
npm run build
npm start
```

Интеграционные тесты используют Testcontainers и требуют запущенный Docker.
Сгенерированные EF-миграции не форматируются вручную: для папки `Migrations`
стилевые правила отключены в `.editorconfig`.

## Конвенции

- Backend: .NET 10, C# latest, nullable, file-scoped namespaces, Minimal API,
  тонкий API-слой, вертикальные срезы внутри модулей.
- Domain-логика — в `MpAnalytics.Core` без EF Core и HTTP; EF Core,
  коннекторы, S3, XLSX и Telegram-инфраструктура — в
  `MpAnalytics.Infrastructure`.
- EF Core code-first, snake_case в БД, `Guid` v7 для сущностей, `bigint` для
  Telegram ID, `numeric(18,2)` для денег, `timestamptz` UTC для времени.
- Ошибки API — `ProblemDetails` (RFC 7807); даты — ISO UTC, отображение — МСК.
- Frontend: standalone-компоненты, signals, `OnPush`, lazy routes,
  functional guards/interceptors, без NgRx.
- Идентичность Mini App в спринте 0 — запись `allowed_users`; JWT `sub` — её
  `Guid` (ADR 0003). Отдельная таблица `users` появится вместе с
  профилем/настройками.
- В Development допускается явно фиктивный `Telegram:BotToken`;
  `Jwt:SigningKey` там генерируется эфемерно при отсутствии, а в Production
  оба секрета обязательны и задаются только через окружение.
- TDD: сначала падающий тест, затем минимальная реализация; красный тест
  нельзя «забыть».
- Коммиты — conventional commits, короткие ветки, PR + self-review,
  squash-merge.

## Запреты

- Не коммитить и не пушить в `main`; работать в отдельной ветке. Пуш и merge —
  только по явному разрешению человека.
- Не коммитить секреты, `.env`, реальные токены бота, WB/Ozon и JWT-ключи.
- Не логировать `initData`, JWT, токены и персональные данные.
- Не вычислять бизнес-метрики в LLM; числа считает детерминированный слой.
- Не менять `docs/PLAN.md` без ADR и записи в истории изменений.
- Не добавлять пакеты без необходимости и без централизованной версии в
  `Directory.Packages.props`.

## Definition of Done

Код + тесты + миграция (если менялась схема) + логи + feature flag (если
нужен) + демонстрация + запись в `CHANGELOG.md`/ADR + зелёные сборка, тесты и
линтеры.

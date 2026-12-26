# Sprint 0 Implementation Plan — Repository and Auth Foundation

> **For agentic workers:** REQUIRED SUB-SKILL: use `executing-plans` to
> implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for
> tracking.

**Статус:** реализовано 2026-12-26 в ветке `chore/sprint-0-foundation`; итог — в `CHANGELOG.md`, решения — в ADR 0002/0003.

**Goal:** получить рабочий локальный стенд mp-analytics и покрытую тестами
авторизацию Telegram Mini App (валидация `initData`, allowlist, JWT,
dev-auth), а также скелет Angular с заглушкой «Сводка».

**Architecture:** модульный монолит на .NET 10 (Minimal API), PostgreSQL 17,
Angular 22, локальные PostgreSQL + MinIO в Docker Compose. Авторизация
вынесена в `MpAnalytics.Core` (чистая логика), хранение — в
`MpAnalytics.Infrastructure` (EF Core), HTTP-слой — в `MpAnalytics.Api`.

**Tech Stack:** .NET 10.0.401, ASP.NET Core Minimal API, EF Core 10 + Npgsql,
JWT Bearer, xUnit, Testcontainers, WireMock (позже), Angular 22 + Angular
Material + Vitest, ESLint + Prettier, Docker Compose.

**Spec:** `docs/PLAN.md` (v1.0).

## Global Constraints

- Язык интерфейса и документации продукта — русский; локаль ru-RU, МСК, RUB,
  даты `гггг.мм.дд`.
- SDK .NET 10 (`global.json`), Angular 22, PostgreSQL 17.
- Деньги — `numeric(18,2)`, время — `timestamptz` UTC, ID сущностей — `Guid`
  v7, Telegram ID — `bigint`, имена таблиц/колонок — snake_case, миграции
  только EF Core.
- `initData`: HMAC-SHA256 с ключом `HMAC_SHA256("WebAppData", bot_token)`;
  в data-check-string входят **все** поля, кроме `hash` (включая `signature`,
  если оно присутствует); `auth_date` не старше 24 часов; сравнение хешей —
  constant-time.
- JWT живёт 1 час; в токене `sub` = `allowed_users.id`; при 401 клиент
  переавторизуется по `initData` (реализация клиента — спринт 4).
- Dev-auth регистрируется только в `Development`; вне Telegram Mini App
  показывает заглушку.
- Секреты не коммитятся; `initData`, токены и персональные данные не пишутся
  в логи. В Development допускается явно помеченный фиктивный bot token.
- Пакеты управляются централизованно (`Directory.Packages.props`).
- TDD: сначала падающий тест, затем минимальная реализация. Каждая задача
  заканчивается зелёными тестами и отдельным коммитом.
- Агент не коммитит в `main`; работа идёт в ветке `chore/sprint-0-foundation`.

## Review Focus

1. `initData` с полем `signature`: проверка `hash` должна включать `signature`
   в data-check-string (исключается только `hash`), иначе реальные входы из
   Telegram ломаются.
2. Первичная привязка: username из allowlist, уже привязанный к другому
   Telegram ID, должен получать отказ, а не перепривязываться.
3. Пользователь, привязанный по ID, но сменивший Telegram username, должен
   продолжать входить по `telegram_user_id`.
4. Некорректный/просроченный/поддельный `initData` и битый JSON — это 401, а
   не 500; dev-auth в Production должен быть недоступен (404).
5. Параллельная первичная привязка одного username двумя разными ID: ровно
   один вход успешен, второй получает отказ; в БД остаётся только один ID.

---

### Task 1: Repository Bootstrap and Local Infrastructure

**Files:**
- Create: `.gitignore`, `.editorconfig`, `.gitattributes`, `.nvmrc`, `global.json`
- Create: `.config/dotnet-tools.json`, `compose.yaml`, `.env.example`
- Create: `scripts/dev-up.sh`, `scripts/dev-down.sh`
- Create: `README.md`, `AGENTS.md`, `CHANGELOG.md`
- Create: `docs/adr/README.md`, `docs/adr/0001-repository-and-stack.md`
- Create: `docs/adr/0002-local-s3-emulator.md`
- Create: `docs/tasks/sprint-0.md` (this file)
- Modify: git branch setup (`main` → `chore/sprint-0-foundation`)

**Interfaces:**
- Consumes: `docs/PLAN.md`.
- Produces: рабочее дерево репозитория; команды `docker compose up -d`,
  `dotnet` и `npm`; зафиксированные конвенции для последующих задач.

- [x] **Step 1: Write repository configuration files**

`.gitignore` исключает `bin/`, `obj/`, `node_modules/`, `dist/`, `.angular/`,
`.env`, секреты, `.superpowers/`, `.worktrees/`, IDE-файлы. `.editorconfig`
задаёт LF, UTF-8, 4 пробела для C#, 2 для остальных, стиль именования
`snake_case` для БД не навязывает. `global.json` фиксирует SDK `10.0.401`
с `rollForward: latestPatch`. `.nvmrc` — `24.15.0`.

- [x] **Step 2: Add local PostgreSQL 17 and S3-compatible storage**

`compose.yaml` содержит сервисы `postgres` (`postgres:17-alpine`) и `s3`
(`pgsty/silo:RELEASE.2026-12-26T00-00-00Z` — поддерживаемый drop-in форк
MinIO; причина — ADR 0002), named volumes, healthcheck, порты только на
`127.0.0.1`. Переменные с дефолтами для локальной разработки, значения
описаны в `.env.example`. `scripts/dev-up.sh` поднимает compose и ждёт
готовности, `scripts/dev-down.sh` останавливает (с опциональным `--volumes`).

- [x] **Step 3: Add tool manifest and repository docs**

`.config/dotnet-tools.json` содержит локальный `dotnet-ef` версии 10.0.16.
`README.md` описывает стек, быстрый старт, структуру и команды. `AGENTS.md`
фиксирует структуру, команды, конвенции, запреты и DoD. `CHANGELOG.md` — в
формате Keep a Changelog. ADR 0001 фиксирует выбор стека и структуру
монорепозитория.

- [x] **Step 4: Verify scaffolding**

Run: `docker compose config --quiet && bash -n scripts/dev-up.sh scripts/dev-down.sh`
Expected: exit code 0, без вывода/ошибок.

- [x] **Step 5: Commit**

```bash
git add .
git commit -m "chore: bootstrap repository and local infrastructure"
```

---

### Task 2: Backend Solution Skeleton and Health Checks

**Files:**
- Create: `backend/MpAnalytics.sln`
- Create: `backend/Directory.Build.props`, `backend/Directory.Packages.props`
- Create: `backend/src/MpAnalytics.{Api,Core,Infrastructure,Ai,Jobs,Contracts}/`
- Create: `backend/tests/MpAnalytics.{UnitTests,IntegrationTests}/`
- Create: `backend/src/MpAnalytics.Api/Program.cs`
- Create: `backend/src/MpAnalytics.Infrastructure/Persistence/AppDbContext.cs`
- Create: `backend/tests/MpAnalytics.IntegrationTests/` (factory + health tests)

**Interfaces:**
- Consumes: Task 1.
- Produces:
  - `public partial class Program;` для `WebApplicationFactory<Program>`.
  - Конфиг: `ConnectionStrings:Postgres`, `Telegram:BotToken`,
    `Jwt:SigningKey`, `Jwt:Issuer`, `Jwt:Audience`, `Jwt:Lifetime`,
    `Dev:AllowlistUsername`.
  - `AppDbContext` в `MpAnalytics.Infrastructure.Persistence`, регистрация
    через `AddDbContext` с ленивым чтением строки подключения.
  - `GET /health` → `200` JSON `{ "status": "Healthy", "checks": [...] }`.
  - `GET /openapi/v1.json` → `200` OpenAPI-документ.
  - `MpAnalytics.IntegrationTests` содержит `ApiFactory` (Testcontainers
    `postgres:17-alpine`) и collection fixture.

- [x] **Step 1: Scaffold solution and projects**

Создать solution и 8 проектов, настроить ссылки строго по `docs/PLAN.md`
8.3. `Directory.Build.props`: `net10.0`, nullable, implicit usings, analyzers,
`TreatWarningsAsErrors=true`. `Directory.Packages.props`: CPM с версиями
EF Core 10.0.16, Npgsql.EntityFrameworkCore.PostgreSQL 10.0.4, ASP.NET Core
OpenAPI/HealthChecks 10.0.16, xUnit 2.9.3, Testcontainers.PostgreSql 4.17.0,
Mvc.Testing 10.0.16.

- [x] **Step 2: Write failing integration tests**

`HealthTests`:
- `GetHealth_ReturnsHealthy` — `GET /health` → 200, `status == "Healthy"`,
  есть проверка `postgres`.
- `GetOpenApi_ReturnsDocument` — `GET /openapi/v1.json` → 200,
  `application/json`, документ содержит `/health`.

Запустить тесты и убедиться, что они падают (404/нет хоста).

- [x] **Step 3: Implement minimal API host**

Program: JSON console logging, `AddDbContext<AppDbContext>` с Npgsql
(строка подключения — из `IConfiguration` при резолве), `AddHealthChecks()`
с `AddDbContextCheck<AppDbContext>("postgres")`, `AddOpenApi()`/`MapOpenApi()`,
`MapHealthChecks("/health")` с JSON-ответом. `DbSet` пока пустой — сущности
добавит Task 4. Dev-миграции и сидирование — тоже Task 4.

- [x] **Step 4: Run tests**

Run: `dotnet test backend/tests/MpAnalytics.IntegrationTests/MpAnalytics.IntegrationTests.csproj`
Expected: PASS (2 теста), контейнер PostgreSQL запускается и останавливается.

- [x] **Step 5: Commit**

```bash
git add backend
git commit -m "feat(api): add backend skeleton with health checks"
```

---

### Task 3: Telegram initData Validation (Core, TDD)

**Files:**
- Create: `backend/src/MpAnalytics.Core/Auth/TelegramInitDataValidator.cs`
- Create: `backend/src/MpAnalytics.Core/Auth/InitDataValidationResult.cs`
- Create: `backend/src/MpAnalytics.Core/Auth/TelegramUser.cs`
- Create: `backend/src/MpAnalytics.Core/Auth/TelegramUsername.cs`
- Create: `backend/tests/MpAnalytics.UnitTests/Auth/TelegramInitDataValidatorTests.cs`
- Create: `backend/tests/MpAnalytics.UnitTests/Auth/TelegramUsernameTests.cs`
- Create: `backend/tests/MpAnalytics.UnitTests/Auth/InitDataFixtures.cs`

**Interfaces:**
- Produces:
  - `InitDataValidationResult TelegramInitDataValidator.Validate(string initData, string botToken, TimeSpan maxAge, DateTimeOffset now)`.
  - `InitDataValidationResult` — `IsValid`, `Error`, `User`, `QueryId`,
    `AuthDate`.
  - `InitDataValidationError` — `None`, `EmptyInitData`, `Malformed`,
    `MissingHash`, `InvalidHash`, `MissingAuthDate`, `AuthDateExpired`,
    `MissingUser`, `InvalidUser`.
  - `TelegramUser(long Id, string? Username, string? FirstName, string? LastName)`.
  - `string? TelegramUsername.Normalize(string? username)` — trim, убрать
    ведущий `@`, lower-invariant, пустая строка → `null`.

**Test cases (literal fixtures are generated offline and committed; the
validator must never compute expected values for itself):**
1. Валидный `initData` без `signature` → `IsValid`, корректные `Id`,
   `Username`, `QueryId`, `AuthDate`.
2. Валидный `initData` с `signature`: хеш посчитан по всем полям, кроме
   `hash`; `signature` входит в data-check-string → `IsValid`. Если хеш
   посчитать без `signature`, валидатор обязан вернуть `InvalidHash`.
3. Подмена `user` после подписи → `InvalidHash`.
4. Неверный bot token → `InvalidHash`.
5. `auth_date` ровно 24 часа назад → `IsValid`; на секунду старше →
   `AuthDateExpired`.
6. Нет `hash` → `MissingHash`; битый hex → `InvalidHash`; `hash` из
   upper-case hex принимается.
7. Нет `auth_date` → `MissingAuthDate`; нечисловой `auth_date` → `Malformed`.
8. Нет `user` → `MissingUser`; невалидный JSON `user` → `InvalidUser`;
   `id <= 0` → `InvalidUser`.
9. Пустая строка/только мусор → `EmptyInitData`/`Malformed`, без исключений.
10. Значение с пробелом, закодированным как `+`, и с кириллицей
    декодируется верно (проверяется через `FirstName`).
11. `TelegramUsername.Normalize`: `@Alice` → `alice`,
    `  @Bob ` → `bob`, `JOHN` → `john`, `@`/`""`/`null` → `null`.

- [x] **Step 1: Write failing unit tests and fixtures**

Фикстуры — захардкоженные строки `initData` с заранее вычисленными хешами
(сгенерировать отдельным скриптом/Python, а не кодом валидатора).

- [x] **Step 2: Run tests, verify failure**

Run: `dotnet test backend/tests/MpAnalytics.UnitTests/MpAnalytics.UnitTests.csproj`
Expected: ошибки компиляции/отсутствующие типы.

- [x] **Step 3: Implement validator and username normalization**

Парсинг query-string вручную: `&` split, первый `=`, URL-decoding с
`+` → пробел, дубли ключей → `Malformed`. Проверка HMAC через
`HMACSHA256`, `CryptographicOperations.FixedTimeEquals`. `user` — через
`System.Text.Json` с case-insensitive. Никаких исключений наружу.

- [x] **Step 4: Run tests**

Run: `dotnet test backend/tests/MpAnalytics.UnitTests/MpAnalytics.UnitTests.csproj`
Expected: PASS.

- [x] **Step 5: Commit**

```bash
git add backend/src/MpAnalytics.Core backend/tests/MpAnalytics.UnitTests
git commit -m "feat(auth): validate Telegram initData"
```

---

### Task 4: Allowlist, JWT and Auth Endpoints

**Files:**
- Create: `backend/src/MpAnalytics.Core/Auth/AllowedUser.cs`
- Create: `backend/src/MpAnalytics.Core/Auth/IAllowlistRepository.cs`
- Create: `backend/src/MpAnalytics.Core/Auth/AllowlistService.cs`
- Create: `backend/src/MpAnalytics.Core/Auth/Options/{TelegramOptions,JwtOptions,DevOptions}.cs`
- Create: `backend/src/MpAnalytics.Infrastructure/Persistence/Configurations/AllowedUserConfiguration.cs`
- Create: `backend/src/MpAnalytics.Infrastructure/Persistence/AllowedUserRepository.cs`
- Create: `backend/src/MpAnalytics.Infrastructure/Persistence/Migrations/`
- Create: `backend/src/MpAnalytics.Api/Auth/{JwtTokenService,AuthEndpoints,MeEndpoints}.cs`
- Create: `backend/src/MpAnalytics.Contracts/Auth/…`
- Create: `backend/tests/MpAnalytics.UnitTests/Auth/AllowlistServiceTests.cs`
- Create: `backend/tests/MpAnalytics.IntegrationTests/Auth/*.cs`
- Modify: `Program.cs`, `AppDbContext.cs`, `appsettings*.json`, `launchSettings.json`
- Create: `docs/adr/0003-telegram-auth-and-allowlist.md`

**Interfaces:**
- `AllowedUser` (Guid v7 Id, normalized Username, long? TelegramUserId,
  IsActive, CreatedAt, UpdatedAt), `AllowedUser.Create(username, telegramId,
  now)`, `BindTelegramUserId(id, now)`.
- `IAllowlistRepository`:
  - `Task<AllowedUser?> FindByTelegramUserIdAsync(long telegramUserId, CancellationToken ct)`
  - `Task<AllowedUser?> TryBindTelegramUserAsync(string normalizedUsername, long telegramUserId, DateTimeOffset now, CancellationToken ct)`
  - `Task<AllowedUser> GetOrCreateAsync(string normalizedUsername, DateTimeOffset now, CancellationToken ct)`
- `AllowlistService.AuthorizeAsync(TelegramUser user, CancellationToken ct)`
  → `AllowlistDecision` (`IsAllowed`, `User`, `DenyReason`):
  1) ищем по `telegram_user_id`; найден — пускаем, если active, иначе отказ;
  2) иначе нормализуем username; пустой → отказ;
  3) `TryBindTelegramUserAsync` атомарно привязывает только свободную
     active-запись; `null` → отказ.
- HTTP:
  - `POST /api/v1/auth/telegram` `{ "initData": "..." }` → 200
    `{ accessToken, expiresAt, user: { id, username, telegramUserId } }`;
    невалидный/просроченный/поддельный → 401 ProblemDetails; не из allowlist
    → 403; пустой `initData` → 400.
  - `POST /api/v1/auth/dev` (только Development) → 200 тот же ответ;
  - `GET /api/v1/me` (Bearer) → 200 `{ id, username, telegramUserId }`;
    без токена → 401.
  - JWT: HMAC-SHA256, issuer/audience из конфига, lifetime 1 ч, claims `sub`,
    `name`, `telegram_user_id`.
- Development: автоприменение миграций при старте + создание dev-записи
  allowlist (`Dev:AllowlistUsername`, по умолчанию `dev`). Production:
  миграции не применяются автоматически.
- `InitialCreate` миграция: таблица `allowed_users` (snake_case), unique
  индексы по `username` и `telegram_user_id` (NULL допускается).

**Unit tests (AllowlistService with fake repository):**
- привязанный active ID → allowed;
- привязанный inactive ID → denied/Disabled;
- свободный username → `TryBind` вызывается с нормализованным username и
  разрешённым `now`; успех → allowed;
- `TryBind` вернул null → denied;
- у пользователя нет username и нет привязки → denied без вызова `TryBind`.

**Integration tests:**
1. Первый вход по username из allowlist → 200, `telegram_user_id` записан в БД.
2. Повторный вход с тем же ID → 200.
3. Пользователь не из allowlist → 403.
4. Username привязан к другому ID → 403, привязка не меняется.
5. Привязанный ID со сменённым username → 200 (доступ по ID).
6. Поддельный/просроченный `initData` → 401, пустой → 400.
7. `GET /api/v1/me`: с Bearer → 200 и верные поля; без токена → 401.
8. `/api/v1/auth/dev` в Development → 200 + JWT; в Production → 404.
9. Параллельная привязка одного username двумя разными ID: один успех,
   второй отказ, в БД один ID.
10. JWT: `exp - iat` ≈ 1 час, `sub` = id записи allowlist.

- [x] **Step 1: Write failing unit tests for AllowlistService**
- [x] **Step 2: Implement entity, repository interface, service; green unit tests**
- [x] **Step 3: Write failing integration tests for HTTP/JWT/DB**
- [x] **Step 4: Implement EF configuration, repository, migration, auth host**
- [x] **Step 5: Run unit + integration tests, apply migration locally check**
- [x] **Step 6: Commit**

```bash
git add backend docs/adr/0003-telegram-auth-and-allowlist.md
git commit -m "feat(auth): add allowlist binding and JWT authentication"
```

---

### Task 5: Angular Mini App Skeleton and Summary Stub

**Files:**
- Create/scaffold: `web/` (Angular 22, standalone, signals, strict, Vitest,
  SCSS, hash routing)
- Create: `web/src/app/core/telegram/*`, `web/src/app/features/summary/*`
- Create: `web/proxy.conf.json`, `web/.prettierrc`, `web/.prettierignore`
- Modify: `web/src/app/app.ts`, `web/src/app/app.html`, `web/src/app/app.config.ts`,
  `web/src/app/app.routes.ts`, `web/src/index.html`, `web/package.json`,
  `web/angular.json`, `web/src/styles.scss`
- Create: root `README.md` frontend section (Task 1 may create skeleton, here
  finalize commands)

**Interfaces:**
- `TelegramService`: readonly signal `isMiniApp`; `initData` getter; при
  наличии Telegram WebApp вызывает `ready()` и `expand()`.
- `SummaryPage`: standalone-компонент с заголовком «Сводка» и текстом о
  том, что раздел будет наполняться в следующих спринтах.
- `App`: если `TelegramService.isMiniApp()` — `<router-outlet />`, иначе
  заглушка «Откройте приложение через Telegram».
- Роутинг: `/` → lazy `SummaryPage`, `withHashLocation()`; script
  `https://telegram.org/js/telegram-web-app.js` в `index.html`; dev-proxy
  `/api` и `/health` → `http://localhost:5080`.
- Angular Material подключён (тема, typography), ESLint + Prettier настроены.

**Tests/verification:**
- Unit test: вне Telegram рендерится заглушка «Откройте приложение через
  Telegram».
- Unit test: при наличии `window.Telegram.WebApp.initData` рендерится
  router outlet/страница «Сводка».
- `npm run lint`, `npm run format:check`, `npm test -- --watch=false`,
  `npm run build` — успешно.

- [x] **Step 1: Scaffold Angular workspace and tooling**
- [x] **Step 2: Write failing tests for outside-Telegram stub and summary**
- [x] **Step 3: Implement TelegramService, App shell, routing, SummaryPage**
- [x] **Step 4: Run lint/format/tests/build**
- [x] **Step 5: Commit**

```bash
git add web README.md
git commit -m "feat(web): add Angular Mini App shell and summary stub"
```

---

### Task 6: CI, Documentation and Final Verification

**Files:**
- Create: `.github/workflows/ci.yml`
- Modify: `README.md`, `AGENTS.md`, `CHANGELOG.md`
- Create: `docs/adr/0003-telegram-auth-and-allowlist.md` (if not created in Task 4)
- Create: `.github/dependabot.yml` (optional, repo hygiene)

**Interfaces:**
- CI jobs:
  - `backend`: restore → build Release → test (unit + integration with Docker) →
    `dotnet format --verify-no-changes`.
  - `frontend`: `npm ci` → lint → format:check → test → build.
  - `compose`: `docker compose config --quiet` (infra validation).
- `README.md`: полный быстрый старт (compose, dev-auth, Angular, пароль dev
  пользователя), описание структуры и команд.
- `AGENTS.md`: актуализирован по факту (команды, ограничения, ссылки на
  план и ADR).

- [x] **Step 1: Add CI workflow**
- [x] **Step 2: Update README/AGENTS/CHANGELOG with exact commands**
- [x] **Step 3: Run all verification commands locally**
  - `docker compose config --quiet`
  - `dotnet restore backend/MpAnalytics.sln`
  - `dotnet build backend/MpAnalytics.sln -c Release`
  - `dotnet test backend/MpAnalytics.sln -c Release --no-build`
  - `dotnet format backend/MpAnalytics.sln --verify-no-changes`
  - `cd web && npm ci && npm run lint && npm run format:check && npm test -- --watch=false && npm run build`
- [x] **Step 4: Commit**

```bash
git add .github README.md AGENTS.md CHANGELOG.md docs
git commit -m "ci: add backend and frontend pipelines"
```

---

## Out of Scope for Sprint 0

- Bot/webhook, WB/Ozon connectors, full data model beyond `allowed_users`.
- Audit log (FR-1.7), rate limiting auth endpoints, CSP headers, static hosting
  of Angular from the API, prod deploy files.
- Mini App auth flow in Angular (JWT storage/refresh) — спринт 4.

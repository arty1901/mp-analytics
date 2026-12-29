# Multi-user Workspaces Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Реализовать мультитенантные рабочие пространства с ролями, изоляцией данных, конвертным шифрованием ключей WB/Ozon и усиленной JWT-аутентификацией.

**Architecture:** Пользователь остаётся в `allowed_users`; доступ к данным определяется членством в `workspace`. Доменные запросы требуют `X-Workspace-Id`, сервер проверяет членство и роль по БД. Арендаторские таблицы получают `workspace_id` либо наследуют его через `accounts`; EF query filters являются обязательным предохранителем, а контекст workspace задаётся только доверенным middleware или фоновым обработчиком. Ключи хранятся в `account_credentials` в конверте DEK/KEK с AAD по workspace/account/marketplace. JWT живёт 15 минут, содержит `token_version` и подписывается ключом из кольца с `kid`.

**Tech Stack:** .NET 10, ASP.NET Core Minimal API, EF Core/PostgreSQL 17, xUnit + Testcontainers, Angular 22 signals.

**Spec:** `docs/tasks/multi-user-workspaces.md`

## Global Constraints

- Не коммитить и не пушить без явного разрешения; работать в текущей ветке.
- TDD: сначала падающий тест, затем минимальная реализация; красный тест нельзя забыть.
- Backend: nullable, file-scoped namespaces, Minimal API, ProblemDetails, snake_case БД, `timestamptz`, Guid v7.
- Не логировать `initData`, JWT, токены, персональные данные и содержимое секретов.
- JWT: lifetime 5–30 минут (по умолчанию 15), claim `token_version`, `kid` в заголовке, кольцо ключей с предыдущими ключами.
- Все доменные маршруты требуют `X-Workspace-Id`; management-маршруты `/api/v1/workspaces/{id}` авторизуются по id в пути.
- Не менять `docs/PLAN.md` без ADR и записи в истории изменений.
- Не добавлять пакеты без необходимости; версии централизованы в `Directory.Packages.props`.
- Секреты не попадают в ответы, логи, аудит, исключения и клиентское хранилище.

## Review Focus

- Запрос с валидным JWT, но чужим `workspaceId`/`accountId`/`reportId` не должен раскрывать существование или данные.
- Фоновая задача, бот или ИИ-инструмент без установленного workspace-контекста не должны читать бизнес-данные (fail-closed).
- Перестановка ciphertext между кабинетами/workspace должна ломать расшифровку из-за AAD.
- Отозванный `token_version` должен отклонять JWT до истечения срока; ротация ключа не должна ломать валидные токены со старым `kid`.
- Миграция существующих данных не должна оставлять строки без workspace или выдавать доступ посторонним пользователям allowlist.

---

### Task 1: JWT hardening

**Files:**
- Modify: `backend/src/MpAnalytics.Core/Auth/AllowedUser.cs`, `JwtOptions.cs`, `JwtClaimNames.cs`, `IAllowlistRepository.cs`
- Modify: `backend/src/MpAnalytics.Api/Auth/AuthServiceCollectionExtensions.cs`, `JwtTokenService.cs`, `AuthService.cs`, `AuthEndpoints.cs`, `DevelopmentJwtSigningKeyPostConfigure.cs`, `MeEndpoints.cs`
- Modify: `backend/src/MpAnalytics.Api/Startup/DevelopmentDataInitializer.cs` (only where needed)
- Add migration: `allowed_users.token_version`
- Modify tests: `AllowedUserTests`, `TelegramAuthTests`, `ProductionSecretValidationTests`, `JwtPayload`, add key-ring/logout tests.

- [ ] Добавить unit-тесты `AllowedUser` на `TokenVersion` и `RevokeTokens`.
- [ ] Добавить integration-тесты: срок 15 минут и claim `token_version`; `POST /auth/logout-all` отзывает старые токены и выдаёт новый при повторном входе; отсутствие claim/несовпадение версии → 401; кольцо ключей с `kid` и ротацией.
- [ ] Добавить тесты валидации конфигурации: lifetime вне 5–30 минут, короткий ключ, placeholder в `Jwt:SigningKeys:<id>`, корректное кольцо.
- [ ] Реализовать `TokenVersion`, claim и проверку в `OnTokenValidated`; `logout-all` endpoint + аудит `auth.tokens_revoked`.
- [ ] Реализовать `JwtOptions` key ring, подпись с `kid`, резолвер ключей по `kid`, dev fallback и валидацию.
- [ ] Обновить конфиги/тестовые хелперы и прогнать auth-тесты.

### Task 2: Workspace core and schema

**Files:**
- Create: `backend/src/MpAnalytics.Core/Workspaces/*` (`Workspace`, `WorkspaceMember`, `WorkspaceRole`, `IWorkspaceRepository`, `WorkspaceService`, access context abstractions)
- Modify: `AppDbContext`, configurations, migration snapshot; new EF migration for `workspaces`, `workspace_members`, `accounts.workspace_id`, `workspace_id` columns, indexes.
- Modify: `DevelopmentDataInitializer` to create dev workspace and set it for seed.

- [ ] Unit-тесты `Workspace`/`WorkspaceMember`: валидация имени, роли, последний Owner, передача владения.
- [ ] Integration-тесты миграции/репозитория: создание workspace, уникальность membership, каскад/ограничения, backfill legacy.
- [ ] Реализовать сущности, EF-конфигурации и миграцию.
- [ ] Реализовать репозиторий и сервис workspace с транзакционной защитой инвариантов.

### Task 3: Workspace API and request authorization

**Files:**
- Create: `backend/src/MpAnalytics.Api/Workspaces/WorkspaceEndpoints.cs`, `backend/src/MpAnalytics.Api/Workspaces/WorkspaceContextMiddleware.cs`, role metadata/helpers.
- Modify: `Program.cs`, `MeEndpoints.cs`, `AuthContracts.cs`; add `WorkspaceMembershipResponse`.
- Modify: all domain endpoint groups for role metadata (`Owner/Admin/Editor/Viewer`).
- Tests: `WorkspaceEndpointsTests`, cross-tenant authorization tests.

- [ ] Тесты: `/me` возвращает memberships и создаёт личное workspace при первом входе; CRUD участников и защита последнего Owner; отсутствие/неизвестный `X-Workspace-Id` → 400/404; недостаточная роль → 403; management-маршруты работают без заголовка.
- [ ] Реализовать middleware и `WorkspaceContext`, endpoint policy/role metadata.
- [ ] Реализовать `/workspaces` API и расширить `/me`; обновить dev-auth/seed.

### Task 4: Account ownership and envelope credentials

**Files:**
- Modify: `Account`, `IAccountRepository`, `AccountRepository`, `WbTokenService`, `OzonCredentialsService`, settings endpoints.
- Create: `AccountCredential`, envelope protector/key provider, configs, migration.
- Tests: envelope AAD/per-account DEK, Owner/Admin restriction, legacy v1 migration path.

- [ ] Тесты AAD mismatch, уникальности DEK/nonce, отсутствия секретов в ответах/аудите, ролей Owner/Admin.
- [ ] Реализовать `account_credentials` и конвертное шифрование, привязать `Account.WorkspaceId`.
- [ ] Обновить сервисы WB/Ozon и настройки; обеспечить fail-closed при отсутствии workspace-контекста.

### Task 5: Domain scoping

**Files:**
- Modify: CostHistory/CostImport/ProductLink/ProductLinkHistory/AlertRule/AlertEvent/ReportJob/AiMessage/AiUsage/AuditLog entities, configs, repositories, services, AI tools.
- Create: EF query filters using scoped `WorkspaceContext`.
- Tests: каждая доменная группа имеет negative isolation test; ключи/уникальность с workspace.

- [ ] Добавить `workspace_id` и новые индексы/уникальности.
- [ ] Включить fail-closed query filters для всех арендаторских сущностей.
- [ ] Обновить сервисы/инструменты, чтобы все чтения и записи шли через контекст; добавить негативные тесты по dashboard/costs/catalog/alerts/reports/AI/audit/metrics.

### Task 6: Background jobs, bot and notifications

**Files:**
- Modify: sync/report/alert/digest/cleanup workers/jobs, Telegram bot dispatcher, `ReportDeliveryService`, `AiAssistant`/cache.
- Tests: jobs iterate workspaces only, alerts/chat recipients restricted, report S3 keys and AI cache isolation.

- [ ] Добавить тесты на фоновые сценарии и отсутствие контекста.
- [ ] Установить workspace-контекст в каждом обработчике; ограничить получателей и кэш.
- [ ] Реализовать удаление workspace (deleted_at + `WorkspaceDeletionJob`) и реконфигурацию TTL ссылок/доставки отчётов.

### Task 7: Frontend

**Files:**
- Create: workspace API/service/switcher/components.
- Modify: auth interceptor (X-Workspace-Id), `/me` model, settings page, saved views/preferences storage keys, shell/palette.
- Tests: interceptor headers, switcher, members/roles UI, workspace-scoped saved views.

- [ ] Написать frontend unit-тесты для workspace flow и header injection.
- [ ] Реализовать UI переключения workspace и управления участниками/ролями, ролевые состояния подключений.
- [ ] Обновить сохранённые представления и настройки; проверить lint/build/tests.

### Task 8: Migration, docs and verification

**Files:**
- Add: legacy migration command/service (owner config, backfill, secrets v2, S3 key rewrite), ADR 0020, README/CHANGELOG/runbook/compose updates.
- Tests: migration fixture, secret migration, cross-workspace end-to-end.

- [ ] Реализовать идемпотентную legacy-миграцию с fail-closed Owner и проверками counts/алертов.
- [ ] Обновить ADR/README/CHANGELOG/runbook/compose.
- [ ] Прогнать `dotnet build/test/format`, `npm test/lint/format:check/build`; исправить регрессии; провести финальный self-review.

# Sprint 8 Implementation Plan — v1.0: безопасность, бэкапы, деплой и приёмка

> **For agentic workers:** REQUIRED SUB-SKILL: Use `executing-plans` to
> implement this plan task-by-task. Steps use checkbox (`- [x]`) syntax for
> tracking.

**Статус:** выполнено; ветка `chore/sprint-8-v1`.

**Goal:** довести продукт до версии 1.0 и передачи: закрыть пробелы
безопасности и наблюдаемости (аудит действий, correlation id, CSP, проверка
production-секретов), подготовить production-деплой (Compose + Caddy +
миграции + bootstrap allowlist), автоматизировать резервное копирование и
проверенное восстановление PostgreSQL, провести нагрузочную проверку по
NFR-2 и оформить приёмку.

**Architecture:** доменный `audit_log` и порт репозитория — в
`MpAnalytics.Core`, EF-конфигурация и репозиторий — в
`MpAnalytics.Infrastructure`, middleware запросов и тонкие endpoint-хуки — в
`MpAnalytics.Api`; production-артефакты — в `deploy/`; операционные скрипты
— в `scripts/`; документация приёмки — в `docs/acceptance.md` и
`deploy/runbook.md`. Новых NuGet/npm-пакетов нет.

**Tech Stack:** .NET 10, EF Core 10 + PostgreSQL 17, Quartz, xUnit,
Testcontainers; Angular 22 + nginx; Docker Compose, Caddy 2;
bash, Python 3 stdlib, GitHub Actions.

**Spec:** `docs/PLAN.md` FR-1.7, FR-14.3–14.4, NFR-2, NFR-5–7, NFR-11–12,
разделы 8.4, 11, 13; ADR 0003, 0008, 0012; `docs/adr/0013-production-backup-security-v1.md`.

## Global Constraints

- Секреты, `.env`, реальные токены и персональные данные не попадают в git,
  логи и аудит. В production-примерах — только явные заглушки, которые
  отклоняются валидацией при запуске.
- Миграции — только EF Core code-first; `Guid` v7, `timestamptz` UTC,
  `snake_case` в БД. Новые таблицы/колонки — с миграцией и тестами.
- TDD: сначала падающий тест, затем минимальная реализация. Каждая задача —
  отдельный conventional-коммит с зелёными build/test/format (backend) или
  lint/format/test/build (frontend).
- Агент не коммитит и не пушит в `main`; пуш и merge — только по явному
  разрешению человека. `docs/PLAN.md` меняется только вместе с ADR и
  записью в истории изменений.
- Бэкап БД — ежедневно, хранение 14 дней, восстановление проверяется
  скриптом на временной БД и в CI.

## Задачи

### 1. Аудит действий, correlation id и наблюдаемость

- [x] `Core/Audit`: `AuditLogEntry` (`Guid` v7, `actor_user_id?`, `action`,
  `entity_type?`, `entity_id?`, `details?`, `correlation_id?`,
  `occurred_at`), `AuditActions`, `IAuditLogRepository`.
- [x] EF-конфигурация `audit_log`, миграция `AddAuditLog`, репозиторий,
  DI-регистрация; индексы по `occurred_at` и `actor_user_id`.
- [x] API: `AuditLogger` и `GET /api/v1/audit?limit=` (Bearer, 1..200,
  по умолчанию 50). Хуки: входы Telegram/dev (успех/отказ/ошибка),
  обновление/удаление токена WB и ключей Ozon, изменение/импорт
  себестоимости, CRUD правил алертов, создание отчёта, мутации привязок
  каталога. Без секретов, `initData`, JWT и ПДн.
- [x] `RequestContextMiddleware`: принимает безопасный
  `X-Correlation-Id` (`[A-Za-z0-9._-]{1,64}`) или генерирует новый,
  проставляет `HttpContext.TraceIdentifier` и заголовок ответа; JSON-логи
  консоли включают scope с `CorrelationId`; одна структурированная запись
  на запрос (метод, путь без query, статус, длительность).
- [x] API-заголовки для всех ответов: `X-Content-Type-Options: nosniff`,
  `Referrer-Policy: strict-origin-when-cross-origin`, для `/api/*` —
  `Cache-Control: no-store`.
- [x] Интеграционные тесты: аудит входа/отказов/действий и чтение журнала;
  корреляция входящего/некорректного заголовка; заголовки безопасности;
  JSON-формат логов со scopes.

### 2. Production-деплой: Compose, Caddy, миграции и bootstrap allowlist

- [x] CLI-режимы API `--migrate` и `--allow-user <username>` (до старта
  хоста, без запуска фоновых задач): парсер аргументов, применение миграций
  к пустой БД, идемпотентное создание пользователя allowlist; unit- и
  интеграционные тесты на временной БД.
- [x] Production-валидация секретов: при `Production` отклонять
  development-заглушки (`not-for-production`, `dev-only`, `change-me`,
  известный dev-ключ шифрования, dev-пароль S3) с понятными ошибками;
  тест на отказ запуска production-хоста с заглушками.
- [x] `deploy/compose.prod.yaml`: PostgreSQL 17 без публикации портов,
  one-shot `migrate`, внутренние `api` и `web`, Caddy на 80/443, внешний
  S3, обязательные переменные через `${VAR:?}`, healthcheck’и,
  `restart: unless-stopped`, именованные volumes для БД и Caddy.
- [x] `deploy/Caddyfile`: автоматический TLS, HSTS, reverse proxy на `web`;
  `deploy/env/production.env.example` с комментариями и заглушками без
  секретов; `.gitignore` исключает `deploy/env/*.env` и `backups/`.
- [x] `deploy/runbook.md`: подготовка VM/DNS/S3, env, первый деплой,
  миграции, allowlist, webhook и menu button Telegram, health-check,
  обновление/откат, TLS, логи, cron бэкапов, восстановление, чек-лист
  безопасности.
- [x] Проверка `docker compose -f deploy/compose.prod.yaml --env-file
  deploy/env/production.env.example config --quiet` и `caddy validate`;
  включить валидацию prod-compose в CI.

### 3. Резервное копирование и проверенное восстановление

- [x] `scripts/backup-db.sh`: `pg_dump -Fc --no-owner --no-privileges` через
  compose, атомарная запись, проверка читаемости `pg_restore --list`,
  SHA-256 контрольная сумма, права `600`, retention 14 дней
  (`RETENTION_DAYS`), поддержка `COMPOSE_FILE`/`COMPOSE_ENV_FILE`/
  `BACKUP_DIR`.
- [x] `scripts/restore-db.sh <file> --yes`: проверка checksum, остановка
  при несоответствии, восстановление в целевую БД контейнера postgres с
  `--clean --if-exists --no-owner --no-privileges --exit-on-error`.
- [x] `scripts/verify-backup.sh [file]`: берёт последний дамп, проверяет
  checksum, создаёт временную БД, восстанавливает дамп, проверяет наличие
  миграций EF и ключевых таблиц, удаляет временную БД в `trap`.
- [x] Прогон на локальном compose-стеке: seed → backup → verify; проверка
  отказов (битый checksum, пустой файл); CI запускает backup + verify
  после seed.
- [x] Инструкции cron (ежедневный бэкап и еженедельная проверка) и
  offsite-копирование — в runbook и README.

### 4. Security-усиление: CSP, заголовки, прокси и аудит зависимостей

- [x] `web/nginx.conf`: CSP `default-src 'self'`; `script-src 'self'
  https://telegram.org`; `style-src 'self' 'unsafe-inline'` (Angular
  Material); `connect-src 'self' https://api.telegram.org`;
  `frame-ancestors 'self' https://web.telegram.org https://*.telegram.org`;
  `object-src 'none'`; `base-uri 'self'`; `form-action 'self'`;
  `Permissions-Policy`; прокси `/telegram/webhook` на API.
- [x] `web/angular.json`: отключить `inlineCritical`, чтобы production
  `index.html` не содержал inline-скриптов и CSP работал без
  `script-src 'unsafe-inline'`; проверить `npm run build` и отсутствие
  inline `<script>`/`style` в `index.html`.
- [x] Проверка заголовков через `curl`/скрипт на compose-стеке и в CI.
- [x] `dotnet list backend/MpAnalytics.sln package --vulnerable
  --include-transitive` и `npm audit --omit=dev --audit-level=high` —
  чистые; добавить security job в CI; добавить workflow CodeQL для
  `csharp` и `javascript-typescript`.

### 5. Нагрузочная проверка и приёмка

- [x] `scripts/load-check.py` (stdlib): dev-auth, warm-up, запросы к
  `/dashboard/summary` (≤ 5 с p95) и всем девяти дашбордам (≤ 3 с p95) в
  пуле до 3 конкурентных клиентов, замер p50/p95/max и ошибочных ответов;
  e2e-отчёт XLSX (≤ 30 с) и один AI-вопрос (≤ 30 с); ненулевой exit при
  превышении порога.
- [x] Прогон на compose-стеке после `./scripts/seed-demo.sh`; результаты
  зафиксированы в `docs/acceptance.md`.
- [x] `docs/acceptance.md`: матрица FR/NFR, результаты тестов, security-
  проверки, бэкапа/восстановления, нагрузочной проверки, ограничения и
  чек-лист передачи v1.0 (включая непроверенные live-контракты и реальный
  Telegram).

### 6. Документация, CI и финальная проверка

- [x] `README.md`: Sprint 8, production-деплой и runbook, бэкапы,
  load-check, CSP/заголовки, ограничения, документация.
- [x] `CHANGELOG.md`, `docs/PLAN.md` (версия 1.3, история, 8.4, структура
  `deploy/`), `docs/adr/README.md` (ADR 0013).
- [x] CI: production compose validation, seed + load-check + CSP headers +
  backup/verify, security job, CodeQL.
- [x] Финальная проверка: backend build/test/format/EF pending, frontend
  lint/format/test/build, `docker compose config/build/up` + seed + smoke +
  load-check + backup/verify, prod compose config/Caddy validate, аудит
  зависимостей и секретов (`git diff --check`, grep на заглушки/секреты).

## Definition of Done

- Все пункты выше отмечены, каждый коммит — conventional с attribution;
  рабочая ветка не содержит реальных секретов и `main` не изменён.
- Backend: сборка без предупреждений, все unit/integration-тесты зелёные,
  миграция `AddAuditLog` применена, `has-pending-model-changes` чист.
- Frontend: lint/format/test/build зелёные, production `index.html` без
  inline-скриптов, CSP-заголовки присутствуют.
- Compose dev и production config валидны; backup → verify проходит;
  load-check укладывается в NFR-2; отчёт приёмки содержит фактические
  результаты и честные ограничения.

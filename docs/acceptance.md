# Приёмка MP Analytics v1.0

| | |
|---|---|
| Версия | 1.0 |
| Дата | 2026-12-28 |
| Область | спринты 0–8 (`docs/PLAN.md`, ADR 0001–0013) |
| Статус | автоматизированная приёмка пройдена; ручные шаги передачи открыты (раздел 7) |
| Ветка | `chore/sprint-8-v1` |

Документ фиксирует фактические результаты проверок Sprint 8 и итоговую
матрицу требований. Числа нагрузочной проверки и бэкапа получены на локальном
Development-стенде с mock-данными; production-деплой и live-провайдеры требуют
ручной приёмки по [deploy/runbook.md](../deploy/runbook.md).

## 1. Артефакты v1.0

- Backend: .NET 10, 6 проектов, EF-миграция `AddAuditLog`, CLI `--migrate` /
  `--allow-user` / `--bind-user`, аудит `audit_log` + `GET /api/v1/audit`, correlation id и
  JSON request-логи, API security headers, production-валидация секретов,
  отключение `/openapi/` и `/api/v1/auth/dev` в Production.
- Frontend: Angular 22 production-сборка без inline-скриптов (`inlineCritical:
  false`), CSP/Permissions-Policy/HSTS-совместимые заголовки через nginx,
  прокси `/telegram/webhook`.
- Инфраструктура: локальный `compose.yaml` (PostgreSQL + Silo + API + web),
  production `deploy/compose.prod.yaml` (PostgreSQL + one-shot `migrate` + API
  + web + Caddy), `deploy/Caddyfile`, `deploy/env/production.env.example`,
  `deploy/runbook.md`.
- Операционные скрипты: `scripts/backup-db.sh`, `scripts/restore-db.sh`,
  `scripts/verify-backup.sh`, `scripts/check-security-headers.sh`,
  `scripts/load-check.py`.
- CI: `.github/workflows/ci.yml` (backend, frontend, security, compose) и
  `.github/workflows/codeql.yml`; Dependabot для NuGet, npm, Docker,
  GitHub Actions.
- Документация: README, `docs/tasks/sprint-8.md`, ADR 0013,
  `docs/acceptance.md`, `deploy/runbook.md`, обновлённые `docs/PLAN.md` и
  `CHANGELOG.md`.

## 2. Матрица функциональных требований

| ID | Требование | Реализация v1.0 | Статус / примечание |
|---|---|---|---|
| FR-1.1–1.6 | Allowlist, привязка Telegram ID, `initData`, JWT, чат, dev-auth | `AllowedUser`, `AllowlistService`, `TelegramInitDataValidator`, JWT 1 ч, dev-auth только Development | Выполнено; управление allowlist в v1 — CLI `--allow-user` / `--bind-user` |
| FR-1.7 | Журнал входов и действий (аудит) | `audit_log` (миграция `AddAuditLog`), входы/настройки/COGS/алерты/отчёты/каталог, `GET /api/v1/audit` | Выполнено в Sprint 8; без UI и retention |
| FR-2.1–2.3 | Wildberries: токен, синхронизация, rate limit/retry/идемпотентность | шифрованный токен AES-256-GCM, live + mock, `sync_runs`, raw TTL 90 дней | Выполнено; live проверен WireMock, не реальным ключом |
| FR-3.1–3.3 | Ozon: креды, синхронизация, feature flags Premium | AES-256-GCM, live + mock, опциональный Performance-ключ, пропуск недоступных источников | Выполнено; live не проверялся реальными ключами |
| FR-4.1–4.4 | Расписание синхронизации, защита от параллельных запусков, raw, mock | Quartz (полная/инкрементальная/очистка), уникальный активный run, `raw_payloads`, mock-клиенты | Выполнено |
| FR-5.1–5.3 | Единый каталог WB+Ozon, авто/ручное сопоставление, история | `product_links`, `product_link_history`, API `/api/v1/catalog` | Выполнено |
| FR-6.1–6.4 | COGS: импорт XLSX/CSV/1С, ручной ввод, история, журнал | `/api/v1/costs`, импорт/шаблон/журнал, лимиты 2 МиБ/5000 строк | Выполнено для файлового этапа; HTTP/OData 1С — вне v1 |
| FR-7.1–7.10 | Реестр метрик, P&L, воронка, ассортимент, стоки, реклама, отзывы, поиск, финансы, периоды | `MetricRegistry`, `docs/metrics.md`, Core-калькуляторы, `numeric(18,2)`, МСК-периоды | Выполнено; финансовые метрики в дашборде «Финансы», сводка остаётся валовой |
| FR-8 | 10 дашбордов | summary, assortment, stocks, ads, funnel, reviews, search, finance, supplies, prices + XLSX/ИИ | Выполнено |
| FR-9 | XLSX-отчёты, S3, расписание | 10 типов, фоновая очередь, presigned URL, дайджест/недельный отчёт, retention 30 дней | Выполнено; очередь in-memory на инстанс |
| FR-10 | Telegram-бот | `/start`, `/help`, `/summary`, `/report`, `/ask`, `/alerts`, `/sync`, `/settings`, `/costs`, webhook с secret | Выполнено; файлы в бот не принимаются, реальный Bot API не проверялся |
| FR-11.1–11.6 | Mini App: экраны, фильтры, тема, навигация, ИИ, заглушка вне Telegram | Angular 22 standalone/signals/OnPush, 10 дашбордов, отчёты, настройки, COGS, ИИ, hash-роутинг | Выполнено; реальный Telegram-клиент не проверялся |
| FR-12.1–12.3 | Алерты: правила, расписание, cooldown, Telegram, журнал | 9 типов, Quartz каждые 15 минут, `alert_rules`/`alerts`, `/api/v1/alerts` | Выполнено; доставка не повторяется при ошибке Telegram |
| FR-13.1–13.9 | ИИ: DeepSeek через `IChatClient`, NLQ, guardrails, лимиты, eval | 8 инструментов, mock/live, лимит 50/день, кэш, таймаут 30 с, 28 eval-вопросов | Выполнено; live-семантика DeepSeek требует проверки с реальным ключом |
| FR-14.1–14.4 | Настройки, статус, аудит, health/логи/алерты | настройки токенов/синхронизации/алертов, `/sync/status`, `audit_log`, `/health`, JSON-логи + correlation id | Выполнено; отдельного канала алертов разработчику нет — `sync_failure` + логи |

## 3. Матрица нефункциональных требований

| ID | Требование | Подтверждение | Статус |
|---|---|---|---|
| NFR-1 | 1–10 пользователей, до 3 одновременных | allowlist без ролей; load-check `concurrency=3`; rate limits | Выполнено |
| NFR-2 | Дашборд ≤ 3 с (p95), summary ≤ 5 с, XLSX ≤ 30 с, AI ≤ 30 с | load-check: все пороги пройдены (раздел 4.4) | Выполнено на локальном стенде |
| NFR-3 | Доступность 99% в рабочее время, деградация без потери данных | `restart: unless-stopped`, healthcheck, recovery зависших задач, PostgreSQL volume | Один сервер без HA — принято для v1 |
| NFR-4 | Синхронизация: полная ежедневно, заказы/остатки каждые 30 мин, вручную | Quartz + `POST /api/v1/sync`; покрыто тестами | Выполнено |
| NFR-5 | TLS, шифрование токенов, секреты вне git, allowlist, JWT, replay, rate limit, аудит | Caddy TLS/HSTS, AES-256-GCM, production-валидация секретов, `audit_log`, rate limiting | Выполнено; TLS — конфигурация, ручной prod-деплой |
| NFR-6 | Идемпотентная синхронизация; ежедневный бэкап 14 дней; проверенное восстановление | `backup-db.sh` (14 дней, SHA-256), `verify-backup.sh`, `restore-db.sh`, CI и восстановление на стеке | Выполнено |
| NFR-7 | Структурированные логи, correlation id, health-checks, `sync_runs`, алерты | JSON console + scopes, `X-Correlation-Id`, request-лог, `/health`, `sync_runs`, алерты | Выполнено; dev-канал алертов не выделен |
| NFR-8 | RU, МСК, RUB, `дд.мм.гггг` | `MoscowTime`, UI/XLSX-форматирование, тесты метрик | Выполнено (ADR 0015) |
| NFR-9 | Второй кабинет/МП через `account_id` | схема и репозитории с `AccountId` | Выполнено (задел) |
| NFR-10 | Контроль стоимости LLM, lifecycle S3 | лимит/кэш/таймаут ИИ, `report-cleanup`, lifecycle `reports/` | Выполнено; lifecycle в prod настраивает оператор |
| NFR-11 | Telegram-клиенты; CSP с Telegram-скриптом и iframe | CSP/`Permissions-Policy`, `script-src 'self' https://telegram.org`, `frame-ancestors` Telegram | CSP выполнена; реальный Telegram не проверялся |
| NFR-12 | Документация, миграции, скрипты деплоя, CI | README, ADR 0001–0015, `deploy/`, `scripts/`, CI + CodeQL | Выполнено |

## 4. Результаты проверок

### 4.1. Backend

Команды: `dotnet build backend/MpAnalytics.sln -c Release --no-restore`,
`dotnet test ... --no-build`, `dotnet format ... --verify-no-changes`,
`dotnet ef migrations has-pending-model-changes`.

- Сборка Release: 0 предупреждений, 0 ошибок.
- Unit-тесты: **538/538** пройдены.
- Интеграционные тесты (Testcontainers PostgreSQL + Silo, WireMock):
  **228/228** пройдены.
- `dotnet format --verify-no-changes`: чисто.
- EF-модель синхронизирована с миграциями (`AddAuditLog` — последняя,
  pending-изменений нет).
- Новые тесты Sprint 8: `AuditLogTests`, `RequestContextTests`,
  `AuditLogEntryTests`, `StartupCommandParserTests`,
  `StartupCommandIntegrationTests` (миграция пустой БД,
  `--allow-user` / `--bind-user`),
  `ProductionSecretValidationTests` (Telegram/JWT/encryption/S3/AI),
  `ProductionAuthTests.OpenApi_IsNotMappedInProduction`.

### 4.2. Frontend

Команды: `npm run lint`, `npm run format:check`, `npm test -- --watch=false`,
`npm run build`.

- ESLint: без ошибок; Prettier: все файлы соответствуют.
- Vitest: **191/191** тестов в 44 файлах.
- Production-сборка: 303.68 kB initial (79.43 kB gzip).
- `dist/mp-analytics-web/browser/index.html` — 518 байт, только внешние
  `<script src="https://telegram.org/...">` и `<script src="main-...js">`,
  inline-скриптов/стилей нет; `styles-*.css` подключён внешне.

### 4.3. Compose и runtime

Изолированный проект `mp-analytics-s8`, свежие volumes:

- `docker compose config --quiet` — OK;
- `docker compose -f deploy/compose.prod.yaml --env-file
  deploy/env/production.env.example config --quiet` — OK;
- `caddy validate` для `deploy/Caddyfile` — Valid configuration;
- `docker compose -p mp-analytics-s8 up -d --build --wait` — все сервисы
  healthy; API healthcheck и `/health` → `{"status":"Healthy","checks":
  [{"name":"postgres","status":"Healthy"}]}`;
- `./scripts/seed-demo.sh` — 9/9 шагов: WB и Ozon синхронизированы (по 12
  товаров, 30 дней), 10 дашбордов, XLSX-отчёт 15174 байт, AI-ответ, импорт
  CSV с частичной ошибкой, проверка алертов, webhook `/help` → HTTP 200;
- `./scripts/check-security-headers.sh http://localhost:4200` — OK:
  `Content-Security-Policy`, `Permissions-Policy`, `X-Content-Type-Options`,
  `Referrer-Policy`; CSP содержит `default-src 'self'`, `script-src 'self'
  https://telegram.org`, `style-src 'self' 'unsafe-inline'`, `connect-src
  'self' https://api.telegram.org`, `frame-src`/`frame-ancestors` с
  `https://web.telegram.org` и `https://*.telegram.org`, `object-src 'none'`,
  `base-uri 'self'`, `form-action 'self'`; `script-src 'unsafe-inline'`
  отсутствует;
- прокси `/telegram/webhook` через web без секрета → `401 ProblemDetails`
  «Неверный секрет вебхука»;
- `GET /api/v1/audit` без Bearer → `401 ProblemDetails` + `Cache-Control:
  no-store`; с Bearer возвращает записи `auth.dev.succeeded`,
  `costs.imported`, `reports.created` и др.;
- `X-Correlation-Id` входящий эхом возвращается в ответе (через web и API),
  небезопасное значение заменяется 32-hex id; JSON-логи API содержат
  `CorrelationId` в `Scopes` и запись `RequestContextMiddleware` с методом,
  путём без query, статусом и длительностью;
- CLI в контейнере: `dotnet MpAnalytics.Api.dll --migrate` →
  `Database migrations applied: pending=0`; `--allow-user s8_cli_test` →
  `Allowlist user ensured`, запись в `allowed_users` и аудит
  `admin.allowlist_user.ensured`; оба режима проверены также в
  `ASPNETCORE_ENVIRONMENT=Production` с минимальным окружением (только
  `ConnectionStrings__Postgres`), предупреждений `libgssapi` в логах нет
  (в runtime-образ добавлен `krb5-libs`).

### 4.4. Нагрузочная проверка NFR-2

Стенд: локальный Docker Desktop (macOS), compose-стек в `Development`,
mock WB/Ozon/AI, данные `seed-demo.sh` (24 SKU, 30 дней), API
`http://localhost:5080`. Команда:
`./scripts/load-check.py --api-url http://localhost:5080 --iterations 15
--concurrency 3` (150 запросов к дашбордам, 0 ошибок, 0.79 с суммарно).

| Endpoint | N | p50, мс | p95, мс | max, мс | Лимит p95 | Итог |
|---|---:|---:|---:|---:|---:|---|
| `/dashboard/summary` | 15 | 11.2 | 24.7 | 24.7 | 5 с | PASS |
| `/dashboard/assortment` | 15 | 9.7 | 13.1 | 13.1 | 3 с | PASS |
| `/dashboard/stocks` | 15 | 17.8 | 51.6 | 51.6 | 3 с | PASS |
| `/dashboard/ads` | 15 | 14.6 | 32.1 | 32.1 | 3 с | PASS |
| `/dashboard/funnel` | 15 | 7.8 | 8.8 | 8.8 | 3 с | PASS |
| `/dashboard/reviews` | 15 | 7.9 | 8.8 | 8.8 | 3 с | PASS |
| `/dashboard/search` | 15 | 18.6 | 37.2 | 37.2 | 3 с | PASS |
| `/dashboard/finance` | 15 | 33.8 | 74.5 | 74.5 | 3 с | PASS |
| `/dashboard/supplies` | 15 | 5.2 | 11.2 | 11.2 | 3 с | PASS |
| `/dashboard/prices` | 15 | 9.3 | 25.2 | 25.2 | 3 с | PASS |

- E2E XLSX-отчёт (создание → генерация → скачивание presigned URL):
  **520.9 мс**, 15174 байт, сигнатура ZIP `PK\x03\x04` — PASS (лимит 30 с).
- AI-вопрос (`/api/v1/ai/ask`, mock): **17.6 мс**, инструмент `get_funnel`,
  `fallback=false` — PASS (лимит 30 с).

Это измерение локального mock-стенда, а не production-железа и не live-API;
на VM 4 vCPU/8 ГБ с реальными данными требуется отдельный замер (ручной
чек-лист).

### 4.5. Security-проверки

- `dotnet list backend/MpAnalytics.sln package --vulnerable --include-transitive`:
  уязвимых пакетов нет во всех 8 проектах.
- `npm audit --omit=dev --audit-level=high`: `found 0 vulnerabilities`.
- Production-валидация отклоняет development-заглушки: `Telegram:BotToken`,
  `Telegram:WebhookSecret`, `Jwt:SigningKey`, `Security:TokenEncryptionKey`,
  `Storage:SecretKey`, `Ai:ApiKey` (тесты `ProductionSecretValidationTests`);
  значения `CHANGE_ME*` из `production.env.example` не запустят API.
- В Production не регистрируются `/api/v1/auth/dev` и `/openapi/v1.json`
  (`ProductionAuthTests`), `Cache-Control: no-store` на `/api/*`.
- CSP не разрешает inline-скрипты; HSTS добавляет Caddy; наружу в prod-compose
  опубликованы только 80/443 Caddy.
- Дополнительные меры: `Permissions-Policy`, `X-Content-Type-Options`,
  `Referrer-Policy`, ограниченный `client_max_body_size 4m`, rate limiting,
  constant-time проверка `initData`/webhook secret, шифрование токенов WB/Ozon,
  аудит действий без секретов/ПДн.
- CI security job проверяет NuGet/npm-аудит; CodeQL workflow добавлен для C#
  и TypeScript (локально не запускался — выполнится в GitHub Actions).

### 4.6. Бэкап, проверка и восстановление

Изолированный стенд, дамп от 2026-12-28 07:11 UTC:

- `./scripts/backup-db.sh`: создан `mp_analytics_20261228T071141Z.dump`
  размером 597092 байт, права `600`, SHA-256 записан в `.sha256`, retention
  14 дней.
- `./scripts/verify-backup.sh`: checksum проверен, временная БД создана и
  удалена, восстановление успешно: **11 миграций, 29 таблиц**, `allowed_users:
  2`, `sync_runs: 2`.
- Дамп с испорченным checksum отклонён с ошибкой «SHA-256 не совпадает»;
  `restore-db.sh` без `--yes` отказывается работать.
- Учение восстановления на основном стеке: остановлены `api`/`web`, из БД
  удалены `s8_cli_test` и все записи `audit_log` (осталось
  `allowed_users=1`, `audit_log=0`, `sync_runs=2`); выполнен
  `./scripts/restore-db.sh <dump> --yes`; стек поднят, `/health` — Healthy;
  восстановлены `allowed_users=2`, `audit_log=5` (снимок на момент дампа),
  `sync_runs=2`, пользователь `s8_cli_test` на месте.
- CI-job `Compose stack` выполняет seed → backup → verify на каждом прогоне.

### 4.7. Production-конфигурация и CI

- `deploy/compose.prod.yaml`: `restart: unless-stopped` (кроме one-shot
  `migrate`), healthcheck’и, `no-new-privileges`, ротация Docker-логов
  5×10 МБ, обязательные переменные `${VAR:?}`, внешний S3.
- `deploy/Caddyfile`: автоматический HTTPS, HSTS, reverse proxy на web:8080.
- `deploy/runbook.md`: первичная установка, DNS/S3, Telegram webhook/menu
  button, allowlist, обновление/откат, cron бэкапов, восстановление,
  security-чек-лист.
- CI обновлён: production compose config, Caddy validate, security headers,
  seed-demo, load-check smoke, backup/verify, NuGet/npm audit; CodeQL.

## 5. Что остаётся на ручную приёмку

1. **Реальный сервер и домен**: развернуть по `deploy/runbook.md`, проверить
   выпуск TLS Let's Encrypt, редирект HTTP→HTTPS, HSTS, CSP в реальном
   Telegram (iOS/Android/Desktop), `/openapi/` и `/api/v1/auth/dev` → 404.
2. **Реальный Telegram-бот**: заполнить токен/секрет вебхука, выполнить
   `setWebhook`/`setChatMenuButton`, проверить `/start`, `/summary`, `/report`,
   `/ask`, `/alerts`, `/sync`, `/settings`, `/costs` на реальном клиенте;
   добавить первого пользователя через `--bind-user` (предпочтительно) или
   `--allow-user`.
3. **Внешний S3**: создать бакет и ограниченный ключ, настроить публичный
   endpoint и lifecycle `reports/` (30 дней), проверить presigned-скачивание
   XLSX из Telegram и браузера.
4. **Live-интеграции**: ввести реальные токены WB/Ozon в Mini App на тестовом
   кабинете, выполнить полную синхронизацию, сверить метрики с кабинетом и
   проверить live-контракты (WB/Ozon, DeepSeek) с реальными ключами; при
   отсутствии ключа DeepSeek задать `AI_ENABLED=false`.
5. **Эксплуатация**: настроить cron `backup-db.sh` (ежедневно),
   `verify-backup.sh` (еженедельно), offsite-копирование и мониторинг
   `/health`/логов; провести пробное восстановление из offsite-копии.
6. **Нагрузка и безопасность на production**: прогнать согласованный
   нагрузочный сценарий на VM с реальными данными и проверить GitHub
   CodeQL/Dependabot после пуша ветки; при необходимости включить branch
   protection и обязательные checks.

## 6. Известные ограничения и принятые риски v1.0

- Live-контракты WB/Ozon/DeepSeek/Telegram API зафиксированы WireMock-тестами
  и mock-режимом; реальные ключи и устройства в этом окружении недоступны.
- Один инстанс API/web/Caddy/PostgreSQL; очереди (отчёты, бот, Quartz) —
  in-memory, без HA и горизонтального масштабирования; при рестарте зависшие
  задачи помечаются `failed`.
- Аудит-журнал без UI и retention; allowlist управляется только CLI; запись
  аудита идёт в основную БД без outbox.
- Отдельного Telegram-канала алертов разработчику нет: используется правило
  `sync_failure`, журнал алертов и структурированные логи.
- CSP оставляет `style-src 'unsafe-inline'` ради Angular Material; скрипты
  без `unsafe-inline`/`unsafe-eval`; реальный Telegram WebView нужно проверить
  на отсутствие CSP-нарушений в консоли.
- Бэкапы по умолчанию host-local; offsite-копирование — ответственность
  оператора. TLS Caddy требует публичного DNS и портов 80/443.
- Сводка P&L остаётся валовой; финансовая юнит-экономика — в дашборде
  «Финансы». Загрузка файлов в Telegram-бот не поддерживается.
- HTTP/OData-интеграция 1С и UI управления расписаниями/лимитами ИИ/шаблонами
  сообщений остаются после v1.0.
- Первичная привязка allowlist по username (`--allow-user`) остаётся для
  совместимости; перед выдачей доступа рекомендуется заранее привязать
  Telegram ID через `--bind-user` (ADR 0015).
- В Live-режиме ИИ очищенные фрагменты отзывов уходят внешнему провайдеру;
  остаточный риск свободного текста и необходимость DPA фиксируются ADR 0015
  и `docs/ai.md` (при отказе от DPA — `Ai:Enabled=false`).
- CSP и security headers проверяются скриптом `check-security-headers.sh` в
  security/Compose CI и перед production-деплоем, а не unit-тестами фронтенда
  (ADR 0015).

## 7. Чек-лист ручной приёмки и передачи

- [ ] Заполнен `deploy/env/production.env` (права 600, все `CHANGE_ME*`
      заменены, ключи сгенерированы `openssl`), файл не в git.
- [ ] Production-стек поднят, `migrate` завершился 0, `api`/`web` healthy,
      Caddy выпустил TLS, HTTP редиректит на HTTPS.
- [ ] `curl -fsSI https://<DOMAIN>/` содержит CSP, `Permissions-Policy`, HSTS;
      `/health` отвечает `Healthy`; `/openapi/` и `/api/v1/auth/dev` — 404.
- [ ] Telegram webhook установлен с `secret_token`, menu button открывает
      Mini App, бот работает только для allowlist.
- [ ] Внешний S3 настроен, XLSX-отчёт скачивается по presigned URL, lifecycle
      `reports/` включён.
- [ ] Live-синхронизация WB/Ozon и live-ИИ проверены на реальных ключах
      (или ИИ отключён флагом); метрики сверены с кабинетами.
- [ ] Cron бэкапов и offsite-копирование настроены, `verify-backup.sh`
      проходит, пробное восстановление выполнено.
- [ ] Проведены реальные проверки Telegram iOS/Android/Desktop и нагрузочный
      замер на production-железе; результаты приложены к передаче.
- [ ] Проверены результаты CodeQL/Dependabot в GitHub; при необходимости
      включены обязательные проверки ветки.
- [ ] Заказчик ознакомлен с разделом 6 «Известные ограничения» и принял риски
      v1.0.

## 8. Воспроизведение проверок

```bash
# backend
dotnet build backend/MpAnalytics.sln -c Release --no-restore
dotnet test backend/MpAnalytics.sln -c Release --no-build
dotnet format backend/MpAnalytics.sln --verify-no-changes --no-restore
dotnet ef migrations has-pending-model-changes \
  --project backend/src/MpAnalytics.Infrastructure \
  --startup-project backend/src/MpAnalytics.Api \
  --configuration Release --no-build

# frontend
cd web && npm run lint && npm run format:check && npm test -- --watch=false && npm run build

# compose, безопасность, нагрузка и бэкапы
docker compose config --quiet
docker compose -f deploy/compose.prod.yaml \
  --env-file deploy/env/production.env.example config --quiet
./scripts/dev-up.sh
./scripts/seed-demo.sh
./scripts/check-security-headers.sh http://localhost:4200
./scripts/load-check.py --api-url http://localhost:5080
BACKUP_DIR=/tmp/mp-backups ./scripts/backup-db.sh
BACKUP_DIR=/tmp/mp-backups ./scripts/verify-backup.sh
./scripts/dev-down.sh --volumes

# аудит зависимостей
dotnet list backend/MpAnalytics.sln package --vulnerable --include-transitive
(cd web && npm audit --omit=dev --audit-level=high)
```

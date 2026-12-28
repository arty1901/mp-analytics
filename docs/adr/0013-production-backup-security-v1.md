# ADR 0013 — Production-деплой, бэкапы и security-усиление v1.0

- Статус: Принято
- Дата: 2026-12-28
- Опирается на: ADR 0003, ADR 0008, ADR 0012

## Контекст

Sprint 8 завершает версию 1.0 и передачу. Локальный `compose.yaml` из
ADR 0012 намеренно использует Development, dev-заглушки секретов и не
предназначен для production. Для запуска на одном сервере (РФ, Docker
Compose + Caddy, см. PLAN 8.4) нужны отдельные production-артефакты: TLS,
миграции до старта API, способ добавить первого пользователя в allowlist,
закрытые внутренние сервисы и обязательные секреты без значений по
умолчанию.

Одновременно security-проверка и приёмка выявили пробелы относительно
PLAN: FR-1.7/FR-14.3 — журнал аудита действий (`audit_log` присутствует в
модели данных, но не реализован), NFR-7 — correlation id в структурированных
логах, NFR-11 — CSP для Telegram Mini App, NFR-6 — ежедневные бэкапы БД с
хранением 14 дней и проверенным восстановлением. Production-валидация
проверяла только непустоту секретов и пропускала бы development-заглушки
из `.env.example`.

## Решение

### Production Compose, Caddy и CLI-режимы API

- `deploy/compose.prod.yaml` — отдельная production-конфигурация: PostgreSQL
  17 без публикации портов, one-shot сервис `migrate` (тот же образ API),
  внутренние `api` и `web`, публичный `caddy` на 80/443, внешний
  S3-совместимый сервис (в production-стек не входит). `api` стартует только
  после `service_completed_successfully` для `migrate` и healthy PostgreSQL;
  `web` — после healthy `api`; `caddy` — после healthy `web`.
- Секреты и параметры передаются через `deploy/env/production.env`
  (пример — `deploy/env/production.env.example`); обязательные переменные
  объявлены как `${VAR:?}` без значений по умолчанию. Пример содержит
  только заглушки `CHANGE_ME_*`; `Production` дополнительно отклоняет
  известные development-заглушки (`not-for-production`, `dev-only`,
  `change-me`, dev-ключ шифрования и dev-пароль S3) валидацией опций при
  старте.
- В API добавлены CLI-режимы, выполняемые до старта хоста и фоновых задач:
  - `--migrate` — применяет EF-миграции (только `ConnectionStrings__Postgres`);
  - `--allow-user <username>` — идемпотентно добавляет пользователя в
    `allowed_users` (используется для bootstrap первого администратора
    через `docker compose ... run --rm --no-deps migrate dotnet
    MpAnalytics.Api.dll --allow-user <username>`). Публичного API/UI
    управления allowlist в v1 нет.
- `deploy/Caddyfile` автоматически получает TLS-сертификат (Let's Encrypt
  при публичном DNS), добавляет HSTS и проксирует весь трафик на `web:8080`
  (nginx внутри проксирует `/api/`, `/health`, `/openapi/` и
  `/telegram/webhook` на API).
- `deploy/runbook.md` описывает подготовку сервера, DNS, S3, env, первый
  деплой, Telegram webhook/menu button, обновление/откат, бэкапы и
  восстановление.

### Резервное копирование и проверенное восстановление (NFR-6)

- `scripts/backup-db.sh` снимает `pg_dump --format=custom --no-owner
  --no-privileges` через `docker compose exec -T postgres`, проверяет
  читаемость архива `pg_restore --list`, пишет атомарно с правами `600`,
  сохраняет SHA-256 и удаляет дампы старше `RETENTION_DAYS` (по умолчанию
  14). Скрипт поддерживает `COMPOSE_FILE`, `COMPOSE_ENV_FILE`, `BACKUP_DIR`
  и подходит для dev- и prod-стека.
- `scripts/restore-db.sh <file> --yes` проверяет checksum и восстанавливает
  дамп в целевую БД с `--clean --if-exists --no-owner --no-privileges
  --exit-on-error`; без `--yes` не запускается.
- `scripts/verify-backup.sh [file]` восстанавливает последний (или
  указанный) дамп во временную БД, проверяет наличие истории EF-миграций и
  ключевых таблиц и удаляет временную БД. CI выполняет seed → backup →
  verify на каждом прогоне compose-стека; на сервере — ежедневный cron
  бэкапа и еженедельная проверка (плюс копирование в внешнее хранилище).

### Аудит действий и correlation id (FR-1.7, FR-14.3, NFR-7)

- Таблица `audit_log` (`id` uuid v7, `actor_user_id?`, `action`,
  `entity_type?`, `entity_id?`, `details?`, `correlation_id?`,
  `occurred_at` timestamptz) с индексами по времени и actor. Пишутся
  события входов (успех/отказ/ошибка, dev-auth), изменения токенов WB и
  ключей Ozon, себестоимости и импортов, CRUD правил алертов, создание
  отчётов и мутации привязок каталога. Секреты, `initData`, JWT,
  Telegram ID и тексты не сохраняются; для анонимных отказов actor пуст.
- `GET /api/v1/audit?limit=` (Bearer, 1..200, по умолчанию 50) отдаёт
  журнал для разбора инцидентов; UI-экрана журнала в v1 нет. Retention
  аудита не ограничен.
- `RequestContextMiddleware` принимает `X-Correlation-Id` только из
  безопасного алфавита `[A-Za-z0-9._-]{1,64}`, иначе генерирует новый,
  кладёт его в `HttpContext.TraceIdentifier`, возвращает в заголовке ответа
  и scope JSON-лога; middleware пишет одну структурированную запись на
  запрос (метод, путь без query, статус, длительность). JSON-форматтер
  консоли включает scopes.
- API дополнительно отдаёт `X-Content-Type-Options: nosniff`,
  `Referrer-Policy: strict-origin-when-cross-origin` и для `/api/*` —
  `Cache-Control: no-store`.

### CSP и заголовки Mini App (NFR-11)

- `web/nginx.conf` отдаёт:
  - `Content-Security-Policy`: `default-src 'self'`, `script-src 'self'
    https://telegram.org`, `style-src 'self' 'unsafe-inline'` (Angular
    Material использует inline-стили), `connect-src 'self'
    https://api.telegram.org`, `frame-src` и `frame-ancestors` с
    `https://web.telegram.org` и `https://*.telegram.org`, `object-src
    'none'`, `base-uri 'self'`, `form-action 'self'`;
  - `Permissions-Policy` с отключением камеры, микрофона, геолокации,
    платежей и USB.
- В `web/angular.json` для production отключён `inlineCritical`, чтобы
  Angular не вставлял inline-скрипт в `index.html`; это позволяет обойтись
  без `script-src 'unsafe-inline'`. nginx также проксирует
  `/telegram/webhook`, поэтому Caddy проксирует только на web.
- HSTS добавляет Caddy на TLS-терминации. CSP не отправляется API и
  локальным `ng serve` (там Telegram-скрипт и inline-стили разработки не
  ограничиваются).

### Нагрузочная проверка и приёмка (NFR-2)

- `scripts/load-check.py` проверяет dev-auth, прогревает endpoints, измеряет
  p50/p95/max для `/dashboard/summary` (порог p95 5 с) и девяти дашбордов
  (порог 3 с) при пуле до 3 конкурентных клиентов, а также e2e XLSX-отчёт и
  AI-вопрос (порог 30 с). Ненулевой exit — при ошибке запроса или
  превышении порога.
- `docs/acceptance.md` фиксирует результаты локального прогона на
  seed-demo mock-данных, массивы FR/NFR, security-чек-лист, бэкап-учения,
  известные ограничения и чек-лист передачи. CI выполняет smoke-версию
  load-check, проверку CSP-заголовков, seed, backup и verify.

## Последствия

- Production-деплой сводится к заполнению env, `docker compose -f
  deploy/compose.prod.yaml ... up -d --build --wait` и настройке Telegram;
  TLS-сертификат требует публичного DNS и открытых 80/443. Production-стек
  не поднимается в CI (только конфиг и Caddy validate), на реальном сервере
  и с реальными ключами не проверялся.
- Миграции в production — one-shot сервисом перед API; откат кода без
  отката схемы возможен только при совместимости, иначе восстановление из
  дампа. Бэкапы по умолчанию лежат на хосте; защита от потери VM требует
  внешнего копирования, которое выполняет оператор (runbook).
- Аудит v1 не имеет UI и retention; при росте нагрузки потребуется политика
  очистки/архивирования. Запись аудита идёт в ту же БД без outbox; сбой БД
  валит операцию целиком.
- `style-src 'unsafe-inline'` остаётся компромиссом ради Angular Material;
  скрипты ограничены `'self'` и `https://telegram.org`. Реальный Telegram
  iOS/Android/Desktop и live-провайдеры по-прежнему требуют ручной
  проверки перед публичным запуском (см. `docs/acceptance.md`).
- Дополнительные CLI-режимы не запускают фоновые воркеры и не выполняют
  recovery-логику; `--allow-user` использует только БД и не требует
  остальных секретов.

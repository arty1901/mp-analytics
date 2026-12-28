# Runbook: production-деплой MP Analytics v1.0

Документ для одного сервера (РФ, Docker Compose + Caddy) по PLAN 8.4 и
ADR 0013. Production-стек: PostgreSQL 17 (внутренняя сеть), one-shot
`migrate`, API, web (nginx), Caddy (TLS 80/443). S3-хранилище внешнее и
настраивается заранее. Секреты — только в `deploy/env/production.env`
(в git не попадает).

## 1. Что нужно до первого деплоя

- VM: 4 vCPU / 8 ГБ RAM / 40+ ГБ SSD, Ubuntu 24.04 LTS (или аналог),
  Docker Engine 27+ с плагином `docker compose`, `git`, `curl`, `openssl`,
  `cron`.
- DNS: A-запись домена (например, `analytics.example.ru`) на IP сервера;
  открыты входящие 80/tcp и 443/tcp+udp. SSH ограничить по ключам/адресам.
- Telegram-бот `@vladawbbot` (или ваш): токен от `@BotFather`, отдельный
  секрет вебхука (`TELEGRAM_WEBHOOK_SECRET`, генерируется случайно).
- Внешнее S3-совместимое хранилище (например, Yandex Object Storage):
  - бакет создан заранее (API в Production его не создаёт), доступ по
    ключу с правами чтения/записи/удаления/списка только на этот бакет;
  - `STORAGE_ENDPOINT` и `STORAGE_PUBLIC_ENDPOINT` — публичный HTTPS
    endpoint S3 (он же используется в presigned-ссылках);
  - lifecycle-правило на префикс `reports/`: удаление объектов через 30
    дней (дублирует `report-cleanup`, но защищает при простое API).
- Ключ DeepSeek, если `AI_ENABLED=true` и `AI_MODE=Live`; иначе
  `AI_ENABLED=false`.

## 2. Установка и первичная настройка

```bash
sudo apt-get update && sudo apt-get install -y git curl openssl cron
# Docker Engine и плагин compose — по официальной инструкции Docker для Ubuntu.
sudo git clone <repo-url> /opt/mp-analytics
cd /opt/mp-analytics
# Для воспроизводимого деплоя переключитесь на тег/коммит версии 1.0.
```

Создайте env-файл и заполните все `CHANGE_ME*`:

```bash
cp deploy/env/production.env.example deploy/env/production.env
chmod 600 deploy/env/production.env
openssl rand -base64 48   # JWT_SIGNING_KEY
openssl rand -base64 32   # TOKEN_ENCRYPTION_KEY
openssl rand -hex 32      # TELEGRAM_WEBHOOK_SECRET
openssl rand -base64 36   # POSTGRES_PASSWORD (без ';' и кавычек)
```

Проверьте конфигурацию (значения из примера проходят только как
синтаксическая проверка, но не запустят Production из-за валидации
заглушек):

```bash
docker compose -f deploy/compose.prod.yaml \
  --env-file deploy/env/production.env config --quiet
```

## 3. Первый запуск

```bash
cd /opt/mp-analytics
docker compose -f deploy/compose.prod.yaml \
  --env-file deploy/env/production.env up -d --build --wait
```

Порядок: `postgres` healthy → one-shot `migrate` (`--migrate`) завершается
с кодом 0 → `api` healthy → `web` healthy → `caddy` получает TLS-сертификат
(Let's Encrypt; нужны DNS и порты 80/443) и начинает проксировать HTTPS.
Caddy хранит сертификаты в volume `caddy-data`; продление автоматическое.

Первый пользователь allowlist добавляется CLI-режимом (публичного API/UI
управления allowlist в v1 нет; команда идемпотентна и пишет аудит):

```bash
docker compose -f deploy/compose.prod.yaml \
  --env-file deploy/env/production.env \
  run --rm --no-deps migrate \
  dotnet MpAnalytics.Api.dll --allow-user <telegram_username>
```

Проверка после старта:

```bash
curl -fsS "https://<DOMAIN>/health"
curl -fsSI "https://<DOMAIN>/" | head -20
# Ожидаются 200, status=Healthy, CSP/Permissions-Policy/HSTS, редирект HTTP→HTTPS.
```

## 4. Telegram: webhook и menu button

Выполняйте в защищённой оболочке; команды берут значения из env-файла и
не пишут их в вывод. Токен не передавайте в логи/чаты.

```bash
cd /opt/mp-analytics
set -a
. deploy/env/production.env
set +a

curl -fsS "https://api.telegram.org/bot${TELEGRAM_BOT_TOKEN}/setWebhook" \
  --data-urlencode "url=https://${DOMAIN}/telegram/webhook" \
  --data-urlencode "secret_token=${TELEGRAM_WEBHOOK_SECRET}" \
  --data-urlencode 'allowed_updates=["message"]'

curl -fsS "https://api.telegram.org/bot${TELEGRAM_BOT_TOKEN}/setChatMenuButton" \
  --data-urlencode "menu_button={\"type\":\"web_app\",\"text\":\"Аналитика\",\"web_app\":{\"url\":\"https://${DOMAIN}/\"}}"

curl -fsS "https://api.telegram.org/bot${TELEGRAM_BOT_TOKEN}/getWebhookInfo"
```

Webhook идёт по цепочке Caddy → web/nginx (`/telegram/webhook`) → API, где
проверяется `X-Telegram-Bot-Api-Secret-Token`. После входа в Mini App
токены WB/Ozon вводятся в разделе «Настройки» и шифруются at rest ключом
`TOKEN_ENCRYPTION_KEY`.

## 5. Бэкапы и проверенное восстановление (NFR-6)

Скрипты работают через Docker Compose и умеют dev-, и prod-стек:

- `scripts/backup-db.sh` — `pg_dump --format=custom --no-owner
  --no-privileges`, проверка `pg_restore --list`, атомарная запись, права
  600, SHA-256, retention `RETENTION_DAYS=14` дней;
- `scripts/restore-db.sh <dump> --yes [--force]` — проверка checksum,
  safety-дамп текущей БД в `BACKUP_DIR`, отказ при запущенных `api`/`web`
  (кроме явного `--force`) и атомарное восстановление в целевую БД
  (`--clean --if-exists --single-transaction --exit-on-error`);
- `scripts/verify-backup.sh [dump]` — восстановление последнего (или
  указанного) дампа во временную БД, проверка истории EF-миграций и
  ключевых таблиц, удаление временной БД.

Переменные для prod-стека:

```bash
export COMPOSE_FILE=deploy/compose.prod.yaml
export COMPOSE_ENV_FILE=deploy/env/production.env
export BACKUP_DIR=/var/backups/mp-analytics
export RETENTION_DAYS=14
```

Первый ручной прогон (после деплоя):

```bash
cd /opt/mp-analytics
sudo -E install -d -m 700 /var/backups/mp-analytics
sudo -E ./scripts/backup-db.sh
sudo -E ./scripts/verify-backup.sh
```

Cron (`sudo crontab -e`), время — локальное время сервера; выберите окно
после ночной синхронизации и до рабочего дня:

```cron
15 4 * * * cd /opt/mp-analytics && COMPOSE_FILE=deploy/compose.prod.yaml COMPOSE_ENV_FILE=deploy/env/production.env BACKUP_DIR=/var/backups/mp-analytics RETENTION_DAYS=14 ./scripts/backup-db.sh >> /var/log/mp-analytics-backup.log 2>&1
30 4 * * 0 cd /opt/mp-analytics && COMPOSE_FILE=deploy/compose.prod.yaml COMPOSE_ENV_FILE=deploy/env/production.env BACKUP_DIR=/var/backups/mp-analytics ./scripts/verify-backup.sh >> /var/log/mp-analytics-verify.log 2>&1
```

Дополнительно настройте offsite-копирование дампов и `.sha256` (rclone,
scp или объектное хранилище с отдельными правами) — без этого потеря VM
теряет и бэкапы. Проверяйте offsite-копию раз в месяц и ротацию логов.

Восстановление на основном стеке (плановое учение или инцидент):

```bash
cd /opt/mp-analytics
export COMPOSE_FILE=deploy/compose.prod.yaml
export COMPOSE_ENV_FILE=deploy/env/production.env
export BACKUP_DIR=/var/backups/mp-analytics

# 1. Остановить сервисы, работающие с БД (postgres остаётся запущен).
docker compose -f "$COMPOSE_FILE" --env-file "$COMPOSE_ENV_FILE" stop api web caddy
# 2. Восстановить выбранный дамп (проверяет SHA-256, снимает safety-дамп
#    в BACKUP_DIR и выполняет pg_restore одной транзакцией).
./scripts/restore-db.sh /var/backups/mp-analytics/mp_analytics_<UTC>.dump --yes
# 3. Поднять стек; migrate повторно применит миграции (идемпотентно).
docker compose -f "$COMPOSE_FILE" --env-file "$COMPOSE_ENV_FILE" up -d --wait
# 4. Проверить health, вход в Mini App и последние записи /api/v1/audit.
curl -fsS "https://<DOMAIN>/health"
```

Не восстанавливайте дамп поверх работающего API: активные соединения могут
держать блокировки, а кэши/воркеры — устаревшее состояние. Если проверка
checksum завершилась ошибкой, файл повреждён — используйте другой дамп или
offsite-копию.

## 6. Обновление и откат

Обновление:

```bash
cd /opt/mp-analytics
git fetch --tags && git checkout <tag-or-commit>
# При необходимости обновите deploy/env/production.env.
docker compose -f deploy/compose.prod.yaml \
  --env-file deploy/env/production.env up -d --build --wait
```

`migrate` выполнится до старта нового API. Для трассировки обновляйте
`APP_VERSION` в env.

Откат:

1. Верните предыдущий тег/коммит в git.
2. Если схема БД изменилась несовместимо — восстановите дамп, снятый перед
   обновлением (`restore-db.sh`), затем поднимите предыдущую версию.
3. Если миграция совместима — достаточно `up -d --build --wait` на
   предыдущем теге; `migrate` увидит применённые миграции и завершится 0.

Перед обновлением рекомендуется ручной бэкап: `./scripts/backup-db.sh`.

## 7. Наблюдаемость и эксплуатация

```bash
cd /opt/mp-analytics
COMPOSE="docker compose -f deploy/compose.prod.yaml --env-file deploy/env/production.env"
$COMPOSE ps
$COMPOSE logs -f --tail=200 api
$COMPOSE logs --since=1h web caddy migrate
```

- Логи API — JSON (`AddJsonConsole`, scopes включены): каждая запись
  содержит scope `CorrelationId`, запросы логируются методом/путём без
  query/статусом/длительностью; `X-Correlation-Id` возвращается клиенту.
  Секреты, `initData` и JWT в логи не попадают.
- `/health` проверяет PostgreSQL; Docker healthcheck’и контролируют
  `api`, `web`, `postgres`.
- Журнал аудита: `GET /api/v1/audit?limit=200` с JWT пользователя; в БД —
  таблица `audit_log`. Retention аудита не ограничен (v1).
- Сбои синхронизации и алерты видны в `/api/v1/sync/status` и журнале
  алертов; при необходимости настройте внешний мониторинг на `/health` и
  лог-агрегатор (journald/Docker json-file с ротацией 5×10 МБ задана в
  compose).
- Лимиты Docker-логов уже заданы (`max-size=10m`, `max-file=5`).

## 8. Нагрузочная и security-проверка

Локально/на стенде после `./scripts/seed-demo.sh`:

```bash
./scripts/load-check.py --api-url http://localhost:5080
./scripts/check-security-headers.sh http://localhost:4200
```

`load-check.py` проверяет p95 `/dashboard/summary` ≤ 5 с, остальных
дашбордов ≤ 3 с при concurrency 3, а также e2e XLSX-отчёт и AI-ответ
≤ 30 с. На production-стенде скрипт требует Development/dev-auth; для
Production используйте синтетический smoke через валидный Telegram JWT или
результаты staging-прогона (см. `docs/acceptance.md`).

Security-чек-лист перед публичным запуском:

- [ ] `deploy/env/production.env` имеет права 600, не в git; все
      `CHANGE_ME*` заменены; ключи сгенерированы `openssl`.
- [ ] Наружу опубликованы только 80/443 Caddy; PostgreSQL/API/web недоступны
      с хоста (нет `ports`); SSH ограничен.
- [ ] TLS-сертификат выпущен, HTTP редиректит на HTTPS, HSTS присутствует.
- [ ] `curl -fsSI https://<DOMAIN>/` содержит CSP с `script-src 'self'
      https://telegram.org` и `frame-ancestors` для `web.telegram.org` /
      `*.telegram.org`, а также `X-Content-Type-Options` и
      `Permissions-Policy`.
- [ ] Webhook зарегистрирован с `secret_token`, `getWebhookInfo` показывает
      HTTPS URL; бот отвечает только пользователям allowlist.
- [ ] `--allow-user` добавлен только нужный Telegram username; проверьте
      `allowed_users`.
- [ ] `/openapi/` и `/api/v1/auth/dev` недоступны в Production (404).
- [ ] Бэкап выполнен, `verify-backup.sh` прошёл, cron и offsite-копирование
      настроены; проведено пробное восстановление.
- [ ] В `/api/v1/audit` видны входы и изменения настроек; токены WB/Ozon
      не отображаются в API и логах.
- [ ] Зависимости проверены (`dotnet list ... --vulnerable`, `npm audit`),
      Dependabot и CodeQL включены в GitHub.
- [ ] Реальные токены WB/Ozon и DeepSeek проверены на тестовом кабинете;
      реальный Telegram iOS/Android/Desktop проверен вручную (в v1 это
      остаётся обязательным шагом приёмки, см. `docs/acceptance.md`).

## 9. Известные ограничения production-стека

- Один инстанс API/web/Caddy и один PostgreSQL; горизонтального
  масштабирования и HA нет (NFR-3 — 99% в рабочее время на одной VM).
- Фоновые очереди отчётов/бот-апдейтов и Quartz job store — in-memory на
  инстанс; при рестарте зависшие задачи помечаются `failed`.
- S3-бакет и lifecycle `reports/` создаются оператором; API проверяет
  доступность S3 при работе, но не создаёт бакет в Production.
- Аудит-журнал без UI и retention; allowlist управляется CLI-командой.
- Caddy получает сертификат только при доступном публичном DNS; для
  закрытого контура потребуется внутренний ACME/self-signed (вне v1).

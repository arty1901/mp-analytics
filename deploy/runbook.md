# Runbook: production-деплой MP Analytics v1.0

Документ для одного сервера (РФ, Docker Compose + Caddy) по PLAN 8.4 и
ADR 0013. Production-стек: PostgreSQL 17 (внутренняя сеть), one-shot
`migrate`, API, web (nginx), Caddy (TLS 80/443). S3-хранилище внешнее и
настраивается заранее. Секреты — только в `deploy/env/production.env`
(в git не попадает).

## 1. Что нужно до первого деплоя

- VM: 4 vCPU / 8 ГБ RAM / 40+ ГБ SSD, Ubuntu 24.04 LTS (или аналог),
  Docker Engine 27+ с плагином `docker compose`, `git`, `curl`, `openssl`,
  `python3` (для `scripts/load-check.py`), `cron`.
- Пользователь деплоя (например, `deploy`) добавлен в группу `docker`:
  `sudo usermod -aG docker "$USER"` и повторный вход в сессию; проверка —
  `docker compose version`. Без группы `docker` скрипты придётся запускать
  через `sudo`, но тогда переменные окружения передавайте явно (см. раздел
  6): `sudo -E` может не сохранить `COMPOSE_FILE`/`BACKUP_DIR`.
- DNS: A-запись домена (например, `analytics.example.ru`) на IP сервера;
  открыты входящие 80/tcp и 443/tcp+udp. SSH ограничить по ключам/адресам.
- Имена Compose-проектов разделены: production — `mp-analytics-prod`
  (`deploy/compose.prod.yaml`), dev — `mp-analytics-dev` (`compose.yaml`).
  Тома получают префикс проекта (`mp-analytics-prod_*` и
  `mp-analytics-dev_*`), поэтому dev-стек не перезаписывает production;
  `scripts/dev-up.sh` дополнительно отказывается стартовать на хосте с
  `deploy/env/production.env` или запущенным `mp-analytics-prod`.
- Telegram-бот `@vladawbbot` (или ваш): токен от `@BotFather`, отдельный
  секрет вебхука (`TELEGRAM_WEBHOOK_SECRET`, генерируется случайно).
- Внешнее S3-совместимое хранилище (например, Yandex Object Storage):
  - бакет создан заранее (API в Production его не создаёт), доступ по
    ключу с правами чтения/записи/удаления/списка только на этот бакет
    (удаление workspace требует `ListBucket` и `DeleteObject` на префикс
    `workspaces/`);
  - `STORAGE_ENDPOINT` и `STORAGE_PUBLIC_ENDPOINT` — публичный HTTPS
    endpoint S3 (он же используется в presigned-ссылках);
  - lifecycle-правило на префикс `workspaces/`: удаление объектов через 30
    дней (дублирует `report-cleanup`, но защищает при простое API). Старые
    объекты `reports/` переносятся миграцией в `workspaces/{id}/reports/`;
    после успешной миграции правило на `reports/` можно удалить.
- Ключ DeepSeek, если `AI_ENABLED=true` и `AI_MODE=Live`; иначе
  `AI_ENABLED=false`.

## 2. Установка и первичная настройка

```bash
sudo apt-get update && sudo apt-get install -y git curl openssl cron python3
# Docker Engine и плагин compose — по официальной инструкции Docker для Ubuntu.
sudo usermod -aG docker "$USER"
# Перезайдите по SSH (или выполните newgrp docker), чтобы применилась группа.
sudo install -d -m 755 -o "$USER" -g "$(id -gn)" /opt/mp-analytics
git clone <repo-url> /opt/mp-analytics
cd /opt/mp-analytics
# Для воспроизводимого деплоя переключитесь на тег/коммит версии 1.0.
```

Каталог `/opt/mp-analytics` должен принадлежать пользователю деплоя, а не
root — не используйте `sudo git clone`. Если каталог ранее создан через
`sudo`, верните владение: `sudo chown -R "$USER:$(id -gn)" /opt/mp-analytics`.

Создайте env-файл и заполните все `CHANGE_ME*`:

```bash
cp deploy/env/production.env.example deploy/env/production.env
chmod 600 deploy/env/production.env
openssl rand -base64 48   # JWT_SIGNING_KEY
openssl rand -base64 32   # TOKEN_ENCRYPTION_KEY
openssl rand -hex 32      # TELEGRAM_WEBHOOK_SECRET
openssl rand -base64 36   # POSTGRES_PASSWORD (без ';' и кавычек)
```

Срок жизни JWT по умолчанию — 15 минут (`JWT_LIFETIME=00:15:00`, допустимо
5–30 минут). Ссылки на отчёты живут 5 минут по умолчанию
(`REPORT_DOWNLOAD_URL_TTL_MINUTES`, допустимо 1–5), документ в Telegram
отправляется до 50 МБ (`REPORT_BOT_MAX_FILE_BYTES`, не больше 52428800).
Сохраните копии `JWT_SIGNING_KEY` и `TOKEN_ENCRYPTION_KEY` (или всех ключей
колец) в защищённом офлайн-хранилище: без KEK восстановленная из дампа БД
не сможет расшифровать токены WB/Ozon. Для ротации ключей используйте
override-файл compose (см. раздел 5).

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

Порядок: `postgres` healthy → one-shot `migrate` (`command: ["--migrate"]`,
`ENTRYPOINT` образа `dotnet MpAnalytics.Api.dll`) завершается с кодом 0 →
`api` healthy → `web` healthy → `caddy` получает TLS-сертификат
(Let's Encrypt; нужны DNS и порты 80/443) и начинает проксировать HTTPS.
Caddy хранит сертификаты в volume `caddy-data`; продление автоматическое.
`up -d --wait` дожидается healthy-сервисов и успешного завершения one-shot
`migrate`; дополнительно убедитесь, что `migrate` имеет статус `Exited (0)`:

```bash
docker compose -f deploy/compose.prod.yaml \
  --env-file deploy/env/production.env ps -a
docker compose -f deploy/compose.prod.yaml \
  --env-file deploy/env/production.env logs migrate
```

> Если на хосте уже запускался стек старой версии с именем проекта
> `mp-analytics`, его тома назывались `mp-analytics_postgres-data` и т. д.
> Текущий production-проект — `mp-analytics-prod` (тома
> `mp-analytics-prod_*`): перенесите данные до первого запуска, иначе будет
> создана пустая БД (например, `pg_dump` старого стека и
> `scripts/restore-db.sh` после старта нового postgres).

Первый пользователь allowlist добавляется CLI-режимом (публичного API/UI
управления allowlist в v1 нет; команда идемпотентна и пишет аудит).
Для защиты от занятия username чужим Telegram-аккаунтом до первого входа
рекомендуется заранее привязать Telegram user ID (`--bind-user`): оператор
узнаёт ID у пользователя и выполняет привязку до выдачи ссылки на Mini App.
Аргументы после имени сервиса заменяют CMD сервиса, а `ENTRYPOINT` остаётся,
поэтому фактически выполняется `dotnet MpAnalytics.Api.dll --bind-user ...`:

```bash
docker compose -f deploy/compose.prod.yaml \
  --env-file deploy/env/production.env \
  run --rm --no-deps migrate --bind-user <telegram_username> <telegram_user_id>
# Если ID пока неизвестен и допустима первичная привязка при входе:
#   run --rm --no-deps migrate --allow-user <telegram_username>
```

Первый вход пользователя создаёт его личное рабочее пространство с ролью
Owner. Другие пользователи allowlist не получают доступ к этому
пространству автоматически: Owner добавляет их в разделе «Настройки →
Рабочее пространство» с ролью Viewer, Editor, Admin или Owner (передача
владения — отдельным действием). Если база обновляется с версии до
workspace-модели, сначала выполните миграцию из раздела 5, не запуская
API-воркеры.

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
токены WB/Ozon вводятся в разделе «Настройки» (только Owner/Admin) и
шифруются at rest конвертной схемой: отдельный DEK кабинета и KEK из
`TOKEN_ENCRYPTION_KEY` / `Security:KeyEncryptionKeys`. Команда `/workspace`
в боте выбирает рабочее пространство, если у пользователя их несколько.

## 5. Рабочие пространства, секреты, JWT и миграция v1

### 5.1. Кольца ключей и ротация

По умолчанию `JWT_SIGNING_KEY` и `TOKEN_ENCRYPTION_KEY` работают как
одиночные ключи с key id `primary`. Для ротации без простоя и без
разлогина используйте override-файл compose (в git не коммитьте; значения
берите из `deploy/env/production.env` или защищённых переменных):

```yaml
# /opt/mp-analytics/deploy/compose.prod.override.yaml, chmod 600
services:
  api:
    environment:
      Jwt__ActiveKeyId: k2026b
      Jwt__SigningKeys__k2026a: ${JWT_SIGNING_KEY_A:?set JWT_SIGNING_KEY_A}
      Jwt__SigningKeys__k2026b: ${JWT_SIGNING_KEY_B:?set JWT_SIGNING_KEY_B}
      Security__ActiveKeyId: kek2026b
      Security__KeyEncryptionKeys__kek2026a: ${KEK_A:?set KEK_A}
      Security__KeyEncryptionKeys__kek2026b: ${KEK_B:?set KEK_B}
  migrate:
    environment:
      Jwt__ActiveKeyId: k2026b
      Jwt__SigningKeys__k2026a: ${JWT_SIGNING_KEY_A:?set JWT_SIGNING_KEY_A}
      Jwt__SigningKeys__k2026b: ${JWT_SIGNING_KEY_B:?set JWT_SIGNING_KEY_B}
      Security__ActiveKeyId: kek2026b
      Security__KeyEncryptionKeys__kek2026a: ${KEK_A:?set KEK_A}
      Security__KeyEncryptionKeys__kek2026b: ${KEK_B:?set KEK_B}
```

```bash
export COMPOSE="docker compose -f deploy/compose.prod.yaml -f deploy/compose.prod.override.yaml --env-file deploy/env/production.env"
```

При наличии `Jwt:SigningKeys` одиночный `Jwt:SigningKey` игнорируется, а
при наличии `Security:KeyEncryptionKeys` — `Security:TokenEncryptionKey`.
Все ключи кольца должны быть валидны; production-заглушки отклоняются при
старте.

**Ротация ключей подписи JWT:**

1. Сгенерируйте новый ключ (`openssl rand -base64 48`) и добавьте его в
   кольцо рядом со старым, переключив `Jwt__ActiveKeyId` на новый key id.
2. Примените конфигурацию: `$COMPOSE up -d --wait`. Старые токены
   продолжают проверяться по старому `kid`, новые подписываются новым.
3. Выждите не меньше 30 минут (максимальный срок жизни JWT 30 минут плюс
   clock skew; при `JWT_LIFETIME=00:15:00` достаточно 30 минут).
4. Удалите старый ключ из кольца и снова выполните `$COMPOSE up -d --wait`.
   Токены со старым `kid` после этого получают `401`, клиент Mini App
   переавторизуется через `initData` незаметно для пользователя.

**Ротация KEK (без смены токенов WB/Ozon):**

1. Сгенерируйте новый ключ (`openssl rand -base64 32`) и добавьте его в
   `Security__KeyEncryptionKeys` рядом со старым, переключив
   `Security__ActiveKeyId`; примените `$COMPOSE up -d --wait`.
2. Перепакуйте DEK активным ключом (идемпотентно и возобновляемо):
   `$COMPOSE run --rm --no-deps migrate --secrets-rewrap`. В логе
   `rewrapped` — число обновлённых кабинетов, `failed` должен быть `0`.
3. Проверьте статус: `$COMPOSE run --rm --no-deps migrate --secrets-status`.
   Ожидается `activeKey` = новый id, `legacy=0`, `unreadable=0`. Повторный
   `--secrets-rewrap` должен показать `rewrapped=0` и
   `alreadyCurrent=<все кабинеты>`.
4. Только после этого удалите старый KEK из кольца и примените конфигурацию.
   Пока идёт ротация, старый ключ должен оставаться доступен для чтения.

**Компрометация KEK или DEK.** Компрометация KEK требует немедленной
ротации (шаги выше), а также замены ключей WB/Ozon у маркетплейсов.
`--secrets-rewrap` перепаковывает только DEK и не меняет ciphertext;
чтобы перевыпустить DEK и ciphertext с новым nonce, Owner/Admin должен
заново сохранить ключи WB/Ozon в «Настройках → Подключения» (каждое
сохранение создаёт новый DEK) либо удалить и подключить кабинет заново.

**Потеря KEK.** Без ключа соответствующие кабинеты не расшифровать:
`--secrets-status` покажет `unreadable > 0`. Восстановите старый ключ с
тем же key id из защищённой офлайн-копии и добавьте его в кольцо. Если
ключ утрачен безвозвратно, восстановление ciphertext невозможно —
Owner/Admin должен заново ввести токены WB/Ozon в настройках под активным
ключом (кабинеты без валидных credentials не синхронизируются). Не
удаляйте KEK из кольца, пока `secrets-status` не подтвердил отсутствие
зависимых кабинетов.

### 5.2. Миграция существующих данных v1 в рабочее пространство «Основное»

Миграция выполняется в согласованном окне, пока API и его воркеры
остановлены. Все команды идемпотентны; при сбое устраните причину и
запустите команду повторно.

1. Остановите сервисы, работающие с БД, кроме PostgreSQL (воркеры
   синхронизации, отчётов, алертов и бот живут внутри `api`):

   ```bash
   $COMPOSE stop api web caddy
   ```

2. Снимите свежий бэкап БД (`./scripts/backup-db.sh`) и убедитесь, что
   сохранены все KEK и ключи подписи JWT. Для отката после записи новых
   данных потребуется именно этот дамп.
3. Убедитесь, что будущий Owner (и перечисленные участники) существуют в
   `allowed_users` и активны; при необходимости добавьте/привяжите их
   командами `--allow-user`/`--bind-user` (раздел 3). Если в базе есть
   legacy-данные, владелец должен быть задан явно; без него миграция
   завершится ошибкой. Дополнительные пользователи allowlist доступ не
   получают автоматически.
4. Задайте параметры миграции в `deploy/env/production.env`:
   `LEGACY_WORKSPACE_OWNER=<username>` и при необходимости
   `LEGACY_CLEAR_UNBOUND_ALERT_CHATS=true`. Дополнительных участников
   перечислите в override-файле compose (например,
   `Workspaces__LegacyMigration__Members__0__Username` и
   `Workspaces__LegacyMigration__Members__0__Role=Admin`, далее `__1__`
   и т. д. в блоках `api` и `migrate`); Owner в списке `Members`
   запрещён.
5. Примените схему БД:
   `$COMPOSE run --rm --no-deps migrate --migrate`.
6. Зафиксируйте исходное состояние секретов:
   `$COMPOSE run --rm --no-deps migrate --secrets-status` (legacy-кабинеты
   должны быть видны как `legacy`).
7. Выполните миграцию пространства:
   `$COMPOSE run --rm --no-deps migrate --migrate-legacy-workspace`.
   Команда создаёт/назначает участников «Основного», проверяет
   `alert_rules.chat_id`, переносит неистёкшие объекты отчётов из
   `reports/...` в `workspaces/{legacyId}/reports/...` с проверкой размера
   и обновляет `object_key` только после успешного копирования, удаляет
   истёкшие отчёты и обнуляет их ключ, помечает отчёты с отсутствующим
   исходным объектом как `failed` и пишет аудит.
   - Если команда остановилась на непривязанных `chat_id`, добавьте
     владельцев этих чатов в участники (активный `allowed_users` с
     Telegram ID) либо явно разрешите очистку
     `LEGACY_CLEAR_UNBOUND_ALERT_CHATS=true` — тогда `chat_id` будут
     очищены (останутся получатели по умолчанию — активные участники) с
     предупреждением в аудите. Затем повторите команду.
   - Если в логе есть `Legacy report objects failed migration` со списком
     `reportIds`, исходные объекты отсутствуют в S3: записи помечены
     `failed` и требуют повторного формирования пользователем.
8. Перешифруйте оставшиеся legacy-секреты в v2:
   `$COMPOSE run --rm --no-deps migrate --secrets-migrate`; в логе
   `failed` должен быть `0`.
9. Проверьте `$COMPOSE run --rm --no-deps migrate --secrets-status`:
   `legacy=0`, `unreadable=0`. Поднимите стек `$COMPOSE up -d --wait` и
   проверьте `/health`, вход в Mini App и `/api/v1/audit`.
10. После миграции все объекты отчётов имеют workspace-префикс; старые
    правила lifecycle для `reports/` больше не нужны. Клиенты без
    `X-Workspace-Id` получают `400 workspace_required` и должны быть
    обновлены вместе с backend.

**Откат.** После применения миграции `AddAccountCredentials` старая
колонка `accounts.encrypted_credentials` удаляется, а после появления
данных v2 downgrade не поддерживается: откатывайтесь только восстановлением
дампа БД, снятого до миграции (`scripts/restore-db.sh`), с прежними KEK и
ключом подписи. Секреты, перешифрованные в v2, без KEK не восстановить даже
из дампа.

### 5.3. Удаление рабочего пространства

Удалить пространство может только Owner через
`DELETE /api/v1/workspaces/{id}` (в Mini App — «Настройки → Рабочее
пространство» с вводом точного названия). Запрос сразу выставляет
`workspaces.deleted_at` и возвращает `202 Accepted`: доступ к пространству
и его данным прекращается немедленно. Фоновая Quartz-задача
`workspace-deletion` раз в минуту удаляет S3-префикс
`workspaces/{workspaceId}/`, затем в транзакции каскадно удаляет строку
пространства и его данные; записи аудита сохраняются (nullable-снимок
`workspace_id`/`workspace_name` без FK).

Если S3 недоступен, задача логирует ошибку и повторяет попытку на
следующем запуске; пространство остаётся недоступным и не открывается
повторно. Для аудита удалённых пространств можно проверить ожидающие
строки:

```bash
$COMPOSE exec -T postgres sh -c \
  'psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -c "SELECT id, name, deleted_at FROM workspaces WHERE deleted_at IS NOT NULL;"'
```

После удаления отозванные presigned-ссылки на отчёты могут оставаться
доступными не дольше своего TTL (максимум 5 минут). Восстановление
удалённого пространства возможно только из резервной копии.

## 6. Бэкапы и проверенное восстановление (NFR-6)

Скрипты работают через Docker Compose и умеют dev-, и prod-стек:

- `scripts/backup-db.sh` — проверка свободного места в `BACKUP_DIR`,
  `pg_dump --format=custom --no-owner --no-privileges`, проверка
  `pg_restore --list`, SHA-256 считается по временному файлу до
  переименования (дамп не появляется без `.sha256`), права 600, retention
  `RETENTION_DAYS=14` дней;
- `scripts/restore-db.sh <dump> --yes [--force]` — проверка checksum,
  проверка свободного места под safety-дамп, safety-дамп текущей БД в
  `BACKUP_DIR` с checksum, отказ при запущенных `api`/`web` (кроме явного
  `--force`) и атомарное восстановление в целевую БД
  (`--clean --if-exists --single-transaction --exit-on-error`);
- `scripts/verify-backup.sh [dump]` — автоматическая очистка осиротевших
  временных БД проверки старше 6 часов, проверка свободного места в томе
  PostgreSQL, восстановление последнего штатного (или указанного) дампа во
  временную БД, проверка истории EF-миграций и ключевых таблиц, удаление
  временной БД.

Дамп БД содержит только ciphertext ключей WB/Ozon и wrapped DEK. Для
восстановления секретов нужны те же KEK (кольцо
`TOKEN_ENCRYPTION_KEY`/`Security:KeyEncryptionKeys`) и ключи подписи JWT;
храните их резервную копию отдельно от дампов БД и от сервера. После
восстановления дампа перед запуском API проверьте
`$COMPOSE run --rm --no-deps migrate --secrets-status`: `unreadable`
должен быть `0`. Дампы, снятые до миграции `AddAccountCredentials`,
содержат legacy v1 и требуют исходный `TOKEN_ENCRYPTION_KEY` для
последующей команды `--secrets-migrate`.

Переменные для prod-стека:

```bash
export COMPOSE_FILE=deploy/compose.prod.yaml
export COMPOSE_ENV_FILE=deploy/env/production.env
export BACKUP_DIR=/var/backups/mp-analytics
export RETENTION_DAYS=14
```

Первый ручной прогон (после деплоя; каталоги принадлежат пользователю
деплоя, скрипты запускаются без `sudo`):

```bash
cd /opt/mp-analytics
sudo install -d -m 700 -o "$USER" -g "$(id -gn)" /var/backups/mp-analytics
./scripts/backup-db.sh
./scripts/verify-backup.sh
```

Если пользователь не в группе `docker` и вы запускаете вызовы через `sudo`,
не полагайтесь на `sudo -E` (env_reset может удалить `COMPOSE_FILE` и
`BACKUP_DIR`) — передавайте переменные явно аргументами `sudo`:

```bash
sudo COMPOSE_FILE=deploy/compose.prod.yaml \
  COMPOSE_ENV_FILE=deploy/env/production.env \
  BACKUP_DIR=/var/backups/mp-analytics \
  RETENTION_DAYS=14 ./scripts/backup-db.sh
```

Cron пользователя деплоя (`crontab -e`, без `sudo`), время — локальное время
сервера; выберите окно после ночной синхронизации и до рабочего дня:

```bash
sudo install -d -m 750 -o "$USER" -g "$(id -gn)" /var/log/mp-analytics
```

```cron
MAILTO=ops@example.ru
15 4 * * * cd /opt/mp-analytics && COMPOSE_FILE=deploy/compose.prod.yaml COMPOSE_ENV_FILE=deploy/env/production.env BACKUP_DIR=/var/backups/mp-analytics RETENTION_DAYS=14 ./scripts/backup-db.sh >> /var/log/mp-analytics/backup.log 2>&1
30 4 * * 0 cd /opt/mp-analytics && COMPOSE_FILE=deploy/compose.prod.yaml COMPOSE_ENV_FILE=deploy/env/production.env BACKUP_DIR=/var/backups/mp-analytics ./scripts/verify-backup.sh >> /var/log/mp-analytics/verify.log 2>&1
```

Скрипты возвращают ненулевой код при любой ошибке, поэтому cron отправит
письмо на `MAILTO`; настройте доставку почты или внешний dead-man's-switch
(healthchecks.io, systemd timer с `OnFailure=`, webhook мониторинга) — иначе
провал ночного бэкапа останется только в логе. Ротация логов cron:

```bash
sudo tee /etc/logrotate.d/mp-analytics >/dev/null <<EOF
/var/log/mp-analytics/*.log {
    weekly
    rotate 12
    compress
    delaycompress
    missingok
    notifempty
    create 0640 $USER $(id -gn)
}
EOF
sudo logrotate -d /etc/logrotate.d/mp-analytics  # проверка конфигурации
```

### Offsite-копия

Без offsite-копии потеря VM теряет и бэкапы. Копируйте дампы и `.sha256` в
отдельное хранилище (rclone/объектное хранилище, другой аккаунт, отдельные
ключи; желательно версионирование или immutable retention). Пример cron
пользователя деплоя:

```cron
45 4 * * * rclone copy /var/backups/mp-analytics remote:mp-analytics-backups --include 'mp_analytics_*.dump*' --immutable >> /var/log/mp-analytics/offsite.log 2>&1
```

Раз в месяц проверяйте восстановление именно из offsite-копии: скачайте дамп
и `.sha256` во временный каталог и запустите
`./scripts/verify-backup.sh /path/to/mp_analytics_<UTC>.dump`. Offsite-копия не
должна находиться на том же диске/хосте, а ключи копирования не должны
позволять удалить историю.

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
# 3. Явно применить миграции текущей версии к восстановленной БД
#    (one-shot migrate идемпотентен) и поднять стек.
docker compose -f "$COMPOSE_FILE" --env-file "$COMPOSE_ENV_FILE" run --rm --no-deps migrate
docker compose -f "$COMPOSE_FILE" --env-file "$COMPOSE_ENV_FILE" up -d --wait
# 4. Убедиться, что migrate завершился 0, а api/web healthy; проверить health,
#    вход в Mini App и последние записи /api/v1/audit.
docker compose -f "$COMPOSE_FILE" --env-file "$COMPOSE_ENV_FILE" ps -a
curl -fsS "https://<DOMAIN>/health"
```

Не восстанавливайте дамп поверх работающего API: активные соединения могут
держать блокировки, а кэши/воркеры — устаревшее состояние. Если проверка
checksum завершилась ошибкой, файл повреждён — используйте другой дамп или
offsite-копию.

## 7. Обновление и откат

Обновление:

```bash
cd /opt/mp-analytics
git fetch --tags && git checkout <tag-or-commit>
# При необходимости обновите deploy/env/production.env.
docker compose -f deploy/compose.prod.yaml \
  --env-file deploy/env/production.env up -d --build --wait
```

`migrate` выполнится до старта нового API; после `up -d --wait` проверьте
`docker compose ... ps -a` (`migrate` — `Exited (0)`). Для трассировки
обновляйте `APP_VERSION` в env.

При обновлении с версии до multi-user workspaces (ADR 0020) не запускайте
API до выполнения процедуры из раздела 5.2: остановите воркеры, снимите
бэкап, примените схему, выполните `--migrate-legacy-workspace`,
`--secrets-migrate` и только затем поднимайте стек. В
`deploy/env/production.env` замените устаревший параметр
`DownloadUrlTtlHours` на `REPORT_DOWNLOAD_URL_TTL_MINUTES` (1–5 минут) и
при необходимости задайте `REPORT_BOT_MAX_FILE_BYTES` (не больше 50 МБ).
Для ротации ключей подписи и KEK используйте override-файл из раздела 5.1.

Откат:

1. Верните предыдущий тег/коммит в git.
2. Если схема БД изменилась несовместимо — восстановите дамп, снятый перед
   обновлением (`restore-db.sh`), затем выполните
   `run --rm --no-deps migrate` и поднимите предыдущую версию.
3. Если миграция совместима — достаточно `up -d --build --wait` на
   предыдущем теге; `migrate` увидит применённые миграции и завершится 0.
   После записи секретов v2 downgrade до версии без workspace-модели не
   поддерживается: используйте только восстановление дампа с прежними KEK.

Перед обновлением рекомендуется ручной бэкап: `./scripts/backup-db.sh`.

## 8. Наблюдаемость и эксплуатация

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
- Журнал аудита: `GET /api/v1/audit?limit=200` с JWT пользователя и
  заголовком `X-Workspace-Id`; возвращаются только события выбранного
  рабочего пространства, глобальные `auth.*`/`admin.*` записи в него не
  входят. В БД — таблица `audit_log`; аудит переживает удаление
  пространства. Retention аудита не ограничен (v1).
- Состояние ключей и секретов проверяется командой
  `$COMPOSE run --rm --no-deps migrate --secrets-status` (`legacy=0`,
  `unreadable=0`). Фоновая задача `workspace-deletion` раз в минуту
  очищает удалённые пространства; при ошибках S3 следите за логами API
  (события `WorkspaceDeletionJob`) — задача повторяется автоматически.
- Сбои синхронизации и алерты видны в `/api/v1/sync/status` и журнале
  алертов; при необходимости настройте внешний мониторинг на `/health` и
  лог-агрегатор (journald/Docker json-file с ротацией 5×10 МБ задана в
  compose).
- Лимиты Docker-логов уже заданы (`max-size=10m`, `max-file=5`).

## 9. Нагрузочная и security-проверка

Локально/на стенде после `./scripts/seed-demo.sh`:

```bash
./scripts/load-check.py --api-url http://localhost:5080 --iterations 20
./scripts/check-security-headers.sh http://localhost:4200
```

`load-check.py` автоматически выбирает первое доступное рабочее
пространство из `/api/v1/me` и передаёт `X-Workspace-Id`; для проверки
другого пространства укажите `--workspace <uuid>`.

`load-check.py` проверяет p95 `/dashboard/summary` ≤ 5 с, остальных
дашбордов ≤ 3 с при concurrency 3 (квантиль — линейная интерполяция; при
`--iterations < 20` скрипт предупреждает, что оценка p95 приблизительная),
а также e2e XLSX-отчёт и AI-ответ ≤ 30 с. В CI используется
`--iterations 20`.

На Production-стенде используйте JWT Telegram вместо dev-auth:

```bash
cd /opt/mp-analytics
read -rsp 'JWT Telegram: ' TOKEN; echo
./scripts/load-check.py --api-url "https://<DOMAIN>" --token "$TOKEN" --iterations 20
unset TOKEN
```

JWT получается входом через Mini App (`POST /api/v1/auth/telegram` с
валидным `initData`, поле `accessToken`); не сохраняйте его в историю
shell/логи. С `--token` скрипт работает в Live-режиме и считает
`fallback=true` в AI-ответе ошибкой (проверьте `AI_MODE`/`AI_API_KEY`); если
ИИ намеренно отключён (`AI_ENABLED=false`), добавьте `--skip-ai` (или
`--allow-ai-fallback`). Для Production также допустим staging-прогон с
реальными данными (см. `docs/acceptance.md`).

Security-чек-лист перед публичным запуском:

- [ ] `deploy/env/production.env` имеет права 600, не в git; все
      `CHANGE_ME*` заменены; ключи сгенерированы `openssl`; копии KEK и
      ключей подписи JWT сохранены в защищённом офлайн-хранилище.
- [ ] Наружу опубликованы только 80/443 Caddy; PostgreSQL/API/web недоступны
      с хоста (нет `ports`); SSH ограничен; в production compose у сервисов
      включён `no-new-privileges`, а `AllowedHosts` API ограничен доменом.
- [ ] TLS-сертификат выпущен, HTTP редиректит на HTTPS, HSTS присутствует.
- [ ] `curl -fsSI https://<DOMAIN>/` содержит CSP с `script-src 'self'
      https://telegram.org` и `frame-ancestors` для `web.telegram.org` /
      `*.telegram.org`, а также `X-Content-Type-Options` и
      `Permissions-Policy`.
- [ ] Webhook зарегистрирован с `secret_token`, `getWebhookInfo` показывает
      HTTPS URL; бот отвечает только пользователям allowlist.
- [ ] `--bind-user` (предпочтительно) или `--allow-user` добавлен только
      нужный Telegram username; проверьте `allowed_users` и Telegram ID.
- [ ] Для обновления с v1 выполнен раздел 5.2: legacy Owner задан явно,
      `--migrate-legacy-workspace` завершён без непривязанных `chat_id`,
      `--secrets-status` показывает `legacy=0` и `unreadable=0`, старые
      S3-отчёты перенесены под `workspaces/`.
- [ ] `/openapi/` и `/api/v1/auth/dev` недоступны в Production (404).
- [ ] Проверены роли и изоляция рабочих пространств: пользователь без
      членства получает `404`/`403` при чужом `X-Workspace-Id`, Viewer не
      может менять подключения/синхронизацию/алерты, последний Owner
      защищён, `/api/v1/auth/logout-all` отзывает прежние JWT.
- [ ] Бэкап выполнен, `verify-backup.sh` прошёл, cron и offsite-копирование
      настроены; проведено пробное восстановление с проверкой
      `--secrets-status`.
- [ ] В `/api/v1/audit` видны арендаторские изменения настроек; глобальные
      `auth.*`/`admin.*` события не раскрываются в пространстве; токены
      WB/Ozon не отображаются в API и логах.
- [ ] `REPORT_DOWNLOAD_URL_TTL_MINUTES` в диапазоне 1–5,
      `REPORT_BOT_MAX_FILE_BYTES` ≤ 50 МБ, `JWT_LIFETIME` в диапазоне
      5–30 минут; бот для больших отчётов выдаёт ссылку с `/report <id>`.
- [ ] Зависимости проверены (`dotnet list ... --vulnerable`, `npm audit`),
      Dependabot и CodeQL включены в GitHub.
- [ ] Реальные токены WB/Ozon и DeepSeek проверены на тестовом кабинете;
      реальный Telegram iOS/Android/Desktop проверен вручную (в v1 это
      остаётся обязательным шагом приёмки, см. `docs/acceptance.md`).

## 10. Известные ограничения production-стека

- Один инстанс API/web/Caddy и один PostgreSQL; горизонтального
  масштабирования и HA нет (NFR-3 — 99% в рабочее время на одной VM).
- Фоновые очереди отчётов/бот-апдейтов и Quartz job store — in-memory на
  инстанс; при рестарте зависшие задачи помечаются `failed`.
- S3-бакет и lifecycle `workspaces/` создаются оператором; API проверяет
  доступность S3 при работе, но не создаёт бакет в Production.
- Удаление рабочего пространства выполняется фоновой задачей с интервалом
  в минуту; при недоступности S3 очистка и удаление БД повторяются, а
  пространство остаётся недоступным (без повторного открытия).
- Потеря KEK без резервной копии означает безвозвратную потерю
  зашифрованных токенов WB/Ozon; presigned-ссылки на отчёты являются
  bearer-URL и после отзыва доступа остаются действительными до TTL
  (максимум 5 минут).
- Аудит-журнал без UI и retention; allowlist управляется CLI-командой.
- Caddy получает сертификат только при доступном публичном DNS; для
  закрытого контура потребуется внутренний ACME/self-signed (вне v1).

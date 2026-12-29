#!/usr/bin/env bash
set -euo pipefail

CALLER_DIR="$PWD"
# shellcheck source=scripts/lib/backup-common.sh
source "$(cd "$(dirname "$0")" && pwd)/lib/backup-common.sh"
cd "$ROOT_DIR"

if [[ $# -gt 1 ]]; then
  echo "Использование: $0 [backup-file.dump]" >&2
  exit 2
fi

if [[ $# -eq 1 ]]; then
  backup_file="$(resolve_caller_path "$1")"
else
  if [[ ! -d "$BACKUP_DIR" ]]; then
    echo "Каталог бэкапов не найден: ${BACKUP_DIR}" >&2
    exit 1
  fi
  # Только дампы штатного backup-db.sh (mp_analytics_<UTC>.dump); safety-дампы
  # pre_restore не должны выбираться как «последний бэкап».
  backup_file="$(find "$BACKUP_DIR" -maxdepth 1 -type f -name 'mp_analytics_[0-9]*.dump' -print \
    | sort \
    | tail -n 1)"
fi
if [[ -z "$backup_file" || ! -f "$backup_file" || ! -s "$backup_file" ]]; then
  echo "Дамп для проверки не найден в ${BACKUP_DIR}." >&2
  exit 1
fi

build_compose_cmd
ensure_postgres_running

# Осиротевшие временные БД от прерванных (SIGKILL/OOM) проверок старше 6 часов
# удаляются автоматически; свежие не трогаем, чтобы не мешать параллельному
# verify-backup.sh.
cleanup_stale_temp_dbs() {
  local stale_dbs stale_db
  stale_dbs="$("${COMPOSE_CMD[@]}" exec -T postgres sh -c \
    'psql -At -v ON_ERROR_STOP=1 -U "$POSTGRES_USER" -d "$POSTGRES_DB"' <<'SQL'
SELECT datname
FROM pg_database
WHERE datname ~ '^mp_analytics_verify_[0-9]{14}_[0-9]+$'
  AND substring(datname FROM '^mp_analytics_verify_([0-9]{14})_[0-9]+$')
      < to_char((now() AT TIME ZONE 'UTC') - interval '6 hours', 'YYYYMMDDHH24MISS');
SQL
)"
  while IFS= read -r stale_db; do
    [[ -n "$stale_db" ]] || continue
    if "${COMPOSE_CMD[@]}" exec -T postgres sh -c \
      'dropdb --if-exists --force -U "$POSTGRES_USER" "$1"' -- "$stale_db" >/dev/null 2>&1; then
      echo "Удалена осиротевшая временная БД: ${stale_db}"
    else
      echo "Предупреждение: не удалось удалить осиротевшую временную БД ${stale_db}." >&2
    fi
  done <<<"$stale_dbs"
}

cleanup_stale_temp_dbs

if ! verify_backup_checksum "$backup_file"; then
  exit 1
fi
if ! check_archive_readable "$backup_file"; then
  echo "Дамп не читается pg_restore: ${backup_file}" >&2
  exit 1
fi

backup_size_bytes="$(wc -c < "$backup_file" | tr -d '[:space:]')"
if ! current_db_size_bytes="$(postgres_database_size_bytes)" || ! [[ "$current_db_size_bytes" =~ ^[0-9]+$ ]]; then
  echo "Не удалось определить размер текущей БД для проверки свободного места." >&2
  exit 1
fi
# Оценка размера восстановленной копии: не меньше текущей БД и не меньше
# 4x размера сжатого дампа; требуем двукратный запас + 128 МиБ.
estimated_restore_bytes=$(( current_db_size_bytes > backup_size_bytes * 4 ? current_db_size_bytes : backup_size_bytes * 4 ))
required_kb=$(( (estimated_restore_bytes * 2) / 1024 + 131072 ))
require_postgres_free_space "$required_kb" "восстановления дампа во временную БД"

safe_stamp="$(date -u +%Y%m%d%H%M%S)"
temp_db="mp_analytics_verify_${safe_stamp}_$$"
temp_db_created=0

cleanup() {
  if [[ "$temp_db_created" -eq 1 ]]; then
    "${COMPOSE_CMD[@]}" exec -T postgres sh -c \
      'dropdb --if-exists --force -U "$POSTGRES_USER" "$1"' -- "$temp_db" >/dev/null 2>&1 || true
  fi
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM

echo "Проверка восстановления ${backup_file} во временную БД ${temp_db}..."
"${COMPOSE_CMD[@]}" exec -T postgres sh -c \
  'createdb -U "$POSTGRES_USER" "$1"' -- "$temp_db"
temp_db_created=1

"${COMPOSE_CMD[@]}" exec -T postgres sh -c \
  'pg_restore --no-owner --no-privileges --exit-on-error -U "$POSTGRES_USER" -d "$1"' \
  -- "$temp_db" < "$backup_file"

query_temp_db() {
  "${COMPOSE_CMD[@]}" exec -T postgres sh -c \
    'psql -At -v ON_ERROR_STOP=1 -U "$POSTGRES_USER" -d "$1" -c "$2"' \
    -- "$temp_db" "$1" | tr -d '[:space:]'
}

migrations="$(query_temp_db "SELECT count(*) FROM \"__EFMigrationsHistory\"")"
tables="$(query_temp_db "SELECT count(*) FROM information_schema.tables WHERE table_schema = 'public' AND table_type = 'BASE TABLE'")"
required="$(query_temp_db "SELECT to_regclass('public.allowed_users') IS NOT NULL AND to_regclass('public.workspaces') IS NOT NULL AND to_regclass('public.workspace_members') IS NOT NULL AND to_regclass('public.account_credentials') IS NOT NULL AND to_regclass('public.accounts') IS NOT NULL AND to_regclass('public.products') IS NOT NULL AND to_regclass('public.sync_runs') IS NOT NULL AND to_regclass('public.report_jobs') IS NOT NULL AND to_regclass('public.cost_history') IS NOT NULL AND to_regclass('public.audit_log') IS NOT NULL")"
allowed_users="$(query_temp_db "SELECT count(*) FROM allowed_users")"
sync_runs="$(query_temp_db "SELECT count(*) FROM sync_runs")"

if ! [[ "$migrations" =~ ^[0-9]+$ ]] || [[ "$migrations" -lt 1 ]]; then
  echo "Проверка не пройдена: в дампе нет применённых EF-миграций." >&2
  exit 1
fi
if [[ "$required" != "t" ]]; then
  echo "Проверка не пройдена: отсутствуют ключевые таблицы." >&2
  exit 1
fi

echo "Проверка бэкапа успешна."
echo "Миграций: ${migrations}, таблиц: ${tables}, allowed_users: ${allowed_users}, sync_runs: ${sync_runs}"

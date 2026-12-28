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
  backup_file="$(find "$BACKUP_DIR" -maxdepth 1 -type f -name 'mp_analytics_*.dump' -print \
    | sort \
    | tail -n 1)"
fi
if [[ -z "$backup_file" || ! -f "$backup_file" || ! -s "$backup_file" ]]; then
  echo "Дамп для проверки не найден в ${BACKUP_DIR}." >&2
  exit 1
fi

build_compose_cmd
ensure_postgres_running

verify_backup_checksum "$backup_file"
if ! check_archive_readable "$backup_file"; then
  echo "Дамп не читается pg_restore: ${backup_file}" >&2
  exit 1
fi

safe_stamp="$(date -u +%Y%m%d%H%M%S)"
temp_db="mp_analytics_verify_${safe_stamp}_$$"
temp_db_created=0

cleanup() {
  if [[ "$temp_db_created" -eq 1 ]]; then
    "${COMPOSE_CMD[@]}" exec -T postgres sh -c \
      'dropdb --if-exists -U "$POSTGRES_USER" --force "$1"' -- "$temp_db" >/dev/null 2>&1 || true
  fi
}
trap cleanup EXIT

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
required="$(query_temp_db "SELECT to_regclass('public.allowed_users') IS NOT NULL AND to_regclass('public.accounts') IS NOT NULL AND to_regclass('public.products') IS NOT NULL AND to_regclass('public.sync_runs') IS NOT NULL AND to_regclass('public.report_jobs') IS NOT NULL AND to_regclass('public.cost_history') IS NOT NULL AND to_regclass('public.audit_log') IS NOT NULL")"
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

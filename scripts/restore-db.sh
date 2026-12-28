#!/usr/bin/env bash
set -euo pipefail

usage() {
  echo "Использование: $0 <backup-file.dump> --yes" >&2
  echo "Восстановление перезаписывает объекты в целевой БД. Перед запуском остановите api/web." >&2
}

if [[ $# -ne 2 || "$2" != "--yes" ]]; then
  usage
  exit 2
fi

CALLER_DIR="$PWD"
# shellcheck source=scripts/lib/backup-common.sh
source "$(cd "$(dirname "$0")" && pwd)/lib/backup-common.sh"
cd "$ROOT_DIR"

backup_file="$(resolve_caller_path "$1")"
if [[ ! -f "$backup_file" || ! -s "$backup_file" ]]; then
  echo "Файл бэкапа не найден или пуст: ${backup_file}" >&2
  exit 1
fi

build_compose_cmd
ensure_postgres_running

verify_backup_checksum "$backup_file"
if ! check_archive_readable "$backup_file"; then
  echo "Дамп не читается pg_restore: ${backup_file}" >&2
  exit 1
fi

if [[ -n "$("${COMPOSE_CMD[@]}" ps --status running --quiet api 2>/dev/null)" ]]; then
  echo "Внимание: api запущен. Для восстановления рекомендуется остановить api и web." >&2
fi

echo "Восстановление ${backup_file} в PostgreSQL (${COMPOSE_FILE})..."
"${COMPOSE_CMD[@]}" exec -T postgres sh -c \
  'pg_restore --clean --if-exists --no-owner --no-privileges --exit-on-error -U "$POSTGRES_USER" -d "$POSTGRES_DB"' \
  < "$backup_file"

echo "Восстановление завершено. Запустите API/web и проверьте /health и /api/v1/audit."

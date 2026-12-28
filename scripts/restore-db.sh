#!/usr/bin/env bash
set -euo pipefail

usage() {
  echo "Использование: $0 <backup-file.dump> --yes [--force]" >&2
  echo "Восстановление перезаписывает объекты в целевой БД. Перед запуском остановите api/web." >&2
  echo "Флаг --force разрешает восстановление поверх запущенных сервисов." >&2
}

if [[ $# -lt 2 || $# -gt 3 || "$2" != "--yes" ]]; then
  usage
  exit 2
fi

force=0
if [[ $# -eq 3 ]]; then
  if [[ "$3" != "--force" ]]; then
    usage
    exit 2
  fi
  force=1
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

if ! verify_backup_checksum "$backup_file"; then
  exit 1
fi
if ! check_archive_readable "$backup_file"; then
  echo "Дамп не читается pg_restore: ${backup_file}" >&2
  exit 1
fi

running_services=()
for service in api web; do
  if [[ -n "$("${COMPOSE_CMD[@]}" ps --status running --quiet "$service" 2>/dev/null)" ]]; then
    running_services+=("$service")
  fi
done
if [[ ${#running_services[@]} -gt 0 ]]; then
  if [[ "$force" -ne 1 ]]; then
    echo "Сервисы ${running_services[*]} запущены. Остановите api и web перед восстановлением или используйте --force." >&2
    exit 1
  fi
  echo "Внимание: восстановление выполняется при запущенных сервисах (${running_services[*]}) по --force." >&2
fi

umask 077
mkdir -p "$BACKUP_DIR"
chmod 700 "$BACKUP_DIR" 2>/dev/null || true

if ! db_size_bytes="$(postgres_database_size_bytes)" || ! [[ "$db_size_bytes" =~ ^[0-9]+$ ]]; then
  echo "Не удалось определить размер БД для проверки свободного места под safety-дамп." >&2
  exit 1
fi
require_local_free_space "$BACKUP_DIR" "$(( db_size_bytes / 1024 + 65536 ))" "safety-дампа"

safety_stamp="$(date -u +%Y%m%dT%H%M%SZ)"
safety_name="mp_analytics_pre_restore_${safety_stamp}_$$.dump"
safety_file="${BACKUP_DIR}/${safety_name}"
safety_tmp="${BACKUP_DIR}/.${safety_name}.tmp"
safety_checksum="${safety_file}.sha256"
safety_checksum_tmp="${safety_checksum}.tmp"

cleanup_safety_tmp() {
  rm -f "$safety_tmp" "$safety_checksum_tmp"
}
trap cleanup_safety_tmp EXIT
trap 'exit 130' INT
trap 'exit 143' TERM

echo "Создание safety-дампа перед восстановлением (${COMPOSE_FILE})..."
if ! "${COMPOSE_CMD[@]}" exec -T postgres sh -c \
  'pg_dump -U "$POSTGRES_USER" -d "$POSTGRES_DB" --format=custom --no-owner --no-privileges' \
  > "$safety_tmp"; then
  echo "Не удалось создать safety-дамп. Восстановление отменено." >&2
  exit 1
fi
if [[ ! -s "$safety_tmp" ]] || ! check_archive_readable "$safety_tmp"; then
  echo "Safety-дамп пуст или не читается pg_restore. Восстановление отменено." >&2
  exit 1
fi

# Checksum считается до переименования; trap остаётся активным до завершения.
safety_hash="$(compute_sha256 "$safety_tmp")"
printf '%s  %s\n' "$safety_hash" "$safety_name" > "$safety_checksum_tmp"
chmod 600 "$safety_tmp" "$safety_checksum_tmp"
mv "$safety_tmp" "$safety_file"
if ! mv "$safety_checksum_tmp" "$safety_checksum"; then
  rm -f "$safety_file"
  echo "Не удалось сохранить checksum safety-дампа; восстановление отменено." >&2
  exit 1
fi
chmod 600 "$safety_file" "$safety_checksum"

echo "Safety-дамп: ${safety_file}"
echo "Восстановление ${backup_file} в PostgreSQL (${COMPOSE_FILE})..."
"${COMPOSE_CMD[@]}" exec -T postgres sh -c \
  'pg_restore --clean --if-exists --single-transaction --no-owner --no-privileges --exit-on-error -U "$POSTGRES_USER" -d "$POSTGRES_DB"' \
  < "$backup_file"

echo "Восстановление завершено. Примените миграции (сервис migrate), запустите API/web и проверьте /health и /api/v1/audit."

#!/usr/bin/env bash
set -euo pipefail

CALLER_DIR="$PWD"
# shellcheck source=scripts/lib/backup-common.sh
source "$(cd "$(dirname "$0")" && pwd)/lib/backup-common.sh"
cd "$ROOT_DIR"

if ! [[ "$RETENTION_DAYS" =~ ^[1-9][0-9]*$ ]]; then
  echo "RETENTION_DAYS должен быть положительным целым числом." >&2
  exit 1
fi

build_compose_cmd
ensure_postgres_running

umask 077
mkdir -p "$BACKUP_DIR"
chmod 700 "$BACKUP_DIR" 2>/dev/null || true

timestamp="$(date -u +%Y%m%dT%H%M%SZ)"
file_name="mp_analytics_${timestamp}.dump"
final_file="${BACKUP_DIR}/${file_name}"
tmp_file="${BACKUP_DIR}/.${file_name}.tmp"
checksum_file="${final_file}.sha256"

cleanup_tmp() {
  rm -f "$tmp_file"
}
trap cleanup_tmp EXIT

echo "Создание дампа PostgreSQL (${COMPOSE_FILE})..."
if ! "${COMPOSE_CMD[@]}" exec -T postgres sh -c \
  'pg_dump -U "$POSTGRES_USER" -d "$POSTGRES_DB" --format=custom --no-owner --no-privileges' \
  > "$tmp_file"; then
  echo "pg_dump завершился с ошибкой." >&2
  exit 1
fi

if [[ ! -s "$tmp_file" ]]; then
  echo "Получен пустой дамп." >&2
  exit 1
fi

if ! check_archive_readable "$tmp_file"; then
  echo "Дамп не читается pg_restore." >&2
  exit 1
fi

mv "$tmp_file" "$final_file"
trap - EXIT
hash="$(compute_sha256 "$final_file")"
printf '%s  %s\n' "$hash" "$file_name" > "$checksum_file"
chmod 600 "$final_file" "$checksum_file"
size_bytes="$(wc -c < "$final_file" | tr -d '[:space:]')"

removed=0
while IFS= read -r old_file; do
  [[ -n "$old_file" ]] || continue
  rm -f "$old_file" "${old_file}.sha256"
  removed=$((removed + 1))
done < <(find "$BACKUP_DIR" -maxdepth 1 -type f -name 'mp_analytics_*.dump' -mtime +"$RETENTION_DAYS")

echo "Бэкап создан: ${final_file}"
echo "Размер: ${size_bytes} байт"
echo "SHA-256: ${hash}"
echo "Retention: ${RETENTION_DAYS} дн., удалено старых дампов: ${removed}"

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

if ! db_size_bytes="$(postgres_database_size_bytes)" || ! [[ "$db_size_bytes" =~ ^[0-9]+$ ]]; then
  echo "Не удалось определить размер БД для проверки свободного места." >&2
  exit 1
fi
# Custom-формат pg_dump сжат, поэтому размер БД — консервативная верхняя оценка
# дампа; добавляем запас 64 МиБ на метаданные и временные файлы.
require_local_free_space "$BACKUP_DIR" "$(( db_size_bytes / 1024 + 65536 ))" "создания дампа"

timestamp="$(date -u +%Y%m%dT%H%M%SZ)"
file_name="mp_analytics_${timestamp}.dump"
final_file="${BACKUP_DIR}/${file_name}"
tmp_file="${BACKUP_DIR}/.${file_name}.tmp"
checksum_file="${final_file}.sha256"
checksum_tmp="${BACKUP_DIR}/.${file_name}.sha256.tmp"

cleanup_tmp() {
  rm -f "$tmp_file" "$checksum_tmp"
}
trap cleanup_tmp EXIT
trap 'exit 130' INT
trap 'exit 143' TERM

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

# Контрольная сумма считается по временному файлу до переименования, чтобы
# итоговый дамп никогда не появлялся в BACKUP_DIR без готового .sha256.
hash="$(compute_sha256 "$tmp_file")"
printf '%s  %s\n' "$hash" "$file_name" > "$checksum_tmp"
chmod 600 "$tmp_file" "$checksum_tmp"
mv "$tmp_file" "$final_file"
if ! mv "$checksum_tmp" "$checksum_file"; then
  rm -f "$final_file"
  echo "Не удалось сохранить контрольную сумму дампа; частичный дамп удалён." >&2
  exit 1
fi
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

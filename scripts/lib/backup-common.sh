#!/usr/bin/env bash
# Общие helpers для scripts/{backup,restore,verify}-db.sh. Подключается через source.

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
COMPOSE_FILE="${COMPOSE_FILE:-compose.yaml}"
COMPOSE_ENV_FILE="${COMPOSE_ENV_FILE:-}"
BACKUP_DIR="${BACKUP_DIR:-$ROOT_DIR/backups}"
RETENTION_DAYS="${RETENTION_DAYS:-14}"
COMPOSE_CMD=()

build_compose_cmd() {
  if ! command -v docker >/dev/null 2>&1; then
    echo "Не найден docker." >&2
    exit 1
  fi
  COMPOSE_CMD=(docker compose -f "$COMPOSE_FILE")
  if [[ -n "$COMPOSE_ENV_FILE" ]]; then
    COMPOSE_CMD+=(--env-file "$COMPOSE_ENV_FILE")
  fi
}

ensure_postgres_running() {
  if [[ -z "$("${COMPOSE_CMD[@]}" ps --status running --quiet postgres 2>/dev/null)" ]]; then
    echo "Сервис postgres не запущен (${COMPOSE_FILE})." >&2
    exit 1
  fi
}

resolve_caller_path() {
  local path="$1"
  case "$path" in
    /*) printf '%s\n' "$path" ;;
    *) printf '%s/%s\n' "$CALLER_DIR" "$path" ;;
  esac
}

compute_sha256() {
  local file="$1"
  if command -v sha256sum >/dev/null 2>&1; then
    sha256sum "$file" | awk '{print $1}'
  elif command -v shasum >/dev/null 2>&1; then
    shasum -a 256 "$file" | awk '{print $1}'
  else
    echo "Не найден sha256sum или shasum." >&2
    exit 1
  fi
}

verify_backup_checksum() {
  local file="$1"
  local checksum_file="${file}.sha256"
  if [[ ! -f "$checksum_file" ]]; then
    echo "Не найден файл контрольной суммы: ${checksum_file}" >&2
    return 1
  fi

  local expected actual
  expected="$(awk 'NR == 1 { print $1 }' "$checksum_file")"
  actual="$(compute_sha256 "$file")"
  if [[ -z "$expected" || "$expected" != "$actual" ]]; then
    echo "SHA-256 не совпадает: ${file}" >&2
    return 1
  fi
}

check_archive_readable() {
  local file="$1"
  "${COMPOSE_CMD[@]}" exec -T postgres pg_restore --list < "$file" >/dev/null
}

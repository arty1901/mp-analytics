#!/usr/bin/env bash
set -euo pipefail

cd "$(dirname "$0")/.."

case "${1:-}" in
  "")
    docker compose down
    ;;
  --volumes)
    docker compose down --volumes
    ;;
  *)
    echo "Использование: $0 [--volumes]" >&2
    exit 2
    ;;
esac

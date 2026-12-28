#!/usr/bin/env bash
set -euo pipefail

cd "$(dirname "$0")/.."

# Защита от запуска dev-стека (с dev-auth и известными dev-ключами) на
# production-хосте или рядом с работающим production-стеком. Проекты разделены:
# compose.yaml использует mp-analytics-dev, deploy/compose.prod.yaml — mp-analytics-prod.
if [[ "${ALLOW_DEV_STACK_ON_PROD_HOST:-0}" != "1" ]]; then
  if [[ -f deploy/env/production.env ]]; then
    echo "Найден deploy/env/production.env: хост настроен для production-стека." >&2
    echo "Запуск dev-стека на нём запрещён. Если это действительно нужно, задайте ALLOW_DEV_STACK_ON_PROD_HOST=1." >&2
    exit 1
  fi
  if command -v docker >/dev/null 2>&1; then
    prod_containers="$(docker ps --filter 'label=com.docker.compose.project=mp-analytics-prod' --format '{{.ID}}' 2>/dev/null || true)"
    if [[ -n "$prod_containers" ]]; then
      echo "Обнаружены запущенные контейнеры production-стека (проект mp-analytics-prod)." >&2
      echo "Остановите production-стек или задайте ALLOW_DEV_STACK_ON_PROD_HOST=1." >&2
      exit 1
    fi
  fi
fi

if [[ ! -f .env ]]; then
  echo "Файл .env не найден — используются локальные значения по умолчанию из compose.yaml."
fi

docker compose up -d --build --wait

echo
echo "Полный стек готов:"
docker compose ps
echo
echo "Веб-приложение: http://localhost:${WEB_PORT:-4200}"
echo "API:            http://localhost:${API_PORT:-5080}"
echo "PostgreSQL:     $(docker compose port postgres 5432)"
echo "S3 API:         $(docker compose port s3 9000)"
echo "S3 console:     $(docker compose port s3 9001)"
echo
echo "Демо-данные: ./scripts/seed-demo.sh"
echo "Только инфраструктура: docker compose up -d --wait postgres s3"

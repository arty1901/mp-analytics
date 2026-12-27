#!/usr/bin/env bash
set -euo pipefail

cd "$(dirname "$0")/.."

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

#!/usr/bin/env bash
set -euo pipefail

cd "$(dirname "$0")/.."

if [[ ! -f .env ]]; then
  echo "Файл .env не найден — используются локальные значения по умолчанию из compose.yaml."
fi

docker compose up -d --wait

echo
echo "Локальная инфраструктура готова:"
docker compose ps
echo
echo "PostgreSQL:  $(docker compose port postgres 5432)"
echo "S3 API:      $(docker compose port s3 9000)"
echo "S3 console:  $(docker compose port s3 9001)"

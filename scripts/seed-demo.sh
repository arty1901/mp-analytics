#!/usr/bin/env bash
set -euo pipefail

API_URL="${API_URL:-http://localhost:5080}"
BASE="${API_URL%/}/api/v1"

if ! curl -fsS "${API_URL%/}/health" >/dev/null 2>&1; then
  echo "API недоступен: ${API_URL}. Запустите backend: dotnet run --project backend/src/MpAnalytics.Api" >&2
  exit 1
fi

echo "1/3 Dev-авторизация..."
TOKEN="$(curl -fsS -X POST "${BASE}/auth/dev" \
  | python3 -c 'import json, sys; print(json.load(sys.stdin)["accessToken"])')"

echo "2/3 Запуск полной синхронизации Wildberries (mock-режим в Development)..."
RUN_ID="$(curl -fsS -X POST "${BASE}/sync" \
  -H "Authorization: Bearer ${TOKEN}" \
  -H "Content-Type: application/json" \
  -d '{"type":"full"}' \
  | python3 -c 'import json, sys; print(json.load(sys.stdin)["runId"])')"
echo "    runId: ${RUN_ID}"

echo "3/3 Ожидание завершения..."
TOKEN="$TOKEN" RUN_ID="$RUN_ID" BASE="$BASE" python3 - <<'PY'
import json
import os
import sys
import time
import urllib.request

base = os.environ["BASE"]
run_id = os.environ["RUN_ID"]
token = os.environ["TOKEN"]
deadline = time.time() + 120

while time.time() < deadline:
    request = urllib.request.Request(
        f"{base}/sync/status",
        headers={"Authorization": f"Bearer {token}"},
    )
    with urllib.request.urlopen(request, timeout=10) as response:
        status = json.load(response)

    active = status.get("activeRun")
    latest = status.get("latestRun")
    if active and active.get("id") == run_id:
        print(".", end="", flush=True)
        time.sleep(1)
        continue
    if latest and latest.get("id") == run_id and latest.get("status") != "running":
        counts = latest.get("counts", {})
        print()
        print(f"Статус: {latest['status']}")
        print(
            "Синхронизировано: "
            f"товары={counts.get('products')}, цены={counts.get('prices')}, "
            f"остатки={counts.get('stocks')}, заказы={counts.get('orders')}, "
            f"продажи={counts.get('sales')}"
        )
        if latest.get("error"):
            print(f"Ошибка: {latest['error']}")
        sys.exit(0 if latest["status"] == "succeeded" else 1)
    time.sleep(1)

print()
print("Таймаут ожидания синхронизации", file=sys.stderr)
sys.exit(1)
PY

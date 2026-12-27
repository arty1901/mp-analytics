#!/usr/bin/env bash
set -euo pipefail

API_URL="${API_URL:-http://localhost:5080}"
BASE="${API_URL%/}/api/v1"

if ! curl -fsS "${API_URL%/}/health" >/dev/null 2>&1; then
  echo "API недоступен: ${API_URL}. Запустите backend: dotnet run --project backend/src/MpAnalytics.Api" >&2
  exit 1
fi

echo "1/4 Dev-авторизация..."
TOKEN="$(curl -fsS -X POST "${BASE}/auth/dev" \
  | python3 -c 'import json, sys; print(json.load(sys.stdin)["accessToken"])')"
export BASE TOKEN

run_sync() {
  local marketplace="$1"
  local label="$2"

  echo "2/4 Запуск полной синхронизации ${label} (mock-режим в Development)..."
  local run_id
  run_id="$(curl -fsS -X POST "${BASE}/sync" \
    -H "Authorization: Bearer ${TOKEN}" \
    -H "Content-Type: application/json" \
    -d "{\"type\":\"full\",\"marketplace\":\"${marketplace}\"}" \
    | python3 -c 'import json, sys; print(json.load(sys.stdin)["runId"])')"
  echo "    runId: ${run_id}"

  echo "3/4 Ожидание завершения ${label}..."
  MARKETPLACE="${marketplace}" RUN_ID="${run_id}" python3 - <<'PY'
import json
import os
import sys
import time
import urllib.request

base = os.environ["BASE"]
marketplace = os.environ["MARKETPLACE"]
run_id = os.environ["RUN_ID"]
token = os.environ["TOKEN"]
query = "" if marketplace == "wb" else f"?marketplace={marketplace}"
deadline = time.time() + 120

while time.time() < deadline:
    request = urllib.request.Request(
        f"{base}/sync/status{query}",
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
        print(f"Статус ({marketplace}): {latest['status']}")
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
}

run_sync wb "Wildberries"
run_sync ozon "Ozon"

echo "4/4 Итоги единого каталога..."
python3 - <<'PY'
import json
import os
import urllib.request

base = os.environ["BASE"]
token = os.environ["TOKEN"]


def get(path):
    request = urllib.request.Request(
        f"{base}{path}",
        headers={"Authorization": f"Bearer {token}"},
    )
    with urllib.request.urlopen(request, timeout=10) as response:
        return json.load(response)


links = get("/catalog/links")
unmatched = get("/catalog/unmatched")
suggested = sum(1 for link in links if link["status"] == "suggested")
confirmed = sum(1 for link in links if link["status"] == "confirmed")
print(
    f"Каталог: suggested={suggested}, confirmed={confirmed}, "
    f"несопоставлено WB={len(unmatched['wb'])}, Ozon={len(unmatched['ozon'])}"
)
PY

#!/usr/bin/env bash
set -euo pipefail

API_URL="${API_URL:-http://localhost:5080}"
BASE="${API_URL%/}/api/v1"

if ! curl -fsS "${API_URL%/}/health" >/dev/null 2>&1; then
  echo "API недоступен: ${API_URL}. Запустите backend: dotnet run --project backend/src/MpAnalytics.Api" >&2
  exit 1
fi

echo "1/7 Dev-авторизация..."
TOKEN="$(curl -fsS -X POST "${BASE}/auth/dev" \
  | python3 -c 'import json, sys; print(json.load(sys.stdin)["accessToken"])')"
export BASE TOKEN

run_sync() {
  local marketplace="$1"
  local label="$2"

  echo "2/7 Запуск полной синхронизации ${label} (mock-режим в Development)..."
  local run_id
  run_id="$(curl -fsS -X POST "${BASE}/sync" \
    -H "Authorization: Bearer ${TOKEN}" \
    -H "Content-Type: application/json" \
    -d "{\"type\":\"full\",\"marketplace\":\"${marketplace}\"}" \
    | python3 -c 'import json, sys; print(json.load(sys.stdin)["runId"])')"
  echo "    runId: ${run_id}"

  echo "3/7 Ожидание завершения ${label}..."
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
            f"продажи={counts.get('sales')}, реклама={counts.get('ads')}"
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

echo "4/7 Итоги единого каталога..."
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

echo "5/7 Дашборды и P&L за 30 дней..."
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
    with urllib.request.urlopen(request, timeout=30) as response:
        return json.load(response)


def fmt(value, suffix=""):
    return "н/д" if value is None else f"{value:.2f}{suffix}"


summary = get("/dashboard/summary")
current = summary["current"]
margin = current.get("grossMarginPercent")
margin_text = f"{margin:.2f}%" if margin is not None else "н/д"
print(f"Период: {summary['from']} – {summary['to']} (МСК)")
print(
    f"GMV заказанный: {current['gmvOrdered']:.2f} ₽, "
    f"GMV выкупленный: {current['gmvBought']:.2f} ₽"
)
print(
    f"Заказы: {current['orders']}, выкупы: {current['buyouts']}, "
    f"отмены: {current['cancellations']}, возвраты: {current['returns']}"
)
print(
    f"COGS: {current['cogs']:.2f} ₽, валовая прибыль: {current['grossProfit']:.2f} ₽, "
    f"маржа: {margin_text}, единиц без себестоимости: {current['unitsWithoutCost']}"
)

assortment = get("/dashboard/assortment")
abc = assortment["abcRevenueCounts"]
xyz = assortment["xyzCounts"]
print(
    f"Ассортимент: SKU={assortment['productCount']}, "
    f"ABC(выручка)=A:{abc['a']}/B:{abc['b']}/C:{abc['c']}, "
    f"XYZ=X:{xyz['x']}/Y:{xyz['y']}/Z:{xyz['z']}, "
    f"неликвид={assortment['deadStockCount']}, новинки={assortment['newCount']}"
)

stocks = get("/dashboard/stocks")
print(
    f"Стоки: остаток={stocks['totalStockUnits']} ед. ({stocks['totalStockValue']:.2f} ₽), "
    f"SKU={stocks['skuCount']}, нулевых={stocks['zeroStockSkuCount']}, "
    f"OOS-дней={stocks['totalOosDays']}, наблюдаемых дней={stocks['observedDays']}, "
    f"упущенные продажи≈{stocks['lostSalesEstimate']:.2f} ₽"
)

ads = get("/dashboard/ads")
ads_current = ads["current"]
print(
    f"Реклама: расход={ads_current['spend']:.2f} ₽, "
    f"атрибутированная выручка={ads_current['attributedRevenue']:.2f} ₽, "
    f"CTR={fmt(ads_current['ctrPercent'], '%')}, CPC={fmt(ads_current['cpc'], ' ₽')}, "
    f"ДРР={fmt(ads_current['drrPercent'], '%')}, ROAS={fmt(ads_current['roas'])}, "
    f"кампаний={len(ads['byCampaign'])}"
)
PY

echo "6/7 Создание XLSX-отчёта и ожидание результата..."
python3 - <<'PY'
import json
import os
import sys
import time
import urllib.request

base = os.environ["BASE"]
token = os.environ["TOKEN"]
headers = {"Authorization": f"Bearer {token}"}


def get(path):
    request = urllib.request.Request(f"{base}{path}", headers=headers)
    with urllib.request.urlopen(request, timeout=30) as response:
        return json.load(response)


create_request = urllib.request.Request(
    f"{base}/reports",
    data=json.dumps({"type": "summary"}).encode(),
    headers={**headers, "Content-Type": "application/json"},
    method="POST",
)
with urllib.request.urlopen(create_request, timeout=30) as response:
    created = json.load(response)
report_id = created["id"]
print(f"    reportId: {report_id}, статус: {created['status']}")

deadline = time.time() + 120
while time.time() < deadline:
    report = get(f"/reports/{report_id}")
    if report["status"] not in ("queued", "running"):
        print(f"Статус отчёта: {report['status']}")
        if report.get("fileName"):
            print(f"Файл: {report['fileName']} ({report.get('sizeBytes')} байт)")
        if report.get("downloadUrl"):
            print(f"Ссылка для скачивания (presigned): {report['downloadUrl']}")
        if report.get("error"):
            print(f"Ошибка: {report['error']}")
        sys.exit(0 if report["status"] == "succeeded" else 1)
    print(".", end="", flush=True)
    time.sleep(1)

print()
print("Таймаут ожидания отчёта", file=sys.stderr)
sys.exit(1)
PY

echo "7/7 Демо-вопрос ИИ-ассистенту (/ai/ask)..."
python3 - <<'PY'
import json
import os
import urllib.request

base = os.environ["BASE"]
token = os.environ["TOKEN"]
request = urllib.request.Request(
    f"{base}/ai/ask",
    data=json.dumps({"question": "Почему упала выручка?"}).encode(),
    headers={"Authorization": f"Bearer {token}", "Content-Type": "application/json"},
    method="POST",
)
with urllib.request.urlopen(request, timeout=60) as response:
    result = json.load(response)

usage = result["usage"]
print(
    f"    инструменты: {', '.join(result['tools'])}; "
    f"cached={result['cached']}; fallback={result['fallback']}"
)
print(f"    вопросы сегодня: {usage['questionsToday']} из {usage['dailyLimit']}")
print(f"    ответ: {result['answer']}")
table = result.get("table")
if table:
    print(f"    таблица: {table['title']} ({len(table['rows'])} строк)")
PY

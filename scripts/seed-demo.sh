#!/usr/bin/env bash
set -euo pipefail

API_URL="${API_URL:-http://localhost:5080}"
BASE="${API_URL%/}/api/v1"
WEBHOOK_SECRET="${TELEGRAM_WEBHOOK_SECRET:-dev-webhook-secret-not-for-production}"

if ! curl -fsS "${API_URL%/}/health" >/dev/null 2>&1; then
  echo "API недоступен: ${API_URL}. Запустите backend: dotnet run --project backend/src/MpAnalytics.Api" >&2
  exit 1
fi

echo "1/9 Dev-авторизация..."
TOKEN="$(curl -fsS -X POST "${BASE}/auth/dev" \
  | python3 -c 'import json, sys; print(json.load(sys.stdin)["accessToken"])')"
WORKSPACE_ID="$(curl -fsS "${BASE}/me" \
  -H "Authorization: Bearer ${TOKEN}" \
  | python3 -c 'import json, sys; print(json.load(sys.stdin)["workspaces"][0]["workspaceId"])')"
export BASE TOKEN WORKSPACE_ID WEBHOOK_SECRET API_URL

run_sync() {
  local marketplace="$1"
  local label="$2"

  echo "    Запуск полной синхронизации ${label} (mock-режим в Development)..."
  local run_id
  run_id="$(curl -fsS -X POST "${BASE}/sync" \
    -H "Authorization: Bearer ${TOKEN}" \
    -H "X-Workspace-Id: ${WORKSPACE_ID}" \
    -H "Content-Type: application/json" \
    -d "{\"type\":\"full\",\"marketplace\":\"${marketplace}\"}" \
    | python3 -c 'import json, sys; print(json.load(sys.stdin)["runId"])')"
  echo "    runId: ${run_id}"

  echo "    Ожидание завершения ${label}..."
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
workspace_id = os.environ["WORKSPACE_ID"]
query = "" if marketplace == "wb" else f"?marketplace={marketplace}"
deadline = time.time() + 120

while time.time() < deadline:
    request = urllib.request.Request(
        f"{base}/sync/status{query}",
        headers={"Authorization": f"Bearer {token}", "X-Workspace-Id": workspace_id},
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
        print(f"    Статус ({marketplace}): {latest['status']}")
        print(
            "    Синхронизировано: "
            f"товары={counts.get('products')}, цены={counts.get('prices')}, "
            f"остатки={counts.get('stocks')}, заказы={counts.get('orders')}, "
            f"продажи={counts.get('sales')}, реклама={counts.get('ads')}, "
            f"воронка={counts.get('funnel')}, отзывы={counts.get('reviews')}, "
            f"вопросы={counts.get('questions')}, поиск={counts.get('searchQueries')}, "
            f"финансы={counts.get('financeOperations')}, поставки={counts.get('supplies')}, "
            f"конкуренты={counts.get('competitorPrices')}"
        )
        if latest.get("error"):
            print(f"    Ошибка: {latest['error']}")
        sys.exit(0 if latest["status"] == "succeeded" else 1)
    time.sleep(1)

print()
print("Таймаут ожидания синхронизации", file=sys.stderr)
sys.exit(1)
PY
}

echo "2/9 Полная синхронизация WB и Ozon..."
run_sync wb "Wildberries"
run_sync ozon "Ozon"

echo "3/9 Итоги единого каталога..."
python3 - <<'PY'
import json
import os
import urllib.request

base = os.environ["BASE"]
token = os.environ["TOKEN"]
workspace_id = os.environ["WORKSPACE_ID"]


def get(path):
    request = urllib.request.Request(
        f"{base}{path}",
        headers={"Authorization": f"Bearer {token}", "X-Workspace-Id": workspace_id},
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

echo "4/9 P&L и все девять дашбордов за 30 дней..."
python3 - <<'PY'
import json
import os
import urllib.request

base = os.environ["BASE"]
token = os.environ["TOKEN"]
workspace_id = os.environ["WORKSPACE_ID"]


def get(path):
    request = urllib.request.Request(
        f"{base}{path}",
        headers={"Authorization": f"Bearer {token}", "X-Workspace-Id": workspace_id},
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
    f"P&L: GMV заказанный={current['gmvOrdered']:.2f} ₽, "
    f"GMV выкупленный={current['gmvBought']:.2f} ₽, "
    f"заказы={current['orders']}, выкупы={current['buyouts']}, "
    f"отмены={current['cancellations']}, возвраты={current['returns']}"
)
print(
    f"P&L: COGS={current['cogs']:.2f} ₽, валовая прибыль={current['grossProfit']:.2f} ₽, "
    f"маржа={margin_text}, единиц без себестоимости={current['unitsWithoutCost']}, "
    f"недоступных метрик={len(summary.get('notAvailable', []))}"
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

funnel = get("/dashboard/funnel")
fc = funnel["current"]
print(
    f"Воронка: просмотры={fc['views']}, корзина={fc['addToCart']}, "
    f"заказы={fc['orders']}, выкупы={fc['buyouts']}, "
    f"просмотр→корзина={fmt(fc['viewToCartPercent'], '%')}, "
    f"корзина→заказ={fmt(fc['cartToOrderPercent'], '%')}, "
    f"заказ→выкуп={fmt(fc['orderToBuyoutPercent'], '%')}, "
    f"сквозная={fmt(fc['overallConversionPercent'], '%')}, SKU={len(funnel['bySku'])}"
)

reviews = get("/dashboard/reviews")
rc = reviews["current"]
print(
    f"Отзывы: всего={rc['reviewCount']}, рейтинг={fmt(rc['averageRating'])}, "
    f"позитив={fmt(rc['positivePercent'], '%')}, негатив={fmt(rc['negativePercent'], '%')}, "
    f"ответы={fmt(rc['responseRatePercent'], '%')}, вопросов={rc['questionCount']} "
    f"(отвечено {rc['answeredQuestionCount']}), тем={len(reviews['themes'])}, "
    f"примеров={len(reviews['recentSamples'])}"
)

search = get("/dashboard/search")
sc = search["current"]
print(
    f"Поиск: запросы={sc['uniqueQueries']}, показы={sc['impressions']}, "
    f"клики={sc['clicks']}, заказы={sc['orders']}, "
    f"CTR={fmt(sc['ctrPercent'], '%')}, клик→заказ={fmt(sc['clickToOrderPercent'], '%')}, "
    f"доля заказов={fmt(sc['orderSharePercent'], '%')}, "
    f"средняя позиция={fmt(sc['averagePosition'])}, топ-запросов={len(search['topQueries'])}"
)

finance = get("/dashboard/finance")
fin = finance["current"]
recon = finance["reconciliation"]
print(
    f"Финансы: выручка={fin['revenue']:.2f} ₽, удержания={fin['totalDeductions']:.2f} ₽ "
    f"(комиссия={fin['commission']:.2f}, логистика={fin['logistics']:.2f}, "
    f"хранение={fin['storage']:.2f}, эквайринг={fin['acquiring']:.2f}, "
    f"штрафы={fin['penalties']:.2f}, прочие={fin['otherDeductions']:.2f}), "
    f"net revenue={fin['netRevenue']:.2f} ₽, COGS={fin['cogs']:.2f} ₽, "
    f"реклама={fin['ads']:.2f} ₽, contribution margin={fin['contributionMargin']:.2f} ₽ "
    f"({fmt(fin['contributionMarginPercent'], '%')})"
)
print(
    f"Сверка: статус={recon['status']}, продажи={recon['salesGmv']:.2f} ₽, "
    f"финансы={recon['financeRevenue']:.2f} ₽, разница={recon['difference']:.2f} ₽ "
    f"({fmt(recon['differencePercent'], '%')}), операций={fin['operationsCount']}, "
    f"SKU в юнит-экономике={len(finance['bySku'])}"
)

supplies = get("/dashboard/supplies")
sup = supplies["current"]
print(
    f"Поставки: количество={sup['supplyCount']}, план={sup['plannedUnits']}, "
    f"принято={sup['acceptedUnits']}, брак={sup['rejectedUnits']}, "
    f"расхождение={sup['discrepancyUnits']}, доля приёмки={fmt(sup['acceptanceRatePercent'], '%')}, "
    f"в срок={fmt(sup['onTimePercent'], '%')}, средняя приёмка={fmt(sup['averageAcceptanceDays'], ' дн.')}, "
    f"складов={len(supplies['byWarehouse'])}"
)

prices = get("/dashboard/prices")
pt = prices["totals"]
competitor_note = (
    f"конкуренты: товаров с данными={pt['productsWithCompetitorData']}, "
    f"средняя цена конкурентов={fmt(pt['averageCompetitorPrice'], ' ₽')}, "
    f"индекс={fmt(pt['averagePriceIndexPercent'], '%')}, дешевле={pt['cheaperCount']}"
    if prices["competitorDataAvailable"]
    else "конкуренты недоступны (WB) — только собственные цены"
)
print(
    f"Цены: товаров={pt['productsCount']}, средняя своя цена={fmt(pt['averageOwnPrice'], ' ₽')}, "
    f"скидка={fmt(pt['averageDiscountPercent'], '%')}; {competitor_note}"
)
PY

echo "5/9 Создание XLSX-отчёта и ожидание результата..."
python3 - <<'PY'
import json
import os
import sys
import time
import urllib.request

base = os.environ["BASE"]
token = os.environ["TOKEN"]
workspace_id = os.environ["WORKSPACE_ID"]
headers = {"Authorization": f"Bearer {token}", "X-Workspace-Id": workspace_id}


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

echo "6/9 Демо-вопрос ИИ-ассистенту (/ai/ask)..."
python3 - <<'PY'
import json
import os
import urllib.request

base = os.environ["BASE"]
token = os.environ["TOKEN"]
workspace_id = os.environ["WORKSPACE_ID"]
request = urllib.request.Request(
    f"{base}/ai/ask",
    data=json.dumps({"question": "Почему упала выручка?"}).encode(),
    headers={
        "Authorization": f"Bearer {token}",
        "X-Workspace-Id": workspace_id,
        "Content-Type": "application/json",
    },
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

echo "7/9 Импорт себестоимости (CSV с частичными ошибками и повтором строки)..."
python3 - <<'PY'
import base64
import json
import os
import urllib.request

base = os.environ["BASE"]
token = os.environ["TOKEN"]
workspace_id = os.environ["WORKSPACE_ID"]
headers = {
    "Authorization": f"Bearer {token}",
    "X-Workspace-Id": workspace_id,
    "Content-Type": "application/json",
}

csv_content = (
    "SKU;Себестоимость;Упаковка;Прочие расходы;Дата начала действия;Примечание\n"
    "DEMO-IMPORT-01;600.00;40.00;10.00;2026-01-01;Демо-импорт\n"
    "DEMO-IMPORT-01;620.00;45.00;10.00;2026-01-01;Повтор строки — побеждает последняя\n"
    "DEMO-BAD-ROW;не-число;0;0;2026-01-01;Ошибка в сумме\n"
)
payload = {
    "fileName": "demo-costs.csv",
    "contentBase64": base64.b64encode(csv_content.encode("utf-8")).decode("ascii"),
}
request = urllib.request.Request(
    f"{base}/costs/import",
    data=json.dumps(payload).encode(),
    headers=headers,
    method="POST",
)
with urllib.request.urlopen(request, timeout=30) as response:
    result = json.load(response)

print(
    f"    импорт {result['fileName']} ({result['format']}): всего={result['totalRows']}, "
    f"добавлено={result['createdCount']}, обновлено={result['updatedCount']}, "
    f"ошибок={result['failedCount']}"
)
for error in result.get("errors", []):
    print(f"    ошибка строка {error['rowNumber']} ({error.get('sku') or '—'}): {error['message']}")

journal_request = urllib.request.Request(
    f"{base}/costs/imports?limit=5",
    headers=headers,
)
with urllib.request.urlopen(journal_request, timeout=30) as response:
    journal = json.load(response)
print(f"    журнал импортов: {len(journal)} записей (последняя: {journal[0]['fileName'] if journal else '—'})")
PY

echo "8/9 Проверка алертов по правилам Development..."
python3 - <<'PY'
import json
import os
import urllib.request

base = os.environ["BASE"]
token = os.environ["TOKEN"]
workspace_id = os.environ["WORKSPACE_ID"]
headers = {"Authorization": f"Bearer {token}", "X-Workspace-Id": workspace_id}


def call(path, method="GET", body=None):
    data = None if body is None else json.dumps(body).encode()
    request = urllib.request.Request(
        f"{base}{path}",
        data=data,
        headers={**headers, "Content-Type": "application/json"},
        method=method,
    )
    with urllib.request.urlopen(request, timeout=60) as response:
        payload = response.read()
        return json.loads(payload) if payload else None


rules = call("/alerts/rules")
if not rules:
    call(
        "/alerts/rules",
        method="POST",
        body={
            "type": "oos",
            "name": "OOS: контроль остатков",
            "isEnabled": True,
            "threshold": 1,
            "windowDays": 7,
            "cooldownMinutes": 60,
        },
    )
    rules = call("/alerts/rules")
print(f"    правил: {len(rules)} — " + ", ".join(f"{r['type']} ({r['name']})" for r in rules))

result = call("/alerts/check", method="POST")
print(
    f"    проверка: правил={result['rulesChecked']}, сработало={result['triggered']}, "
    f"доставлено={result['delivered']}, пропущено={result['skipped']}, ошибок={result['errors']}"
)
events = result.get("events", [])
for event in events[:3]:
    delivery = event.get("deliveryError") or ("доставлено" if event.get("deliveredAt") else "не доставлено")
    print(f"    событие [{event['severity']}] {event['type']}: {event['title']} ({delivery})")
if not events:
    journal = call("/alerts/events?limit=5")
    latest = journal[0]["title"] if journal else "нет событий (возможен кулдаун после прошлой проверки)"
    print(f"    новых событий нет; журнал: {len(journal)} записей, последнее: {latest}")
PY

echo "9/9 Telegram-бот: постановка обновления /help в webhook..."
python3 - <<'PY'
import json
import os
import urllib.error
import urllib.request

api_url = os.environ["API_URL"].rstrip("/")
secret = os.environ["WEBHOOK_SECRET"]
update = {
    "update_id": 900001,
    "message": {
        "chat": {"id": 12345, "type": "private"},
        "from": {"id": 12345},
        "text": "/help",
    },
}
request = urllib.request.Request(
    f"{api_url}/telegram/webhook",
    data=json.dumps(update).encode(),
    headers={
        "X-Telegram-Bot-Api-Secret-Token": secret,
        "Content-Type": "application/json",
    },
    method="POST",
)
try:
    with urllib.request.urlopen(request, timeout=15) as response:
        print(f"    webhook принял обновление: HTTP {response.status}")
except urllib.error.HTTPError as error:
    print(f"    webhook вернул HTTP {error.code}: {error.reason}")
    raise SystemExit(1)
print(
    "    доставка ответа требует привязанного telegram_user_id и Telegram Bot API "
    "(для локального стенда — Telegram__ApiBaseUrl mock); загрузка файлов через бота вне объёма"
)
PY

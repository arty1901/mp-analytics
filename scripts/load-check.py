#!/usr/bin/env python3
"""Нагрузочная проверка NFR-2 на запущенном API с dev-auth (Development/CI)."""

from __future__ import annotations

import argparse
import json
import math
import random
import sys
import time
import urllib.error
import urllib.parse
import urllib.request
from concurrent.futures import ThreadPoolExecutor
from datetime import datetime, timezone


DASHBOARDS = [
    ("summary", "/api/v1/dashboard/summary", 5.0),
    ("assortment", "/api/v1/dashboard/assortment", 3.0),
    ("stocks", "/api/v1/dashboard/stocks", 3.0),
    ("ads", "/api/v1/dashboard/ads", 3.0),
    ("funnel", "/api/v1/dashboard/funnel", 3.0),
    ("reviews", "/api/v1/dashboard/reviews", 3.0),
    ("search", "/api/v1/dashboard/search", 3.0),
    ("finance", "/api/v1/dashboard/finance", 3.0),
    ("supplies", "/api/v1/dashboard/supplies", 3.0),
    ("prices", "/api/v1/dashboard/prices", 3.0),
]


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(description="Нагрузочная проверка MP Analytics (NFR-2).")
    parser.add_argument(
        "--api-url",
        default="http://localhost:5080",
        help="Базовый URL API (по умолчанию http://localhost:5080).",
    )
    parser.add_argument(
        "--iterations",
        type=int,
        default=15,
        help="Число запросов к каждому дашборду (по умолчанию 15).",
    )
    parser.add_argument(
        "--concurrency",
        type=int,
        default=3,
        help="Число одновременных клиентов (по умолчанию 3, NFR-1).",
    )
    parser.add_argument(
        "--timeout",
        type=float,
        default=35.0,
        help="Таймаут одного HTTP-запроса, секунды (по умолчанию 35).",
    )
    parser.add_argument("--from", dest="date_from", help="Начало периода yyyy-MM-dd (необязательно).")
    parser.add_argument("--to", dest="date_to", help="Конец периода yyyy-MM-dd (необязательно).")
    parser.add_argument("--skip-report", action="store_true", help="Не проверять XLSX-отчёт.")
    parser.add_argument("--skip-ai", action="store_true", help="Не проверять AI-вопрос.")
    args = parser.parse_args()
    if args.iterations < 1:
        parser.error("--iterations должен быть >= 1")
    if args.concurrency < 1:
        parser.error("--concurrency должен быть >= 1")
    if (args.date_from is None) != (args.date_to is None):
        parser.error("--from и --to задаются вместе")
    return args


class ApiClient:
    def __init__(self, base_url: str, timeout: float) -> None:
        self.base_url = base_url.rstrip("/")
        self.timeout = timeout
        self.token: str | None = None

    def request(
        self,
        method: str,
        path: str,
        payload: object | None = None,
        *,
        authenticated: bool = True,
        timeout: float | None = None,
    ) -> tuple[int, bytes, float]:
        url = path if path.startswith(("http://", "https://")) else f"{self.base_url}{path}"
        data = json.dumps(payload).encode("utf-8") if payload is not None else None
        headers = {"Accept": "application/json"}
        if data is not None:
            headers["Content-Type"] = "application/json"
        if authenticated and self.token:
            headers["Authorization"] = f"Bearer {self.token}"

        request = urllib.request.Request(url, data=data, method=method, headers=headers)
        started = time.perf_counter()
        try:
            with urllib.request.urlopen(request, timeout=timeout or self.timeout) as response:
                body = response.read()
                return response.status, body, time.perf_counter() - started
        except urllib.error.HTTPError as error:
            body = error.read()
            elapsed = time.perf_counter() - started
            raise RuntimeError(
                f"{method} {self._display_path(path)} -> HTTP {error.code}: "
                f"{body[:200].decode('utf-8', errors='replace')}"
            ) from error

    @staticmethod
    def _display_path(path: str) -> str:
        if path.startswith(("http://", "https://")):
            parsed = urllib.parse.urlparse(path)
            return f"{parsed.scheme}://{parsed.netloc}{parsed.path}"
        return path

    def authenticate_dev(self) -> None:
        _, body, _ = self.request(
            "POST",
            "/api/v1/auth/dev",
            authenticated=False,
        )
        payload = json.loads(body)
        token = payload.get("accessToken")
        if not isinstance(token, str) or not token:
            raise RuntimeError("Dev-auth не вернул accessToken.")
        self.token = token

    def get_json(self, path: str) -> tuple[dict | list, float]:
        _, body, elapsed = self.request("GET", path)
        return json.loads(body), elapsed * 1000.0


def percentile(sorted_values: list[float], fraction: float) -> float:
    index = max(1, math.ceil(fraction * len(sorted_values))) - 1
    return sorted_values[index]


def period_query(args: argparse.Namespace) -> str:
    if not args.date_from:
        return ""
    query = urllib.parse.urlencode({"from": args.date_from, "to": args.date_to})
    return f"?{query}"


def run_dashboard_load(
    client: ApiClient,
    args: argparse.Namespace,
) -> tuple[bool, list[str]]:
    period_suffix = period_query(args)
    print(f"Прогрев {len(DASHBOARDS)} дашбордов...")
    for _, path, _ in DASHBOARDS:
        try:
            _, elapsed_ms = client.get_json(path + period_suffix)
            print(f"  warm-up {path}: {elapsed_ms:.1f} мс")
        except Exception as error:  # noqa: BLE001 - понятная ошибка для оператора
            print(f"Ошибка прогрева {path}: {error}", file=sys.stderr)
            return False, [str(error)]

    tasks: list[tuple[str, str, float]] = []
    for _ in range(args.iterations):
        for entry in DASHBOARDS:
            tasks.append(entry)
    random.Random(20261228).shuffle(tasks)

    results: dict[str, list[float]] = {name: [] for name, _, _ in DASHBOARDS}
    errors: list[str] = []

    def measure(entry: tuple[str, str, float]) -> tuple[str, float | None, str | None]:
        name, path, _ = entry
        try:
            _, elapsed_ms = client.get_json(path + period_suffix)
            return name, elapsed_ms, None
        except Exception as error:  # noqa: BLE001
            return name, None, str(error)

    print(
        f"Нагрузка: {len(tasks)} запросов, concurrency={args.concurrency}, "
        f"iterations={args.iterations}..."
    )
    started = time.perf_counter()
    with ThreadPoolExecutor(max_workers=args.concurrency) as pool:
        for name, elapsed_ms, error in pool.map(measure, tasks):
            if error is not None:
                errors.append(error)
            elif elapsed_ms is not None:
                results[name].append(elapsed_ms)
    wall_ms = (time.perf_counter() - started) * 1000.0

    thresholds = {name: threshold for name, _, threshold in DASHBOARDS}
    failures: list[str] = []
    print()
    print(f"{'Endpoint':<12} {'N':>4} {'p50, мс':>9} {'p95, мс':>9} {'max, мс':>9} {'лимит, с':>9} {'итог':>6}")
    for name, path, threshold_seconds in DASHBOARDS:
        values = sorted(results[name])
        if not values:
            print(f"{name:<12} {0:>4} {'-':>9} {'-':>9} {'-':>9} {threshold_seconds:>9.1f} {'FAIL':>6}")
            failures.append(f"{name}: нет успешных ответов")
            continue
        p50 = percentile(values, 0.50)
        p95 = percentile(values, 0.95)
        maximum = values[-1]
        passed = p95 <= threshold_seconds * 1000.0
        print(
            f"{name:<12} {len(values):>4} {p50:>9.1f} {p95:>9.1f} {maximum:>9.1f} "
            f"{threshold_seconds:>9.1f} {'PASS' if passed else 'FAIL':>6}"
        )
        if not passed:
            failures.append(
                f"{name}: p95 {p95:.1f} мс > {threshold_seconds * 1000.0:.0f} мс"
            )

    print()
    print(f"Суммарное время нагрузки: {wall_ms / 1000.0:.2f} с; ошибок: {len(errors)}")
    for error in errors[:5]:
        print(f"  ! {error}", file=sys.stderr)
    if errors:
        failures.append(f"ошибок запросов: {len(errors)}")
    return not failures, failures


def run_report_check(client: ApiClient) -> tuple[bool, float | None, str | None]:
    started = time.perf_counter()
    deadline = started + 30.0
    print("Проверка e2e XLSX-отчёта (порог 30 с)...")
    try:
        _, body, _ = client.request(
            "POST",
            "/api/v1/reports",
            {"type": "summary"},
            timeout=min(client.timeout, 10.0),
        )
        created = json.loads(body)
        report_id = created.get("id")
        if not report_id:
            raise RuntimeError("Создание отчёта не вернуло id.")
        status = created.get("status")
        report: dict = created
        while status not in ("succeeded", "failed", "expired"):
            if time.perf_counter() >= deadline:
                raise RuntimeError(f"Отчёт {report_id} не завершился за 30 с (статус {status}).")
            time.sleep(0.5)
            report, _ = client.get_json(f"/api/v1/reports/{report_id}")
            status = report.get("status")

        if status != "succeeded":
            raise RuntimeError(
                f"Отчёт {report_id} завершился со статусом {status}: {report.get('error')}"
            )

        download_url = report.get("downloadUrl")
        if not isinstance(download_url, str) or not download_url:
            raise RuntimeError("Успешный отчёт не содержит downloadUrl.")
        _, file_body, _ = client.request(
            "GET",
            download_url,
            authenticated=False,
            timeout=max(1.0, min(client.timeout, deadline - time.perf_counter())),
        )
        if not file_body.startswith(b"PK\x03\x04"):
            raise RuntimeError("Скачанный файл отчёта не является XLSX/ZIP.")
        elapsed_ms = (time.perf_counter() - started) * 1000.0
        print(
            f"  отчёт: {elapsed_ms:.1f} мс, размер {len(file_body)} байт — "
            f"{'PASS' if elapsed_ms <= 30000.0 else 'FAIL'}"
        )
        return elapsed_ms <= 30000.0, elapsed_ms, None
    except Exception as error:  # noqa: BLE001
        print(f"  отчёт: ошибка — {error}", file=sys.stderr)
        return False, None, str(error)


def run_ai_check(client: ApiClient) -> tuple[bool, float | None, str | None]:
    print("Проверка AI-ответа (порог 30 с)...")
    started = time.perf_counter()
    try:
        _, body, _ = client.request(
            "POST",
            "/api/v1/ai/ask",
            {
                "question": "Покажи воронку продаж за 7 дней",
                "context": "dashboards",
            },
            timeout=min(client.timeout, 35.0),
        )
        elapsed_ms = (time.perf_counter() - started) * 1000.0
        payload = json.loads(body)
        answer = payload.get("answer")
        if not isinstance(answer, str) or not answer.strip():
            raise RuntimeError("AI не вернул answer.")
        tools = payload.get("tools") or []
        print(
            f"  AI: {elapsed_ms:.1f} мс, tools={tools}, fallback={payload.get('fallback')} — "
            f"{'PASS' if elapsed_ms <= 30000.0 else 'FAIL'}"
        )
        return elapsed_ms <= 30000.0, elapsed_ms, None
    except Exception as error:  # noqa: BLE001
        print(f"  AI: ошибка — {error}", file=sys.stderr)
        return False, None, str(error)


def main() -> int:
    args = parse_args()
    print(
        f"Load check MP Analytics: API={args.api_url}, "
        f"started={datetime.now(timezone.utc).isoformat(timespec='seconds')}"
    )
    client = ApiClient(args.api_url, args.timeout)
    try:
        client.authenticate_dev()
    except Exception as error:  # noqa: BLE001
        print(f"Не удалось выполнить dev-auth: {error}", file=sys.stderr)
        return 1

    failures: list[str] = []
    dashboards_ok, dashboard_failures = run_dashboard_load(client, args)
    if not dashboards_ok:
        failures.extend(dashboard_failures)

    if not args.skip_report:
        report_ok, _, report_error = run_report_check(client)
        if not report_ok:
            failures.append(report_error or "XLSX-отчёт не прошёл порог")
    if not args.skip_ai:
        ai_ok, _, ai_error = run_ai_check(client)
        if not ai_ok:
            failures.append(ai_error or "AI-ответ не прошёл порог")

    print()
    if failures:
        print("Проверка НЕ пройдена:", file=sys.stderr)
        for failure in failures:
            print(f"  - {failure}", file=sys.stderr)
        return 1
    print("Проверка NFR-2 пройдена.")
    return 0


if __name__ == "__main__":
    sys.exit(main())

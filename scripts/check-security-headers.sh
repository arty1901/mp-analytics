#!/usr/bin/env bash
set -euo pipefail

WEB_URL="${1:-http://localhost:4200}"
WEB_URL="${WEB_URL%/}"

headers="$(curl -fsSI "${WEB_URL}/" | tr -d '\r')"
headers_lower="$(printf '%s\n' "$headers" | tr '[:upper:]' '[:lower:]')"

require_header() {
  local name="$1"
  if ! grep -qi "^${name}:" <<<"$headers"; then
    echo "Не найден заголовок ${name} от ${WEB_URL}/" >&2
    exit 1
  fi
}

require_header "Content-Security-Policy"
require_header "Permissions-Policy"
require_header "X-Content-Type-Options"
require_header "Referrer-Policy"

csp="$(awk '/^content-security-policy:/ { sub(/^[^:]*:[[:space:]]*/, ""); print }' <<<"$headers_lower")"
for directive in \
  "default-src 'self'" \
  "script-src 'self' https://telegram.org" \
  "style-src 'self' 'unsafe-inline'" \
  "connect-src 'self' https://api.telegram.org" \
  "frame-src 'self' https://telegram.org https://web.telegram.org https://*.telegram.org" \
  "frame-ancestors 'self' https://telegram.org https://web.telegram.org https://*.telegram.org" \
  "object-src 'none'" \
  "base-uri 'self'" \
  "form-action 'self'"; do
  if ! grep -Fq "$directive" <<<"$csp"; then
    echo "В CSP отсутствует директива: ${directive}" >&2
    exit 1
  fi
done

if grep -qi "script-src[^;]*'unsafe-inline'" <<<"$csp"; then
  echo "CSP не должен разрешать inline-скрипты (script-src 'unsafe-inline')." >&2
  exit 1
fi

permissions="$(awk '/^permissions-policy:/ { sub(/^[^:]*:[[:space:]]*/, ""); print }' <<<"$headers_lower")"
for policy in "camera=()" "microphone=()" "geolocation=()"; do
  if ! grep -Fq "$policy" <<<"$permissions"; then
    echo "В Permissions-Policy отсутствует: ${policy}" >&2
    exit 1
  fi
done

echo "Security-заголовки ${WEB_URL} в порядке."

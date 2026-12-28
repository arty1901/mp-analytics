#!/usr/bin/env bash
set -euo pipefail

WEB_URL="${1:-http://localhost:4200}"
WEB_URL="${WEB_URL%/}"

if ! headers="$(curl -fsSI "${WEB_URL}/" | tr -d '\r')"; then
  echo "Не удалось получить заголовки от ${WEB_URL}/." >&2
  exit 1
fi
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

# Несколько заголовков CSP объединяем через ';' — директивы разных заголовков
# складываются по И в браузере, но для проверки нам важен каждый токен.
csp="$(awk '/^content-security-policy:/ { sub(/^[^:]*:[[:space:]]*/, ""); print }' <<<"$headers_lower" | paste -sd ';' -)"
if [[ -z "$csp" ]]; then
  echo "Пустой Content-Security-Policy от ${WEB_URL}/." >&2
  exit 1
fi

# Проверяет наличие точного токена (без подстрок) в конкретной директиве CSP.
csp_has_token() {
  local directive="$1"
  local token="$2"
  awk -v directive="$directive" -v token="$token" '
    BEGIN { RS = ";"; found = 0 }
    {
      gsub(/^[[:space:]]+|[[:space:]]+$/, "")
      if ($0 == "") next
      n = split($0, parts, /[[:space:]]+/)
      if (parts[1] != directive) next
      for (i = 2; i <= n; i++) {
        if (parts[i] == token) { found = 1; break }
      }
    }
    END { exit(found ? 0 : 1) }
  ' <<<"$csp"
}

require_csp_token() {
  local directive="$1"
  local token="$2"
  if ! csp_has_token "$directive" "$token"; then
    echo "В CSP отсутствует директива ${directive} с токеном ${token}." >&2
    exit 1
  fi
}

require_csp_token "default-src" "'self'"
require_csp_token "script-src" "'self'"
require_csp_token "script-src" "https://telegram.org"
require_csp_token "style-src" "'self'"
require_csp_token "style-src" "'unsafe-inline'"
require_csp_token "connect-src" "'self'"
require_csp_token "connect-src" "https://api.telegram.org"
require_csp_token "frame-src" "'self'"
require_csp_token "frame-src" "https://telegram.org"
require_csp_token "frame-src" "https://web.telegram.org"
require_csp_token "frame-src" "https://*.telegram.org"
require_csp_token "frame-ancestors" "'self'"
require_csp_token "frame-ancestors" "https://telegram.org"
require_csp_token "frame-ancestors" "https://web.telegram.org"
require_csp_token "frame-ancestors" "https://*.telegram.org"
require_csp_token "object-src" "'none'"
require_csp_token "base-uri" "'self'"
require_csp_token "form-action" "'self'"

for script_directive in "script-src" "script-src-elem"; do
  if csp_has_token "$script_directive" "'unsafe-inline'"; then
    echo "CSP не должен разрешать inline-скрипты (${script_directive} 'unsafe-inline')." >&2
    exit 1
  fi
done

permissions="$(awk '/^permissions-policy:/ { sub(/^[^:]*:[[:space:]]*/, ""); print }' <<<"$headers_lower" | paste -sd ',' -)"
permissions_has() {
  local want="$1"
  awk -v want="$want" '
    BEGIN { RS = ","; found = 0 }
    {
      gsub(/^[[:space:]]+|[[:space:]]+$/, "")
      if ($0 == want) found = 1
    }
    END { exit(found ? 0 : 1) }
  ' <<<"$permissions"
}

for policy in "camera=()" "microphone=()" "geolocation=()"; do
  if ! permissions_has "$policy"; then
    echo "В Permissions-Policy отсутствует: ${policy}" >&2
    exit 1
  fi
done

echo "Security-заголовки ${WEB_URL} в порядке."

#!/usr/bin/env bash
# Post-deployment checks against the public URL. Fails the pipeline when the release is not healthy.
set -euo pipefail
base="${1:?usage: health-check.sh https://host}"
check() {
  local path="$1" expect="$2"
  for i in $(seq 1 30); do
    code="$(curl -s -o /tmp/body -w '%{http_code}' "${base}${path}" || true)"
    if [ "$code" = "$expect" ]; then echo "OK   ${path} -> ${code}"; return 0; fi
    sleep 5
  done
  echo "FAIL ${path} -> ${code} (expected ${expect})"; cat /tmp/body || true; return 1
}
check /health/live 200
check /health/ready 200
check / 200
check /manifest.webmanifest 200
check /api/v1/auth/me 401          # API reachable and protected
curl -sI "${base}/" | grep -qi '^strict-transport-security' && echo "OK   HSTS" || { echo "FAIL HSTS header missing"; exit 1; }
curl -sI "${base}/" | grep -qi "^content-security-policy" && echo "OK   CSP" || { echo "FAIL CSP header missing"; exit 1; }

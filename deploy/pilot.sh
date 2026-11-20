#!/usr/bin/env bash
set -euo pipefail
umask 077
[[ -t 0 && -t 1 ]] || { echo "Use your private VPS terminal."; exit 1; }
release=$(cd "$(dirname "$0")" && pwd -P)
root=$(cd "$release/../.." && pwd -P)
export QR_ROOT="$root"
exec 9>"$root/deploy.lock"
flock -w 180 9
cd "$root/current"
base=(docker compose --env-file "$root/.env" --env-file release.env)
file=(-f compose.yml)
live="$root/pilot.env"
case "${1:-}" in
    stop)
        "${base[@]}" "${file[@]}" up -d --no-deps api
        "${base[@]}" "${file[@]}" stop testing
        rm -f -- "$live"
        echo "Remote test access is off."
        exit 0 ;;
    start) ;;
    *) echo "Usage: bash ./pilot.sh start|stop"; exit 2 ;;
esac
if [[ -s "$live" ]]; then
    expiry=$(sed -n 's/^TESTING_ENDS_AT=//p' "$live")
    if [[ $(date -ud "$expiry" +%s) -gt $(date -u +%s) ]]; then
        echo "A pilot is already active. To replace both invitations, stop it first."; exit 1
    fi
fi
customer=$(openssl rand -hex 10)
rider=$(openssl rand -hex 10)
expires=$(date -ud '+7 days' +%Y-%m-%dT%H:%M:%SZ)
pending=$(mktemp "$root/.pilot.XXXXXXXX")
rollback() {
    rm -f -- "$pending"
    "${base[@]}" "${file[@]}" up -d --no-deps api >/dev/null || true
    "${base[@]}" "${file[@]}" stop testing >/dev/null || true
}
trap rollback EXIT
{
    echo TESTING_ENABLED=true
    echo "TESTING_ENDS_AT=$expires"
    printf 'TESTING_CUSTOMER_HASH=%s\n' "$(printf %s "$customer" | sha256sum | cut -d' ' -f1)"
    printf 'TESTING_RIDER_HASH=%s\n' "$(printf %s "$rider" | sha256sum | cut -d' ' -f1)"
} > "$pending"
pilot=("${base[@]}" --env-file "$pending" "${file[@]}")
"${pilot[@]}" up -d --no-deps testing api
curl -fsS --retry 20 --retry-all-errors --retry-delay 2 --max-time 8 \
    -H 'Host: ride.sarpadi.com' -H 'X-Forwarded-Proto: https' http://127.0.0.1:5291/testing/api/info \
    | python3 -c 'import json, sys; assert json.load(sys.stdin)["development"] is True'
mv -f -- "$pending" "$live"
trap - EXIT
printf '\nCustomer test code: %s\nRider test code: %s\nExpires (UTC): %s\n' "$customer" "$rider" "$expires"
python3 - "$live" <<'PY'
import hashlib
import hmac
import sys
from pathlib import Path
values = dict(line.split("=", 1) for line in Path(sys.argv[1]).read_text().splitlines())
key = bytes.fromhex(values["TESTING_CUSTOMER_HASH"] + values["TESTING_RIDER_HASH"])
share = hmac.new(key, b"QuettaRide/pilot-share/v1", hashlib.sha256).hexdigest()
print("Share this test page: https://ride.sarpadi.com/test#" + share)
PY

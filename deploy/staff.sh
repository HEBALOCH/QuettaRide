#!/usr/bin/env bash
set -euo pipefail
[[ -t 0 && -t 1 ]] || { echo "Use a private interactive terminal."; exit 1; }
release=$(cd "$(dirname "$0")" && pwd -P)
export QR_ROOT=$(cd "$release/../.." && pwd)
compose=(docker compose --env-file "$QR_ROOT/.env" --env-file "$release/release.env" -f "$release/compose.yml")
read -rp "Staff username: " Bootstrap__User
export Bootstrap__User
case "${1:-}" in
    bootstrap)
        read -rsp "New administrator password: " Bootstrap__Password; echo
        export Bootstrap__Password
        "${compose[@]}" run --rm --no-deps -e Bootstrap__User -e Bootstrap__Password api --bootstrap
        unset Bootstrap__Password
        ;;
    enroll) ;;
    *) echo "Usage: staff.sh bootstrap|enroll"; exit 2 ;;
esac
"${compose[@]}" run --rm --no-deps -e Bootstrap__User api --enroll-mfa

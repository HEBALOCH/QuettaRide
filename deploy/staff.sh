#!/usr/bin/env bash
set -euo pipefail
[[ -t 0 && -t 1 ]] || { echo "Use a private interactive terminal."; exit 1; }
release=$(cd "$(dirname "$0")" && pwd -P)
export QR_ROOT=$(cd "$release/../.." && pwd)
compose=(docker compose --env-file "$QR_ROOT/.env" --env-file "$release/release.env" -f "$release/compose.yml")
cd "$release"
if [[ "${1:-}" == reset-password && -n "${2:-}" ]]; then
    Bootstrap__User=$2
else
    read -rp "Staff username: " Bootstrap__User
fi
export Bootstrap__User
case "${1:-}" in
    bootstrap)
        read -rsp "New administrator password: " Bootstrap__Password; echo
        export Bootstrap__Password
        "${compose[@]}" run --rm --no-deps -e Bootstrap__User -e Bootstrap__Password api --bootstrap
        unset Bootstrap__Password
        ;;
    reset-password)
        # Keep the generated credential out of Docker arguments, environment, and logs.
        random_part=$(openssl rand -base64 18)
        password="Aa1!${random_part}"
        printf '%s\n' "$password" | "${compose[@]}" run --rm -T --no-deps -e Bootstrap__User api --reset-staff-password
        printf '\nUsername: %s\nPassword: %s\n' "$Bootstrap__User" "$password"
        exit 0
        ;;
    enroll) ;;
    *) echo "Usage: staff.sh bootstrap|enroll|reset-password [username]"; exit 2 ;;
esac
"${compose[@]}" run --rm --no-deps -e Bootstrap__User api --enroll-mfa

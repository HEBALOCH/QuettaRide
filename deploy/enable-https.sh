#!/usr/bin/env bash
set -euo pipefail
[[ $EUID == 0 ]] || { echo "Run as root to configure this Nginx site."; exit 1; }
dir=$(cd "$(dirname "$0")" && pwd)
site=/etc/nginx/sites-available/quetta-ride
enabled=/etc/nginx/sites-enabled/quetta-ride
cert=/etc/letsencrypt/live/ride.sarpadi.com
if [[ -e "$site" ]] && ! grep -Fxq '# Managed by Quetta Ride' "$site"; then
    echo "The site path already contains an unmanaged configuration."; exit 1
fi
if [[ -L "$enabled" && $(readlink -f "$enabled") != "$site" ]] || [[ -e "$enabled" && ! -L "$enabled" ]]; then
    echo "The enabled site path belongs to another configuration."; exit 1
fi
for other in /etc/nginx/sites-enabled/* /etc/nginx/conf.d/*.conf; do
    [[ -f "$other" && "$other" != "$enabled" ]] || continue
    if grep -Eq 'server_name[^;]*[[:space:]]ride\.sarpadi\.com([[:space:]]|;)' "$other"; then
        echo "ride.sarpadi.com is already configured in $other"; exit 1
    fi
done
nginx -t
scratch=$(mktemp -d)
trap 'rm -f "$scratch/site" "$scratch/new"; rmdir "$scratch"' EXIT
was_enabled=false
[[ ! -L "$enabled" ]] || was_enabled=true
[[ ! -f "$site" ]] || cp "$site" "$scratch/site"
activate() {
    install -m 0644 "$scratch/new" "$site"
    [[ -L "$enabled" ]] || ln -s "$site" "$enabled"
    if nginx -t && systemctl reload nginx; then return; fi
    [[ $was_enabled == true ]] || rm -f "$enabled"
    if [[ -f "$scratch/site" ]]; then cp "$scratch/site" "$site"; else rm -f "$site"; fi
    nginx -t && systemctl reload nginx
    return 1
}
install -d -m 0755 /var/www/quetta-ride-acme
if [[ ! -s "$cert/fullchain.pem" || ! -s "$cert/privkey.pem" ]]; then
    cat > "$scratch/new" <<'NGINX'
# Managed by Quetta Ride
server {
    listen 80;
    server_name ride.sarpadi.com;
    location ^~ /.well-known/acme-challenge/ { root /var/www/quetta-ride-acme; }
    location / { return 503; }
}
NGINX
    activate
    certbot certonly --non-interactive --webroot -w /var/www/quetta-ride-acme -d ride.sarpadi.com
fi
{
    echo '# Managed by Quetta Ride'
    echo 'map $http_upgrade $quetta_ride_connection { default upgrade; "" close; }'
    cat "$dir/ride.nginx.conf"
} > "$scratch/new"
activate
systemctl enable --now certbot.timer
install -d /etc/letsencrypt/renewal-hooks/deploy
printf '#!/bin/sh\nnginx -t && systemctl reload nginx\n' > /etc/letsencrypt/renewal-hooks/deploy/quetta-ride-reload
chmod 0755 /etc/letsencrypt/renewal-hooks/deploy/quetta-ride-reload

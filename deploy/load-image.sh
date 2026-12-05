#!/usr/bin/env bash
# Load api.tar.gz from this release directory into the local Docker.
# The archive must be a real file. Piping it into docker load made containerd
# drop the ingest blob (rename: no such file or directory).
set -euo pipefail
cd "$(dirname "$0")"
echo "Disk before image load"
df -h /
docker system df || true
gzip -t api.tar.gz
echo "Archive $(wc -c < api.tar.gz) bytes"
docker image prune -f >/dev/null 2>&1 || true
docker image prune -af --filter "until=72h" >/dev/null 2>&1 || true
docker builder prune -af >/dev/null 2>&1 || true
need=$(gzip -l api.tar.gz | awk 'NR==2 {print $2}')
avail=$(df -B1 / | awk 'NR==2 {print $4}')
echo "Uncompressed $need bytes, free $avail"
if [[ "$avail" -lt $((need + 800000000)) ]]; then
  echo "Disk is tight. Removing unused images, keeping the ones containers are using."
  docker image prune -af >/dev/null 2>&1 || true
  docker builder prune -af >/dev/null 2>&1 || true
  avail=$(df -B1 / | awk 'NR==2 {print $4}')
  echo "Free after prune $avail"
fi
ok=0
for attempt in 1 2 3; do
  echo "Loading image from file, attempt $attempt"
  rm -f api.tar
  if gzip -dc api.tar.gz > api.tar && docker load --input api.tar; then
    ok=1
    break
  fi
  echo "Image load failed"
  rm -f api.tar
  docker image prune -f >/dev/null 2>&1 || true
  sleep 15
done
rm -f api.tar api.tar.gz
[[ $ok -eq 1 ]]

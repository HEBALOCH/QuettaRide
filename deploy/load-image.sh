#!/usr/bin/env bash
# Load api.tar.gz from this release directory into the local Docker.
# The archive must be a real file. Piping it into docker load made containerd
# drop the ingest blob (rename: no such file or directory).
# Each load is capped. A stuck load used to sit for more than an hour, the
# deploy job then failed, and the Android apps were never built.
set -euo pipefail
cd "$(dirname "$0")"
echo "Disk before image load"
df -h /
docker system df || true
gzip -t api.tar.gz
echo "Archive $(wc -c < api.tar.gz) bytes"
# Drop unused API images first. The running container keeps its own image.
docker images 'quetta-ride-api' --format '{{.ID}}' | sort -u | while read -r id; do
  if [[ -z "$(docker ps -aq --filter "ancestor=$id")" ]]; then
    docker rmi "$id" >/dev/null 2>&1 || true
  fi
done
docker image prune -f >/dev/null 2>&1 || true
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
if [[ "$avail" -lt $((need + 400000000)) ]]; then
  echo "Not enough disk to load the image ($avail free). Stopping now instead of retrying for an hour."
  exit 1
fi
ok=0
for attempt in 1 2; do
  echo "Loading image from file, attempt $attempt"
  rm -f api.tar
  if command -v timeout >/dev/null 2>&1; then
    load=(timeout --signal=KILL 6m docker load --input api.tar)
  else
    load=(docker load --input api.tar)
  fi
  if gzip -dc api.tar.gz > api.tar && "${load[@]}"; then
    ok=1
    break
  fi
  echo "Image load failed on attempt $attempt"
  rm -f api.tar
  docker image prune -f >/dev/null 2>&1 || true
  sleep 5
done
rm -f api.tar api.tar.gz
[[ $ok -eq 1 ]]

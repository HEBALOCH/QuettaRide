#!/usr/bin/env bash
set -euo pipefail
umask 077
[[ "$VPS_HOST" =~ ^[a-zA-Z0-9][a-zA-Z0-9.-]*$ && "$GITHUB_SHA" =~ ^[a-f0-9]{40}$ ]]
install -d -m 700 ~/.ssh
python3 .github/scripts/prepare_ssh_key.py
unset SSH_KEY
if [[ -n "$KNOWN_HOSTS" ]]; then
    printf '%s\n' "$KNOWN_HOSTS" > ~/.ssh/known_hosts
else
    cp deploy/vps-known-hosts ~/.ssh/known_hosts
fi
remote=(ssh -o StrictHostKeyChecking=yes -o BatchMode=yes -o ConnectTimeout=15 "deploy@$VPS_HOST")
private=$(mktemp -d)
trap 'rm -rf -- "$private"' EXIT
identity="$private/identity"
packages="$private/packages"
mkdir "$identity" "$packages"
# Keep the first production signing identity across all app updates.
# A hard link publishes the complete archive exactly once, even on retries.
state=$("${remote[@]}" 'set -eu; cd ~/quetta-ride; install -d -m 700 android-signing; if test -s android-signing/identity.tgz; then echo existing; elif test -e android-signing/identity.tgz || test -e android-signing/published; then exit 1; else echo first; fi')
if [[ "$state" == first ]]; then
    openssl rand -hex 32 > "$identity/password"
    keytool -genkeypair -alias quettaride -keystore "$identity/release.p12" -storetype PKCS12 \
        -storepass:file "$identity/password" -keyalg RSA -keysize 3072 -validity 10000 \
        -dname 'CN=Quetta Ride Android Release'
    tar -C "$identity" -czf - release.p12 password | "${remote[@]}" 'set -eu; umask 077; cd ~/quetta-ride/android-signing; f=$(mktemp .identity.XXXXXX); trap '\''rm -f "$f"'\'' EXIT; cat > "$f"; ln "$f" identity.tgz || test -s identity.tgz'
fi
"${remote[@]}" 'cat ~/quetta-ride/android-signing/identity.tgz' | tar -C "$identity" -xzf -
build_tools=$(find "$ANDROID_HOME/build-tools" -maxdepth 1 -mindepth 1 -type d -name '[0-9]*' | sort -V | tail -1)
id_suffix=
file_suffix=
release_dir=mobile-releases
if [[ ${APK_FLAVOR:-production} == test ]]; then
    id_suffix=.test
    file_suffix=-Test
    release_dir=mobile-test-releases
fi
for app in Customer Partner; do
    label=$app
    [[ "$app" != Partner ]] || label=Rider
    source="src/QuettaRide.$app/bin/Release/net10.0-android/pk.quettaride.${app,,}${id_suffix}.apk"
    if [[ ! -f "$source" ]]; then
        source=$(find "src/QuettaRide.$app/bin/Release" -type f -name "pk.quettaride.${app,,}${id_suffix}*.apk" ! -name '*Signed*' | head -1 || true)
    fi
    if [[ ! -f "${source:-}" ]]; then
        echo "::error::Could not find the built $app package."
        find "src/QuettaRide.$app/bin" -name '*.apk' -print || true
        exit 1
    fi
    out="$packages/QuettaRide-$label$file_suffix.apk"
    "$build_tools/zipalign" -P 16 -f 4 "$source" "$private/aligned.apk"
    "$build_tools/apksigner" sign --ks "$identity/release.p12" --ks-key-alias quettaride \
        --ks-pass "file:$identity/password" --out "$out" "$private/aligned.apk"
    "$build_tools/apksigner" verify --verbose --print-certs "$out"
    "$build_tools/zipalign" -c -P 16 4 "$out"
    manifest=$("$build_tools/aapt" dump badging "$out")
    grep -F "package: name='pk.quettaride.${app,,}${id_suffix}'" <<< "$manifest"
    if grep -q '^application-debuggable' <<< "$manifest"; then exit 1; fi
done
(cd "$packages" && sha256sum QuettaRide-*.apk > SHA256SUMS)
# The API reads only the two named APKs. The underlying Docker volume survives deployment.
release="${GITHUB_SHA}-${GITHUB_RUN_ID}-${GITHUB_RUN_ATTEMPT}-${APK_FLAVOR:-production}"
echo "Clearing unused images so the apps can be saved"
timeout 4m "${remote[@]}" 'docker image prune -af >/dev/null 2>&1 || true; df -h /' || true
cid=$("${remote[@]}" "docker ps -q --filter label=com.docker.compose.project=quettaride --filter label=com.docker.compose.service=api | head -1")
if [[ -z "$cid" ]]; then
    echo "::error::The API container is not running, so the apps cannot be published."
    "${remote[@]}" "docker ps -a" || true
    exit 1
fi
tar -C "$packages" -cf - "QuettaRide-Customer$file_suffix.apk" "QuettaRide-Rider$file_suffix.apk" SHA256SUMS | "${remote[@]}" "set -eu; docker exec -i '$cid' sh -eu -c 'umask 077; mkdir -p /var/lib/quetta-ride/$release_dir; cd /var/lib/quetta-ride/$release_dir; mkdir $release; cd $release; tar -xf -; sha256sum -c SHA256SUMS; cd ..; ln -s $release next-$release; mv -Tf next-$release current'; touch ~/quetta-ride/android-signing/published"
# The backend deployment may still be rolling out the public routes on the first run.
for apk in "QuettaRide-Customer$file_suffix.apk" "QuettaRide-Rider$file_suffix.apk"; do
    url="https://ride.sarpadi.com/downloads/$apk"
    curl -fsSL --retry 60 --retry-delay 15 --retry-all-errors --max-time 120 "$url" -o "$private/download.apk"
    cmp "$private/download.apk" "$packages/$apk"
    echo "Verified $url"
done

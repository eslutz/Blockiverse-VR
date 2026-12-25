#!/usr/bin/env bash
# Print the package ID, version, permissions, signer and SHA-256 of each APK. Reads files only.
# Usage: ANDROID_PLAYER=<.../PlaybackEngines/AndroidPlayer> apk-identity.sh <apk>...
set -euo pipefail
: "${ANDROID_PLAYER:?Set ANDROID_PLAYER to the AndroidPlayer folder of the pinned Unity editor.}"
tools=$(ls -d "$ANDROID_PLAYER/SDK/build-tools/"* | tail -1)
export JAVA_HOME="$ANDROID_PLAYER/OpenJDK"
native() { cygpath -w "$1" 2>/dev/null || echo "$1"; }
for apk in "$@"; do
  echo "== $(basename "$apk") $(sha256sum "$apk" | cut -c1-64 | tr -d '\\')"
  "$tools/aapt" dump badging "$(native "$apk")" | tr -d '\r' | grep -E '^package|^uses-permission:|^application-label:|debuggable' | cut -c1-140
  "$JAVA_HOME/bin/java" -jar "$tools/lib/apksigner.jar" verify --print-certs "$(native "$apk")" | grep -i 'SHA-256 digest' | head -1
done

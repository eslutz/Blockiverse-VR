#!/usr/bin/env bash
# Offline only. No physical headset, SDK tools or APKs.
set -euo pipefail
cd "$(dirname "$0")"
mkdir -p ../../TestResults/Diagnostics
fixture=$(mktemp -d ../../TestResults/Diagnostics/Preflight.XXXXXX)
fixture=$(cd "$fixture" && pwd)
printf 'fixture' > "$fixture/sample"
export MATCH=$(sha256sum "$fixture/sample" | cut -d' ' -f1)
export CALLS="$fixture/calls"
cat > "$fixture/mock" <<'MOCK'
#!/usr/bin/env bash
[[ "$1 $2 $3" == "-s TEST shell" ]] || exit 2
echo "$4" >> "$CALLS"
case "$4" in
  "pm path "*) echo 'package:/app/base.apk' ;;
  "sha256sum /app/base.apk") if [ "$FIXTURE_MODE" = wrong ]; then echo wrong; else echo "$MATCH"; fi ;;
  "dumpsys vrpowermanager")
    echo 'Virtual proximity state: DISABLED'
    echo 'State: HEADSET_UNMOUNTED'
    echo 'LastEvent: PROX_OFF' ;;
  "dumpsys activity activities") if [ "$FIXTURE_MODE" = guardian ]; then echo 'topResumedActivity GuardianDialogActivity'; fi ;;
  "dumpsys tracking") echo 'MapTrackingStatus : MapTracking'; echo 'HMD tracking 6DoF -> 3DoF' ;;
esac
MOCK
chmod +x "$fixture/mock"
for mode in wrong guardian lost; do
  code=0
  FIXTURE_MODE=$mode bash quest-measure.sh --serial TEST --adb "$fixture/mock" --apk "$fixture/sample" \
    --out "$fixture" --label "$mode" || code=$?
  expected=10
  if [ "$mode" = wrong ]; then expected=3; fi
  [ "$code" = "$expected" ] || exit 1
done
before=$(wc -l < "$CALLS")
for label in guardian '../escape'; do
  code=0
  bash quest-measure.sh --serial TEST --adb "$fixture/mock" --apk "$fixture/sample" \
    --out "$fixture" --label "$label" || code=$?
  [ "$code" = 2 ] || exit 1
done
[ "$(wc -l < "$CALLS")" = "$before" ] || exit 1
if grep -E 'install|start|force-stop|run-as' "$CALLS"; then exit 1; fi
echo "Mismatched APK, Guardian and tracking-loss checks passed."

#!/usr/bin/env bash
# Run the review route once on an unattended headset and collect its receipt and runtime log.
#
# This turns the proximity sensor off while it runs, so get the owner's approval for each run. The
# sensor is turned back on and the app closed on every exit. Only the review package is installed,
# with a plain update. Every other Blockiverse package on the headset is hashed before and after.
# Do not start Unity on this PC meanwhile: it can restart adb, which cuts the log short.
# It never dismisses a headset message and never retries after one.
#
# Usage: quest-measure.sh --serial <serial> --adb <adb> --apk <review.apk> --out <folder> --label <name>
#                         [--mode timing|stages|probe|scenarios] [--seed 6401] [--ready-seconds 900]
#                         [--settle-seconds 40] [--coarse <chunks>] [--resolution fixed]
# Exit codes: 2 usage, 3 wrong package or build, 4 headset in use, 5 no start, 6 route incomplete,
#             10 the headset needs its wearer.
set -uo pipefail
export MSYS_NO_PATHCONV=1
SERIAL= ADB= APK= OUT= LABEL= MODE=timing SEED=6401 READY=900 SETTLE=40 COARSE= RESOLUTION=
while [ $# -gt 1 ]; do
  case "$1" in
    --serial) SERIAL=$2 ;; --adb) ADB=$2 ;; --apk) APK=$2 ;; --out) OUT=$2 ;; --label) LABEL=$2 ;;
    --mode) MODE=$2 ;; --seed) SEED=$2 ;; --coarse) COARSE=$2 ;; --resolution) RESOLUTION=$2 ;; --ready-seconds) READY=$2 ;; --settle-seconds) SETTLE=$2 ;;
    *) echo "Unknown option $1" >&2; exit 2 ;;
  esac; shift 2
done
[ -n "$SERIAL" ] && [ -x "$ADB" ] && [ -f "$APK" ] && [ -n "$OUT" ] && [ -n "$LABEL" ] || { sed -n '2,15p' "$0"; exit 2; }
case "$MODE" in timing|stages|probe|scenarios) ;; *) echo "Unknown mode $MODE" >&2; exit 2 ;; esac
case "$RESOLUTION" in ''|fixed) ;; *) echo "Unknown resolution $RESOLUTION" >&2; exit 2 ;; esac
ROOT=$(cd "$(dirname "$0")/../.." && pwd)
P=dev.ericslutz.blockiversevr.review FAMILY=dev.ericslutz.blockiversevr
mkdir -p "$OUT"; OUT=$(cd "$OUT" && pwd)
[ -e "$OUT/$LABEL.json" ] && { echo "Label already used."; exit 2; }
native() { cygpath -m "$1" 2>/dev/null || echo "$1"; }
# PowerShell needs a Windows path here, and Git Bash runs one just as well.
ADB=$(native "$ADB")
q() { "$ADB" -s "$SERIAL" shell "$*" </dev/null 2>&1 | tr -d '\r'; }
installed() { q sha256sum "$(q pm path "$1" | sed 's/package://')" | cut -d' ' -f1; }
others() { for p in $(q pm list packages | sed 's/package://' | grep "^$FAMILY" | grep -vx "$P" | sort); do echo "$p $(installed "$p")"; done; }
state() { echo "== $1 $(date +%T)"; q dumpsys vrpowermanager | grep -E '^State:|Virtual prox|LastEvent'
  q dumpsys battery | grep -E ' level| temperature'; q dumpsys thermalservice | grep -m1 'Thermal Status'; }
# The last change of tracking mode the headset remembers, but only while it is following its map.
tracking() { q dumpsys tracking | awk '/^MapTrackingStatus : MapTracking$/ { map = 1 }
  match($0, /HMD tracking [36]DoF -> [36]DoF/) { last = tolower(substr($0, RSTART + RLENGTH - 4, 4)) } END { if (map) print last }'; }
route() { pwsh -NoProfile -File "$(native "$ROOT/scripts/unity/quest-review-route.ps1")" "$@" -AdbPath "$ADB" -Serial "$SERIAL"; }
LOGPID=
finish() {
  q am force-stop $P
  [ -n "$LOGPID" ] && kill "$LOGPID" 2>/dev/null
  LOGPID=
  hzdb --device "$SERIAL" device proximity enable | tail -1
  [ -n "${BEFORE:-}" ] && { [ "$(others)" = "$BEFORE" ] && echo "Other Blockiverse packages unchanged." || echo "WARNING: another Blockiverse package changed."; }
}
WANT=$(sha256sum "$APK" | cut -d' ' -f1 | tr -d '\\')
BEFORE=$(others); echo "$BEFORE"
[ -n "$(q pidof $P)" ] && { echo "STOP: the review app is running. It was left alone."; exit 4; }
[ "$(installed $P)" = "$WANT" ] || "$ADB" -s "$SERIAL" install -r "$(native "$APK")" </dev/null | tail -1
[ "$(installed $P)" = "$WANT" ] || { echo "STOP: the review build was not installed."; exit 3; }
[ "$(others)" = "$BEFORE" ] || { echo "STOP: another Blockiverse package changed."; exit 3; }
sleep 45
state before > "$OUT/$LABEL.device.txt"
grep -q 'LastEvent: PROX_OFF' "$OUT/$LABEL.device.txt" && ! grep -q 'State: HEADSET_MOUNTED' "$OUT/$LABEL.device.txt" ||
  { cat "$OUT/$LABEL.device.txt"; echo "STOP: the headset does not read as off-head."; exit 4; }
SINCE=$(q "date '+%m-%d %H:%M:%S.000'")
trap finish EXIT
trap 'exit 130' INT TERM
hzdb --device "$SERIAL" device proximity disable | tail -1
# After sleep the headset finds its place in the room and closes its own boundary message.
ok=0; began=$SECONDS; dof= message=
while [ $((SECONDS - began)) -lt "$READY" ]; do
  sleep 5
  message=$(q "dumpsys activity activities | grep topResumedActivity" | grep -oE 'GuardianDialogActivity|LaunchCheck[A-Za-z0-9]*' | sort -u | tr '\n' ' ')
  dof=$("$ADB" -s "$SERIAL" logcat -d -T "$SINCE" </dev/null 2>/dev/null | tr -d '\r' | grep -oE 'HMD Tracking switching to [36]dof' | tail -1)
  # A headset that is still awake from the run before never switches, so it logs nothing. Ask it.
  [ -n "$dof" ] || dof=$(tracking)
  if [ -z "$message" ] && [ "${dof##* }" = 6dof ]; then ok=$((ok + 1)); [ $ok -ge 3 ] && break; else ok=0; fi
done
echo "Ready check $((SECONDS - began)) s: tracking '${dof##* }', message '${message:-none}'"
[ $ok -ge 3 ] || { echo "STOP: the headset needs its wearer."; exit 10; }
sleep "$SETTLE"
run() { grep -oE '"run":"[^"]*"' | head -1; }
WAS=$(q run-as $P cat files/review-6401.json | run)
ARGS=(-PresenceOverridden); [ "$MODE" = stages ] && ARGS+=(-ProfileStages); [ "$MODE" = probe ] && ARGS+=(-Probe); [ "$MODE" = scenarios ] && ARGS+=(-Scenarios)
[ "$SEED" = 6401 ] || ARGS+=(-Seed "$SEED")
[ -n "$COARSE" ] && ARGS+=(-CoarseChunks "$COARSE")
[ "$RESOLUTION" = fixed ] && ARGS+=(-FixedResolution)
SINCE=$(q "date '+%m-%d %H:%M:%S.000'")
route Start "${ARGS[@]}" || {
  why=$("$ADB" -s "$SERIAL" logcat -d -T "$SINCE" </dev/null 2>/dev/null | tr -d '\r' | grep -oE 'Launch is blocked because: [^.]*' | tail -1)
  echo "STOP: the app did not start. ${why:-}"; [ -n "$why" ] && exit 10; exit 5; }
"$ADB" -s "$SERIAL" logcat --pid="$(q pidof $P)" -T 5000 </dev/null > "$OUT/$LABEL.log" 2>/dev/null & LOGPID=$!
began=$SECONDS
while sleep 5; do
  at=$((SECONDS - began))
  end=$(grep -aoE '\[ReviewRoute\] (complete|failed:.*)' "$OUT/$LABEL.log" | tail -1)
  [ -n "$end" ] && { echo "$at s $end"; break; }
  kill -0 "$LOGPID" 2>/dev/null || { echo "The log stream ended. Something restarted adb on this PC, or the app closed."; break; }
  [ $at -ge 150 ] && ! grep -aq 'ReviewRoute\] running' "$OUT/$LABEL.log" && { echo "The route never began."; break; }
  [ $at -gt 900 ] && { echo "The route timed out."; break; }
done
sleep 2
JSON=$(q run-as $P cat files/review-6401.json)
printf '%s' "$JSON" > "$OUT/$LABEL.json"
[[ "$MODE" = stages || "$MODE" = scenarios ]] && "$ADB" -s "$SERIAL" exec-out run-as $P cat files/review-6401.frames.csv </dev/null > "$OUT/$LABEL.frames.csv"
q dumpsys meminfo $P | grep -E 'TOTAL PSS|Native Heap:|Graphics:' > "$OUT/$LABEL.mem.txt"
state after >> "$OUT/$LABEL.device.txt"
[ "$(echo "$JSON" | run)" = "$WAS" ] && { echo "STOP: the receipt is from an earlier run."; exit 6; }
echo "$JSON" | grep -q '"status":"complete"' || { echo "STOP: $(echo "$JSON" | grep -oE '"status":"[^"]*"' | head -1)"; exit 6; }
echo "$JSON" | grep -oE '"skipped":"[^"]+"' && echo "NOTE: that scenario was not measured."
echo "Complete: $OUT/$LABEL.json"

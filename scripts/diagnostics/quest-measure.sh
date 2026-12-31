#!/usr/bin/env bash
# Run the review route or an approved comma-separated batch on an unattended headset and collect its receipt and runtime log.
#
# After owner approval, measure only an already installed, hash-matched review APK.
# Installation is a separate operation. Desk mode requires separate, explicit approval.
# Do not start Unity on this PC meanwhile: it can restart adb, which cuts the log short.
# It never dismisses a headset message and never retries after one.
#
# Usage: quest-measure.sh --serial <serial> --adb <adb> --apk <review.apk> --out <folder> --label <name>
#                         [--mode timing|stages|probe|scenarios|dry-walk|dry-sprint|comparison|integrated|workloads] [--seed 6401]
#                         [--coarse <chunks>] [--resolution fixed] [--desk approved [--startup-wait approved]]
#                         [--app review|comparison] [--graphics trace] (scenarios or integrated only, diagnostic runs only)
# Exit codes: 2 usage, 3 wrong package or build, 4 headset in use, 5 no start, 6 route incomplete,
#             7 performance investigation or incomplete evidence, 10 the headset needs its wearer.
set -uo pipefail
export MSYS_NO_PATHCONV=1
SERIAL= ADB= APK= OUT= LABEL= MODE=timing SEED=6401 COARSE= RESOLUTION= DESK=no WAIT=no GRAPHICS=no APP=review
while [ $# -gt 1 ]; do
  case "$1" in
    --serial) SERIAL=$2 ;; --adb) ADB=$2 ;; --apk) APK=$2 ;; --out) OUT=$2 ;; --label) LABEL=$2 ;;
    --mode) MODE=$2 ;; --seed) SEED=$2 ;; --coarse) COARSE=$2 ;; --resolution) RESOLUTION=$2 ;;
    --desk) [ "$2" = approved ] || exit 2; DESK=approved ;;
    --startup-wait) [ "$2" = approved ] || exit 2; WAIT=approved ;;
    --graphics) [ "$2" = trace ] || exit 2; GRAPHICS=trace ;;
    --app) case "$2" in review|comparison) APP=$2 ;; *) echo "Use --app review or --app comparison." >&2; exit 2 ;; esac ;;
    *) echo "Unknown option $1" >&2; exit 2 ;;
  esac; shift 2
done
[ $# -eq 0 ] && [ -n "$SERIAL" ] && [ -x "$ADB" ] && [ -f "$APK" ] && [ -n "$OUT" ] && [ -n "$LABEL" ] || { sed -n '2,15p' "$0"; exit 2; }
[ "$WAIT" = no ] || [ "$DESK" = approved ] || exit 2
[[ "$GRAPHICS" = no || "$MODE" = scenarios || "$MODE" = integrated ]] || exit 2
[[ "$MODE" =~ ^[a-z-]+(,[a-z-]+)*$ ]] || exit 2
IFS=, read -ra modes <<< "$MODE"
prefix=$LABEL
select_label() {
  LABEL=$prefix
  if (( ${#modes[@]} > 1 )); then LABEL="$prefix-$1"; fi
}
if (( ${#modes[@]} > 1 )); then
  [ "$DESK" = approved ] || exit 2
  [ "$(printf '%s\n' "${modes[@]}" | sort -u | wc -l)" -eq "${#modes[@]}" ] || exit 2
fi
for MODE in "${modes[@]}"; do
case "$MODE" in timing|stages|probe|scenarios|dry-walk|dry-sprint|comparison|integrated|workloads) ;; *) echo "Unknown mode $MODE" >&2; exit 2 ;; esac
done
case "$RESOLUTION" in ''|fixed) ;; *) echo "Unknown resolution $RESOLUTION" >&2; exit 2 ;; esac
ROOT=$(cd "$(dirname "$0")/../.." && pwd)
FAMILY=dev.ericslutz.blockiversevr
P="$FAMILY.$APP"
[[ "$LABEL" =~ ^[A-Za-z0-9][A-Za-z0-9._-]*$ ]] || { echo "Use a simple label."; exit 2; }
mkdir -p "$OUT" && OUT=$(cd "$OUT" && pwd) || exit 2
for MODE in "${modes[@]}"; do
select_label "$MODE"
for ext in json device.txt log frames.csv mem.txt graphics.csv performance.md; do
  [ ! -e "$OUT/$LABEL.$ext" ] || { echo "Label already used. Keep the earlier evidence."; exit 2; }
done
done
select_label "${modes[0]}"
native() { cygpath -m "$1" 2>/dev/null || echo "$1"; }
# PowerShell needs a Windows path here, and Git Bash runs one just as well.
ADB=$(native "$ADB")
q() { "$ADB" -s "$SERIAL" shell "$*" </dev/null 2>&1 | tr -d '\r'; }
installed() { q sha256sum "$(q pm path "$1" | sed 's/package://')" | cut -d' ' -f1; }
others() { for p in $(q pm list packages | sed 's/package://' | grep "^$FAMILY" | grep -vx "$P" | sort); do echo "$p $(installed "$p")"; done; }
state() { echo "== $1 $(date +%T)"; q dumpsys vrpowermanager | grep -E '^State:|Virtual prox|LastEvent'
  q dumpsys battery | grep -E ' level| temperature'; q dumpsys thermalservice | grep -m1 'Thermal Status'; }
# Off-head standby can suspend the map while the last mode is still 6DoF.
# Only known startup states at idle Home can wait before first lock.
# Transition history can roll off while tracking is stable. Accept a live
# replacement only from the Hmd entry, timestamped against device uptime.
tracking() { q "dumpsys tracking && cat /proc/uptime" | awk '
  /^MapTrackingStatus : / { map = $3 }
  match($0, /HMD tracking [36]DoF -> [36]DoF/) { last = tolower(substr($0, RSTART + RLENGTH - 4, 4)) }
  /^[[:space:]]+Hmd:[[:space:]]*$/ {
    hmd = 1
    next
  }
  hmd {
    hmd = 0
    seen = 1
    stamp = $2
    valid = ($0 ~ /^[[:space:]]*Time: [0-9]+[.][0-9]+[[:space:]]+Tracking Level: 6DOF [(]PosTracked=1, PosValid=1, OrientTracked=1, OrientValid=1[)][[:space:]]+Valid: Yes[[:space:]]*$/)
  }
  END {
    fresh = valid && NF == 2 && $1 ~ /^[0-9]+[.][0-9]+$/ && stamp > 0 && $1 >= stamp && $1 - stamp < 1
    if (map == "MapTracking" && (last == "" || last == "6dof") && (seen ? fresh : last == "6dof")) print "6dof"
    else if (map == "NotTracking" || (map == "MapTracking" && last == "3dof" && !seen)) print "idle"
    else if (map != "MapTracking") print "map-unavailable"
    else if (last == "3dof") print "conflicting-mode"
    else if (!seen) print "no-pose"
    else if (!valid) print "invalid-pose"
    else print "stale-pose"
  }'; }
route() { pwsh -NoProfile -File "$(native "$ROOT/scripts/unity/quest-review-route.ps1")" "$@" -App "$APP" -AdbPath "$ADB" -Serial "$SERIAL"; }
LOGPID= RESTORE=0 STARTED=0
proximity() { hzdb --device "$SERIAL" device proximity "$@"; }
stop_review() {
  local result=0
  if [ "$STARTED" = 1 ]; then
    q am force-stop "$P" || result=10
    if [ "$(q "pidof $P || echo cold")" != cold ]; then
      echo "STOP: verify Review has stopped."
      result=10
    fi
  fi
  [ -n "$LOGPID" ] && kill "$LOGPID" 2>/dev/null
  LOGPID=
  STARTED=0
  return "$result"
}
finish() {
  local result=$?
  stop_review || result=10
  if [ "$RESTORE" = 1 ]; then
    proximity enable || result=10
    state restored >> "$OUT/$LABEL.device.txt"
    proximity status || result=10
    if ! q dumpsys vrpowermanager | grep -q 'Virtual proximity state: DISABLED'; then
      echo "STOP: verify normal proximity sensing on the device."
      result=10
    fi
  fi
  [ -n "${BEFORE:-}" ] && { [ "$(others)" = "$BEFORE" ] && echo "Other Blockiverse packages unchanged." || echo "WARNING: another Blockiverse package changed."; }
  # Score only after the app has stopped and normal sensing is restored.
  if [ "$result" = 0 ] && [ "$GRAPHICS" = no ]; then
    for mode in "${modes[@]}"; do
      [ "$mode" = integrated ] || continue
      select_label "$mode"
      "${QUEST_PYTHON:-python}" -B "$(native "$ROOT/scripts/diagnostics/quest_review.py")" \
        "$(native "$OUT/$LABEL.json")" --integrated --gate > "$OUT/$LABEL.performance.md" || result=7
      cat "$OUT/$LABEL.performance.md"
    done
  fi
  exit "$result"
}
WANT=$(sha256sum "$APK" | cut -d' ' -f1 | tr -d '\\')
BEFORE=$(others); echo "$BEFORE"
[ -n "$(q pidof $P)" ] && { echo "STOP: the review app is running. It was left alone."; exit 4; }
[[ "$WANT" =~ ^[0-9a-f]{64}$ ]] && [ "$(installed $P)" = "$WANT" ] ||
  { echo "STOP: the installed review APK must already match the supplied file."; exit 3; }
state before > "$OUT/$LABEL.device.txt"
acquiring=0 prompt=0 wait_open=0 initial_limit=30 woke=0
check_headset() {
  local state activity mode
  state=$(q dumpsys vrpowermanager) && activity=$(q dumpsys activity activities) ||
    { echo "STOP: headset state unavailable."; return 10; }
  if [ "$RESTORE" = 1 ]; then
    grep -q 'Virtual proximity state: CLOSE' <<< "$state" && grep -q 'State: HEADSET_MOUNTED' <<< "$state" &&
      [ $((SECONDS - began_override)) -lt 855 ] ||
      { echo "STOP: desk presence inactive or near expiry."; return 10; }
  else
    { grep -q '^State: HEADSET_UNMOUNTED$' <<< "$state" ||
      { [ "$DESK" = approved ] && grep -q '^State: STANDBY$' <<< "$state"; }; } &&
      grep -q 'LastEvent: PROX_OFF' <<< "$state" &&
      grep -q 'Virtual proximity state: DISABLED' <<< "$state" ||
      { echo "STOP: need an unworn headset with the real sensor active."; return 10; }
  fi
  activity=$(grep -E 'topResumedActivity|mResumedActivity|mFocusedApp' <<< "$activity")
  if [ "$DESK" = approved ] && [ "$RESTORE" = 0 ] && [ "$woke" = 0 ] &&
     grep -q '^State: STANDBY$' <<< "$state" && ! grep -Eq 'GuardianDialogActivity|LaunchCheck' <<< "$activity"; then
    woke=1
    wake_at=$SECONDS
    q input keyevent KEYCODE_WAKEUP || return 10
    while (( SECONDS - wake_at < 30 )); do
      sleep 1
      activity=$(q dumpsys activity activities) || return 10
      activity=$(grep -E 'topResumedActivity|mResumedActivity|mFocusedApp' <<< "$activity")
      if grep -Eq 'GuardianDialogActivity|LaunchCheck' <<< "$activity"; then echo "STOP: boundary at wake."; return 10; fi
      if grep -Eq '(topResumedActivity|mResumedActivity).*[^ ]+/[^ ]+' <<< "$activity"; then
        check_headset
        return $?
      fi
    done
    echo "STOP: wake timed out."; return 10
  fi
  grep -Eq '(topResumedActivity|mResumedActivity).*[^ ]+/[^ ]+' <<< "$activity" ||
    { echo "STOP: active headset application unknown."; return 10; }
  # A separately approved cold start can observe one initial system
  # screen. Never dismiss it, count it as ready or wait during gameplay.
  if grep -Eq 'GuardianDialogActivity|LaunchCheck' <<< "$activity"; then
    if [ "$wait_open" != 1 ] || [ $((SECONDS - began_override)) -ge 30 ]; then
      echo "STOP: headset boundary or launch check needs attention."; return 10
    fi
    if [ "$prompt" = 0 ]; then echo "Initial headset screen at $((SECONDS - began_override)) s. Waiting passively."; fi
    prompt=1
  elif [ "$prompt" = 1 ]; then
    if [ $((SECONDS - began_override)) -gt 30 ]; then echo "STOP: startup wait expired."; return 10; fi
    echo "Initial headset screen cleared at $((SECONDS - began_override)) s."
    prompt=0
    wait_open=0
  fi
  if [ "$DESK" = approved ] && [ "$RESTORE" = 0 ]; then
    grep -Eq '(topResumedActivity|mResumedActivity).*com.oculus.vrshell/' <<< "$activity" ||
      { echo "STOP: need idle Home."; return 10; }
  fi
  mode=$(tracking) || { echo "STOP: tracking service unavailable."; return 10; }
  # Keep only classifications, never positions or a raw tracking dump.
  # Distinguish a cold idle map from a loss after the first good sample.
  if [ "$STARTED" = 0 ] || [ "$mode" != 6dof ]; then
    printf 'tracking t=%ss mode=%s acquiring=%s presence=%s launched=%s\n' \
      "$SECONDS" "$mode" "$acquiring" "$RESTORE" "$STARTED" >> "$OUT/$LABEL.device.txt"
  fi
  if [ "$mode" = 6dof ]; then
    acquiring=0
    return 0
  fi
  # Home can publish a map before the first valid pose. Only wait until
  # first lock. RESTORE stays set throughout the batch, so a later loss
  # cannot restart acquisition or reset the shared wake deadline.
  if [ "$DESK" = approved ] && [ "$STARTED" = 0 ] &&
     { [ "$mode" = idle ] || { [ "$WAIT" = approved ] && [ "$mode" = invalid-pose ]; }; }; then
    if [ "$RESTORE" = 0 ]; then
      acquiring=1
      echo "Desk startup: initial $mode. Waiting for initial tracking after presence."
      return 0
    fi
    if [ "$acquiring" = 1 ] && [ $((SECONDS - began_override)) -lt "$initial_limit" ]; then return 0; fi
  fi
  echo "STOP: tracking unavailable ($mode)."
  return 10
}
check_headset || exit 10
trap finish EXIT
trap 'exit 130' HUP INT TERM
if [ "$DESK" = approved ]; then
  command -v hzdb >/dev/null || exit 2
  began_override=$SECONDS
  if [ "$woke" = 1 ]; then initial_limit=$((30 - (SECONDS - wake_at))); fi
  RESTORE=1
  proximity disable --duration-ms 900000 || exit 10
  if [ "$WAIT" = approved ] && [ "$acquiring" = 1 ]; then
    wait_open=1

  fi
  stable=0
  while [ "$stable" -lt 3 ]; do
    if (( SECONDS - began_override >= initial_limit )); then
      echo "STOP: startup wait expired."; exit 10
    fi
    sleep 1
    check_headset || { state interrupted >> "$OUT/$LABEL.device.txt"; exit 10; }
    if (( SECONDS - began_override >= initial_limit )); then echo "STOP: startup wait expired."; exit 10; fi
    if [ "$acquiring" = 0 ] && [ "$prompt" = 0 ]; then
      stable=$((stable + 1))
    else
      stable=0
    fi
  done
  wait_open=0
  echo "Desk ready: active map and 6DoF on three consecutive checks."
  state desk >> "$OUT/$LABEL.device.txt"
fi
run() { grep -oE '"run":"[^"]*"' | head -1; }
for MODE in "${modes[@]}"; do
if [ "$STARTED" = 1 ]; then
  check_headset || exit 10
  stop_review || exit 10
  select_label "$MODE"
  state before > "$OUT/$LABEL.device.txt"
  [ "$(installed "$P")" = "$WANT" ] || exit 3
  for sample in 1 2 3; do
    sleep 1
    check_headset || exit 10
  done
  state desk >> "$OUT/$LABEL.device.txt"
fi
WAS=$(q run-as $P cat files/review-6401.json | run)
ARGS=()
[ "$DESK" = approved ] && ARGS+=(-PresenceOverridden)
[[ "$MODE" = dry-* ]] && ARGS+=(-Pace "$MODE")
[ "$MODE" = stages ] && ARGS+=(-ProfileStages); [ "$MODE" = probe ] && ARGS+=(-Probe); [ "$MODE" = scenarios ] && ARGS+=(-Scenarios)
[ "$MODE" = comparison ] && ARGS+=(-ShadowComparison)
[ "$MODE" = integrated ] && ARGS+=(-Integrated)
[ "$MODE" = workloads ] && ARGS+=(-Workloads)
[ "$GRAPHICS" = trace ] && ARGS+=(-TraceGraphics)
[ "$SEED" = 6401 ] || ARGS+=(-Seed "$SEED")
[ -n "$COARSE" ] && ARGS+=(-CoarseChunks "$COARSE")
[ "$RESOLUTION" = fixed ] && ARGS+=(-FixedResolution)
SINCE=$(q "date '+%m-%d %H:%M:%S.000'")
check_headset || { state interrupted >> "$OUT/$LABEL.device.txt"; exit 10; }
[ "$(q "pidof $P || echo cold")" = cold ] || { echo "STOP: Review is no longer idle."; exit 4; }
# Even a failed start can create a process before the OS reports the failure.
STARTED=1
route Start "${ARGS[@]}" || {
  why=$("$ADB" -s "$SERIAL" logcat -d -T "$SINCE" </dev/null 2>/dev/null | tr -d '\r' | grep -oE 'Launch is blocked because: [^.]*' | tail -1)
  echo "STOP: the app did not start. ${why:-}"; [ -n "$why" ] && exit 10; exit 5; }
pid=$(q pidof $P)
[[ "$pid" =~ ^[0-9]+$ ]] || { echo "STOP: no unique review process."; exit 5; }
"$ADB" -s "$SERIAL" logcat --pid="$pid" -T 5000 </dev/null > "$OUT/$LABEL.log" 2>/dev/null & LOGPID=$!
began=$SECONDS
while :; do
  check_headset || { state interrupted >> "$OUT/$LABEL.device.txt"; exit 10; }
  if grep -aqE '\[ReviewRoute\] (suspended during startup|failed:)' "$OUT/$LABEL.log"; then
    echo "STOP: review interrupted. Do not resume this run."
    state interrupted >> "$OUT/$LABEL.device.txt"
    exit 10
  fi
  # logcat can outlive the app. A native fault is terminal even if its
  # stream stays open and an earlier successful receipt still exists.
  if grep -aqE 'F libc[[:space:]]*: Fatal signal [0-9]+|F AndroidRuntime: FATAL EXCEPTION:' "$OUT/$LABEL.log"; then
    echo "STOP: Review crashed. Keep the process log and reject any prior receipt."
    state crashed >> "$OUT/$LABEL.device.txt"
    exit 6
  fi
  at=$((SECONDS - began))
  end=$(grep -aoE '\[ReviewRoute\] (complete|failed:.*)' "$OUT/$LABEL.log" | tail -1)
  [ -n "$end" ] && { echo "$at s $end"; break; }
  kill -0 "$LOGPID" 2>/dev/null || { echo "The log stream ended. Something restarted adb on this PC, or the app closed."; break; }
  [ $at -ge 150 ] && ! grep -aq 'ReviewRoute\] running' "$OUT/$LABEL.log" && { echo "The route never began."; break; }
  [ $at -gt 900 ] && { echo "The route timed out."; break; }
  sleep 5
done
sleep 2
JSON=$(q run-as $P cat files/review-6401.json)
[ "$(echo "$JSON" | run)" = "$WAS" ] && { echo "STOP: the receipt is from an earlier run."; exit 6; }
printf '%s' "$JSON" > "$OUT/$LABEL.json"
[[ "$MODE" = stages || "$MODE" = scenarios || "$MODE" = integrated || "$MODE" = comparison || "$MODE" = workloads || "$MODE" = dry-* ]] && "$ADB" -s "$SERIAL" exec-out run-as $P cat files/review-6401.frames.csv </dev/null > "$OUT/$LABEL.frames.csv"
if [ "$MODE" = workloads ]; then
  # The JSON alone cannot establish per-frame physics and navigation costs.
  for leg in dense-vegetation active-drops npc-navigation; do
    grep -aq "^$leg," "$OUT/$LABEL.frames.csv" || { echo "STOP: missing workload frames for $leg."; exit 6; }
  done
fi
q dumpsys meminfo $P | grep -E 'TOTAL PSS|Native Heap:|Graphics:' > "$OUT/$LABEL.mem.txt"
state after >> "$OUT/$LABEL.device.txt"
echo "$JSON" | grep -q '"status":"complete"' || { echo "STOP: $(echo "$JSON" | grep -oE '"status":"[^"]*"' | head -1)"; exit 6; }
echo "$JSON" | grep -oE '"skipped":"[^"]+"' && echo "NOTE: that scenario was not measured."
route Read "${ARGS[@]}" || exit 6
if [ "$GRAPHICS" = trace ]; then
  "$ADB" -s "$SERIAL" exec-out run-as "$P" cat files/review-6401.graphics.csv </dev/null > "$OUT/$LABEL.graphics.csv" || exit 6
  trace_id=$(echo "$JSON" | run | cut -d '"' -f4)
  # A stale trace or even one missing sample would falsely attribute the stall.
  awk -F, -v id="$trace_id" '
    NR == FNR {
      if (FNR == 1) { for (i=1; i<=NF; i++) if ($i=="elapsed") t=i; next }
      if ($1=="digging" || $1=="underwater") { times[$1,n[$1]+0]=$t; n[$1]++ }
      next
    }
    FNR == 1 { if ($1!="run" || $2!="leg" || $3!="sample" || $4!="elapsed") bad=1; next }
    {
      if ($1!=id || ($2!="digging" && $2!="underwater") || $3 !~ /^[0-9]+$/ ||
          $3!=seen[$2]+0 || $4 !~ /^[0-9]+([.][0-9]+)?$/) bad=1
      delta=$4-times[$2,$3]
      if (delta < -0.00051 || delta > 0.00051) bad=1
      seen[$2]++
    }
    END { exit (id=="" || !t || bad || !n["digging"] || !n["underwater"] ||
                seen["digging"]!=n["digging"] || seen["underwater"]!=n["underwater"]) }
  ' "$OUT/$LABEL.frames.csv" "$OUT/$LABEL.graphics.csv" || { echo 'Missing or mismatched graphics samples.'; exit 6; }
fi
echo "Complete: $OUT/$LABEL.json"
done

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
if [[ "$1 $2 $3" == "-s TEST logcat" ]]; then echo '[ReviewRoute] complete'; exit 0; fi
if [[ "$1 $2 $3" == "-s TEST exec-out" ]]; then
  if [[ "$FIXTURE_MODE" = batch-trace* && "$*" = *graphics.csv ]]; then
    echo 'run,leg,sample,elapsed,variants'
    id=$(wc -l < "$CALLS.batch")
    echo "$id,digging,0,0.013879,8"
    if [ "$FIXTURE_MODE" = batch-trace ]; then echo "$id,underwater,0,0.014238,20"; fi
  elif [[ "$FIXTURE_MODE" = batch-workloads* ]]; then
    printf 'leg,interval\ndense-vegetation,14\nactive-drops,14\n'
    if [ "$FIXTURE_MODE" = batch-workloads ]; then echo 'npc-navigation,14'; fi
  elif [[ "$FIXTURE_MODE" = batch-trace* ]]; then
    printf 'leg,elapsed,dummy\ndigging,0.014,0\nunderwater,0.014,0\n'
  else
    echo frames
  fi
  exit 0
fi
[[ "$1 $2 $3" == "-s TEST shell" ]] || exit 2
echo "$4" >> "$CALLS"
case "$4" in
  "input keyevent KEYCODE_WAKEUP") touch "$CALLS.woken" ;;
  "run-as "*) if [ -f "$CALLS.receipt" ]; then cat "$CALLS.receipt"; fi ;;
  "pidof dev.ericslutz.blockiversevr.review"|"pidof dev.ericslutz.blockiversevr.comparison") if [ -f "$CALLS.running" ]; then echo 123; fi ;;
  "am force-stop "*) if [ -f "$CALLS.running" ]; then mv "$CALLS.running" "$CALLS.stopped"; fi ;;
  "pidof "*" || echo cold") echo cold ;;
  "pm path "*) echo 'package:/app/base.apk' ;;
  "sha256sum /app/base.apk") if [ "$FIXTURE_MODE" = wrong ]; then echo wrong; else echo "$MATCH"; fi ;;
  "dumpsys vrpowermanager")
    if [ -f "$CALLS.desk" ]; then
      echo 'Virtual proximity state: CLOSE'
      echo 'State: HEADSET_MOUNTED'
      exit 0
    fi
    echo 'Virtual proximity state: DISABLED'
    if [[ "$FIXTURE_MODE" = batch && ! -f "$CALLS.woken" ]]; then echo 'State: STANDBY'; else echo 'State: HEADSET_UNMOUNTED'; fi
    echo 'LastEvent: PROX_OFF' ;;
  "dumpsys activity activities")
    if [ "$FIXTURE_MODE" = guardian ] || { [ "$FIXTURE_MODE" = idle-guardian ] && [ -f "$CALLS.desk" ]; }; then
      echo 'topResumedActivity com.oculus.guardian/.GuardianDialogActivity'
    elif [[ "$FIXTURE_MODE" = idle-wait-* && -f "$CALLS.desk" ]]; then
      echo sample >> "$CALLS.$FIXTURE_MODE.activity"
      n=$(wc -l < "$CALLS.$FIXTURE_MODE.activity")
      if [ "$n" -le 2 ] || { [ "$FIXTURE_MODE" = idle-wait-again ] && [ "$n" = 4 ]; }; then
        echo 'topResumedActivity com.oculus.guardian/.GuardianDialogActivity'
      else
        echo 'topResumedActivity com.oculus.vrshell/.HomeActivity'
      fi
    elif [ "$FIXTURE_MODE" = missing-activity ]; then
      echo 'mResumedActivity=null'
    else
      echo 'topResumedActivity com.oculus.vrshell/.HomeActivity'
    fi ;;
  "dumpsys tracking && cat /proc/uptime")
    if [[ "$FIXTURE_MODE" = batch* ]]; then
      if [[ ! -f "$CALLS.desk" || ( "$FIXTURE_MODE" = batch-loss && -f "$CALLS.stopped" ) ]]; then
        echo 'MapTrackingStatus : NotTracking'
        echo 'HMD tracking 6DoF -> 3DoF'
      else
        echo 'MapTrackingStatus : MapTracking'
        echo 'HMD tracking 3DoF -> 6DoF'
      fi
      exit 0
    fi
    if [[ "$FIXTURE_MODE" = pose-* ]]; then
      echo 'MapTrackingStatus : MapTracking'
      valid=1
      if [ "$FIXTURE_MODE" = pose-lost ]; then valid=0; fi
      if [[ "$FIXTURE_MODE" = pose-initial-* ]]; then
        echo sample >> "$CALLS.$FIXTURE_MODE.samples"
        n=$(wc -l < "$CALLS.$FIXTURE_MODE.samples")
        if (( n <= 2 )) || [[ "$FIXTURE_MODE" = pose-initial-loss && "$n" = 4 ]]; then valid=0; fi
      fi
      if [ "$FIXTURE_MODE" = pose-conflict ]; then echo 'HMD tracking 6DoF -> 3DoF'; fi
      echo '    Hmd:'
      echo "      Time: 50.00  Tracking Level: 6DOF (PosTracked=$valid, PosValid=1, OrientTracked=1, OrientValid=1)  Valid: Yes"
      if [ "$FIXTURE_MODE" = pose-stale ]; then echo '52.00 210.00'; else echo '50.10 201.20'; fi
      exit 0
    fi
    if [[ "$FIXTURE_MODE" = idle-* ]]; then
      map=NotTracking
      if [ -f "$CALLS.desk" ]; then
        echo sample >> "$CALLS.$FIXTURE_MODE.samples"
        n=$(wc -l < "$CALLS.$FIXTURE_MODE.samples")
        if [ "$n" -ge 2 ] && { [[ "$FIXTURE_MODE" = idle-wait-* ]] || [ "$FIXTURE_MODE" = idle-ready ] || [ "$n" -eq 2 ]; }; then map=MapTracking; fi
      fi
      echo "MapTrackingStatus : $map"
      echo 'HMD tracking 3DoF -> 6DoF'
      exit 0
    fi
    echo 'MapTrackingStatus : MapTracking'
    if [[ "$FIXTURE_MODE" = missing-activity || ( "$FIXTURE_MODE" = desk-* && ! -f "$CALLS.desk" ) ]]; then
      echo 'HMD tracking 3DoF -> 6DoF'
    else
      echo 'HMD tracking 6DoF -> 3DoF'
    fi ;;
esac
MOCK
# No hardware tool may run, even if the guard under test fails.
cat > "$fixture/hzdb" <<'MOCK'
#!/usr/bin/env bash
echo "$*" >> "$CALLS.proximity"
case "$*" in
  "--device TEST device proximity disable --duration-ms 900000")
    touch "$CALLS.desk"
    if [ "$FIXTURE_MODE" = desk-error ]; then exit 1; fi ;;
  "--device TEST device proximity enable") mv "$CALLS.desk" "$CALLS.$FIXTURE_MODE.restored" ;;
  "--device TEST device proximity status") test ! -f "$CALLS.desk" ;;
  *) exit 2 ;;
esac
MOCK
printf '%s\n' '#!/usr/bin/env bash' 'echo start >> "$CALLS"; exit 1' > "$fixture/pwsh"
chmod +x "$fixture/mock" "$fixture/hzdb" "$fixture/pwsh"
export PATH="$fixture:$PATH"
[ "$(command -v hzdb)" = "$fixture/hzdb" ] && [ "$(command -v pwsh)" = "$fixture/pwsh" ] || exit 1
for mode in wrong guardian lost missing-activity; do
  code=0
  FIXTURE_MODE=$mode bash quest-measure.sh --serial TEST --adb "$fixture/mock" --apk "$fixture/sample" \
    --out "$fixture" --label "$mode" || code=$?
  expected=10
  if [ "$mode" = wrong ]; then expected=3; fi
  [ "$code" = "$expected" ] || exit 1
done
[ ! -f "$CALLS.proximity" ] || exit 1
for mode in desk-error desk-lost; do
  code=0
  FIXTURE_MODE=$mode bash quest-measure.sh --serial TEST --adb "$fixture/mock" --apk "$fixture/sample" \
    --out "$fixture" --label "$mode" --desk approved || code=$?
  [ "$code" = 10 ] && [ -f "$CALLS.$mode.restored" ] && [ ! -f "$CALLS.desk" ] || exit 1
  grep -q '^== restored' "$fixture/$mode.device.txt"
done
[ "$(wc -l < "$CALLS.proximity")" = 6 ] || exit 1
before=$(wc -l < "$CALLS")
code=0
bash quest-measure.sh --serial TEST --adb "$fixture/mock" --apk "$fixture/sample" \
  --out "$fixture" --label invalid --desk false || code=$?
[ "$code" = 2 ] || exit 1
for invalid in ordinary voicepilot dev.ericslutz.blockiversevr 'review;bad'; do
  code=0
  bash quest-measure.sh --serial TEST --adb "$fixture/mock" --apk "$fixture/sample" \
    --out "$fixture" --label invalid --app "$invalid" || code=$?
  [ "$code" = 2 ] || exit 1
done
for label in guardian '../escape'; do
  code=0
  bash quest-measure.sh --serial TEST --adb "$fixture/mock" --apk "$fixture/sample" \
    --out "$fixture" --label "$label" || code=$?
  [ "$code" = 2 ] || exit 1
done
[ "$(wc -l < "$CALLS")" = "$before" ] || exit 1
if grep -E 'install|start|force-stop|run-as' "$CALLS"; then exit 1; fi
echo "Mismatched APK, Guardian, tracking loss and timed desk cleanup checks passed."
# Only the approved, off-head startup can acquire a dormant map. Drop it
# after a good sample and the very next check must terminate the session.
for mode in idle-normal idle-guardian idle-lost idle-ready; do
  args=()
  if [ "$mode" != idle-normal ]; then args=(--desk approved); fi
  before=$(wc -l < "$CALLS.proximity")
  code=0
  FIXTURE_MODE=$mode bash quest-measure.sh --serial TEST --adb "$fixture/mock" --apk "$fixture/sample" \
    --out "$fixture" --label "$mode" "${args[@]}" || code=$?
  if [ "$mode" = idle-normal ]; then
    [ "$code" = 10 ] && [ "$before" = "$(wc -l < "$CALLS.proximity")" ] || exit 1
    continue
  fi
  [ -f "$CALLS.$mode.restored" ] && [ ! -f "$CALLS.desk" ] || exit 1
  if [ "$mode" = idle-ready ]; then
    # The route executable here is a stub which records the start and fails.
    # One idle sample, three stable samples, then one launch-time check.
    [ "$code" = 5 ] && [ "$(wc -l < "$CALLS.$mode.samples")" = 5 ] || exit 1
    grep -q '^am force-stop dev.ericslutz.blockiversevr.review$' "$CALLS"
    [ "$(grep -c '^start$' "$CALLS")" = 1 ] || exit 1
  else
    [ "$code" = 10 ] || exit 1
    if grep -E 'install|start|force-stop|run-as' "$CALLS"; then exit 1; fi
    if [ "$mode" = idle-lost ]; then
      [ "$(wc -l < "$CALLS.$mode.samples")" = 3 ] || exit 1
      grep -q 'mode=6dof acquiring=1 presence=1 launched=0' "$fixture/$mode.device.txt"
      grep -q 'mode=idle acquiring=0 presence=1 launched=0' "$fixture/$mode.device.txt"
    fi
  fi
done
echo "Desk startup, first lock, subsequent loss, Guardian and restoration checks passed."
for mode in idle-wait-again idle-wait-clear; do
  code=0
  FIXTURE_MODE=$mode bash quest-measure.sh --serial TEST --adb "$fixture/mock" --apk "$fixture/sample" \
    --out "$fixture" --label "$mode" --desk approved --startup-wait approved || code=$?
  [ -f "$CALLS.$mode.restored" ] && [ ! -f "$CALLS.desk" ] || exit 1
  if [ "$mode" = idle-wait-again ]; then
    [ "$code" = 10 ] && [ "$(grep -c '^start$' "$CALLS")" = 1 ] || exit 1
  else
    [ "$code" = 5 ] && [ "$(grep -c '^start$' "$CALLS")" = 2 ] || exit 1
    [ "$(wc -l < "$CALLS.$mode.activity")" = 6 ] || exit 1
  fi
done
echo "Approved initial wait and second prompt stop passed."

for mode in pose-lost pose-conflict pose-stale pose-ready; do
  code=0
  FIXTURE_MODE=$mode bash quest-measure.sh --serial TEST --adb "$fixture/mock" --apk "$fixture/sample" \
    --out "$fixture" --label "$mode" --desk approved || code=$?
  if [ "$mode" = pose-ready ]; then
    [ "$code" = 5 ] && [ -f "$CALLS.$mode.restored" ] && [ "$(grep -c '^start$' "$CALLS")" = 3 ] || exit 1
  else
    [ "$code" = 10 ] && [ ! -f "$CALLS.$mode.restored" ] && [ "$(grep -c '^start$' "$CALLS")" = 2 ] || exit 1
    case "$mode" in
      pose-stale) grep -q 'mode=stale-pose ' "$fixture/$mode.device.txt" ;;
      pose-lost) grep -q 'mode=invalid-pose ' "$fixture/$mode.device.txt" ;;
      pose-conflict) grep -q 'mode=conflicting-mode ' "$fixture/$mode.device.txt" ;;
    esac
  fi
done
echo "Live HMD without history, stale pose, loss and conflicting mode checks passed."

for mode in pose-initial-loss pose-initial-ready; do
  code=0
  count=$(grep -c '^start$' "$CALLS")
  FIXTURE_MODE=$mode bash quest-measure.sh --serial TEST --adb "$fixture/mock" --apk "$fixture/sample" \
    --out "$fixture" --label "$mode" --desk approved --startup-wait approved || code=$?
  [ -f "$CALLS.$mode.restored" ] && [ ! -f "$CALLS.desk" ] || exit 1
  grep -q 'mode=invalid-pose acquiring=1 presence=1 launched=0' "$fixture/$mode.device.txt"
  if [ "$mode" = pose-initial-loss ]; then
    [ "$code" = 10 ] && [ "$(wc -l < "$CALLS.$mode.samples")" = 4 ] && [ "$(grep -c '^start$' "$CALLS")" = "$count" ] || exit 1
  else
    [ "$code" = 5 ] && [ "$(grep -c '^start$' "$CALLS")" = "$((count+1))" ] || exit 1
    grep -q 'mode=6dof acquiring=1 presence=1 launched=0' "$fixture/$mode.device.txt"
  fi
done
echo "Initial invalid pose wait and immediate post-lock stop passed."

cat > "$fixture/pwsh" <<'MOCK'
#!/usr/bin/env bash
if [ "$FIXTURE_MODE" = batch-comparison ]; then
  [[ "$*" = *" -App comparison "* ]] || exit 1
else
  [[ "$*" = *" -App review "* ]] || exit 1
fi
if [[ "$FIXTURE_MODE" = batch-trace* && "$*" != *-TraceGraphics* ]]; then exit 1; fi
if [[ "$FIXTURE_MODE" = batch-workloads* && ( "$*" != *-Workloads* || "$*" = *-Integrated* ) ]]; then exit 1; fi
if [ "$4" = Start ]; then
  echo start >> "$CALLS.batch"
  touch "$CALLS.running"
  printf '{"run":"%s","status":"complete"}' "$(wc -l < "$CALLS.batch")" > "$CALLS.receipt"
fi
MOCK
for mode in batch batch-loss; do
  if [ -f "$CALLS.stopped" ]; then mv "$CALLS.stopped" "$CALLS.previous"; fi
  before=$(wc -l < "$CALLS.proximity")
  code=0
  FIXTURE_MODE=$mode bash quest-measure.sh --serial TEST --adb "$fixture/mock" --apk "$fixture/sample" \
    --out "$fixture" --label "$mode" --mode dry-sprint,scenarios --desk approved || code=$?
  [ "$(wc -l < "$CALLS.proximity")" -eq "$((before+3))" ]
  [ -f "$CALLS.$mode.restored" ] && [ ! -f "$CALLS.desk" ] || exit 1
  [ -s "$fixture/$mode-dry-sprint.json" ]
  if [ "$mode" = batch ]; then
    [ "$code" = 0 ] && [ -s "$fixture/$mode-scenarios.json" ] || exit 1
    [ "$(grep -c KEYCODE_WAKEUP "$CALLS")" = 1 ]
    [ "$(wc -l < "$CALLS.batch")" = 2 ]
  else
    [ "$code" = 10 ] && [ ! -f "$fixture/$mode-scenarios.json" ] || exit 1
    [ "$(wc -l < "$CALLS.batch")" = 3 ]
  fi
done
echo "Single wake, initial 3DoF, shared desk timeout, separate receipts and between-route loss passed."

code=0
FIXTURE_MODE=batch-trace bash quest-measure.sh --serial TEST --adb "$fixture/mock" --apk "$fixture/sample" \
  --out "$fixture" --label trace-invalid --mode dry-walk --graphics trace || code=$?
[ "$code" = 2 ] && [ "$(wc -l < "$CALLS.batch")" = 3 ] || exit 1
for mode in batch-trace batch-trace-missing; do
  code=0
  FIXTURE_MODE=$mode bash quest-measure.sh --serial TEST --adb "$fixture/mock" --apk "$fixture/sample" \
    --out "$fixture" --label "$mode" --mode integrated --desk approved --graphics trace || code=$?
  [ -f "$CALLS.$mode.restored" ] && [ ! -f "$CALLS.desk" ] || exit 1
  [ -s "$fixture/$mode.graphics.csv" ] || exit 1
  if [ "$mode" = batch-trace ]; then [ "$code" = 0 ] || exit 1; else [ "$code" = 6 ] || exit 1; fi
done
echo "Graphics trace flags, per-leg sample pairing, missing trace rejection and sensor restoration passed."

for mode in batch-workloads batch-workloads-missing; do
  code=0
  FIXTURE_MODE=$mode bash quest-measure.sh --serial TEST --adb "$fixture/mock" --apk "$fixture/sample" \
    --out "$fixture" --label "$mode" --mode workloads --desk approved || code=$?
  [ -f "$CALLS.$mode.restored" ] && [ ! -f "$CALLS.desk" ] || exit 1
  [ -s "$fixture/$mode.frames.csv" ] && [ ! -f "$fixture/$mode.performance.md" ] || exit 1
  if [ "$mode" = batch-workloads ]; then [ "$code" = 0 ] || exit 1; else [ "$code" = 6 ] || exit 1; fi
done
echo "Workload mode, separate frames, missing navigation rejection and sensor restoration passed."

# Selecting the comparison package is independent of the shadow comparison mode.
before=$(wc -l < "$CALLS")
cat > "$fixture/score" <<'MOCK'
#!/usr/bin/env bash
[ -f "$CALLS.batch-comparison.restored" ] && [ ! -f "$CALLS.desk" ] || exit 1
[[ "$*" == *"separate.json --integrated --gate" ]] || exit 1
echo scored
MOCK
chmod +x "$fixture/score"
QUEST_PYTHON="$fixture/score" FIXTURE_MODE=batch-comparison bash quest-measure.sh --serial TEST --adb "$fixture/mock" --apk "$fixture/sample" \
  --out "$fixture" --label separate --app comparison --mode integrated --desk approved
tail -n "+$((before+1))" "$CALLS" > "$fixture/separate.calls"
grep -Fxq 'pm path dev.ericslutz.blockiversevr.comparison' "$fixture/separate.calls"
grep -Fxq 'run-as dev.ericslutz.blockiversevr.comparison cat files/review-6401.json' "$fixture/separate.calls"
grep -Fxq 'am force-stop dev.ericslutz.blockiversevr.comparison' "$fixture/separate.calls"
if grep -Eq '^(run-as|am force-stop) dev\.ericslutz\.blockiversevr\.review' "$fixture/separate.calls"; then exit 1; fi
[ -s "$fixture/separate.json" ] && [ -f "$CALLS.batch-comparison.restored" ] && [ ! -f "$CALLS.desk" ] || exit 1
grep -Fxq scored "$fixture/separate.performance.md"
echo "Comparison-only package selection, receipt and cleanup passed."

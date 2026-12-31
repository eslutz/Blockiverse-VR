#!/usr/bin/env bash
# The whole local gate in one go: EditMode and PlayMode with graphics, the check that every test assembly was
# found, then the suites that need a simulated headset. About 50 minutes. Close Unity for this project first.
# scripts/unity/run-tests.sh on its own runs EditMode without graphics, where picture tests pass or skip
# without drawing anything.
# Usage: UNITY_EDITOR=<Unity> full-gate.sh --simulator <meta_openxr_simulator.json> [--previous <archived EditMode.xml>] [--apk <ordinary.apk>]
set -uo pipefail
cd "$(dirname "$0")/../.."
SIM= OLD= APK=
while [ $# -gt 1 ]; do
  case "$1" in --simulator) SIM=$2 ;; --previous) OLD=$2 ;; --apk) APK=$2 ;; *) echo "Unknown option $1" >&2; exit 2 ;; esac; shift 2
done
[ "$#" -eq 0 ] && [ -f "$SIM" ] || { sed -n '2,6p' "$0"; exit 2; }
R=TestResults/Unity failed=0
mkdir -p "$R" || exit 1
if [ -n "$OLD" ] && { [ ! -f "$OLD" ] || [ "$OLD" -ef "$R/EditMode.xml" ]; }; then
  echo "Use an archived EditMode.xml outside the live test results." >&2
  exit 2
fi
summary() {
  local previous=()
  if [ -n "$OLD" ]; then
    local baseline="$(dirname "$OLD")/$1.xml"
    [ "$1" = EditMode ] && baseline="$OLD"
    previous=(--previous "$baseline")
  fi
  python scripts/diagnostics/nunit_summary.py "$R/$1.xml" "${previous[@]}" || failed=1
}
echo "code $(git rev-parse --short=8 HEAD) $(date +%T)"; git status --short
gate=(scripts/unity/run-tests.sh)
if [ -n "$APK" ]; then
  [[ "$APK" = *.apk && ! -e "$APK" ]] || { echo "Supply a new APK path." >&2; exit 2; }
  gate=(scripts/unity/run-local-validation.sh "$APK")
fi
UNITY_EDITMODE_NOGRAPHICS=0 UNITY_PLAYMODE_NOGRAPHICS=0 BLOCKIVERSE_WATER_PREVIEWS=1 \
  bash "${gate[@]}" > "$R/full-gate.log" 2>&1 || { tail -20 "$R/full-gate.log"; exit 1; }
python scripts/unity/check-test-suites.py | tail -1 || failed=1
for p in EditMode PlayMode; do echo "== $p"; summary "$p"; done
[ "$failed" = 0 ] || exit 1
suites="NpcVisitCardRayClick BlockiverseInputSmokeTests BlockiverseInteraction BlockiverseLocomotion BlockiverseSwim ControllerAccess \
EquippedTool ToolkitKeyboard TeleportLanding WaterRendering LightingCycle BootScene MenuFlow MetaAvatarTracking FieldJournal"
filter=; for s in $suites; do [[ $s == *Tests ]] || s=${s}PlayModeTests; filter="$filter;$s"; done
echo "== with the simulator"
XR_RUNTIME_JSON="$SIM" UNITY_TEST_DIAGNOSTIC_LOGS=1 UNITY_PLAYMODE_NOGRAPHICS=0 bash scripts/unity/run-tests.sh --platform PlayMode --filter "${filter#;}" --results-name Simulator > "$R/simulator-gate.log" 2>&1 ||
  { failed=1; tail -20 "$R/simulator-gate.log"; }
summary Simulator
grep -q 'OpenXR runtime name: Meta XR Simulator' "$R/Simulator.log" || { failed=1; echo "The simulator was not the headset runtime in this run."; }
date +%T; echo "Files changed by Unity, to look at and restore:"; git status --short
[ $failed = 0 ] && echo "Gate passed." || echo "GATE FAILED."
exit $failed

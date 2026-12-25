#!/usr/bin/env bash
# The whole local gate in one go: EditMode and PlayMode with graphics, the check that every test assembly was
# found, then the suites that need a simulated headset. About 50 minutes. Close Unity for this project first.
# scripts/unity/run-tests.sh on its own runs EditMode without graphics, where picture tests pass or skip
# without drawing anything.
# Usage: UNITY_EDITOR=<Unity> full-gate.sh --simulator <meta_openxr_simulator.json> [--previous <EditMode.xml>]
set -uo pipefail
cd "$(dirname "$0")/../.."
SIM= OLD=
while [ $# -gt 1 ]; do
  case "$1" in --simulator) SIM=$2 ;; --previous) OLD=$2 ;; *) echo "Unknown option $1" >&2; exit 2 ;; esac; shift 2
done
[ -f "$SIM" ] || { sed -n '2,6p' "$0"; exit 2; }
R=TestResults/Unity failed=0
echo "code $(git rev-parse --short=8 HEAD) $(date +%T)"; git status --short
UNITY_EDITMODE_NOGRAPHICS=0 UNITY_PLAYMODE_NOGRAPHICS=0 BLOCKIVERSE_WATER_PREVIEWS=1 \
  bash scripts/unity/run-tests.sh > "$R/full-gate.log" 2>&1 || { failed=1; tail -20 "$R/full-gate.log"; }
python scripts/unity/check-test-suites.py | tail -1 || failed=1
for p in EditMode PlayMode; do echo "== $p"; python scripts/diagnostics/nunit_summary.py "$R/$p.xml"; done
[ -n "$OLD" ] && python - "$OLD" "$R/EditMode.xml" <<'P'
import sys, xml.etree.ElementTree as ET
old, new = ({c.get('fullname') for c in ET.parse(p).getroot().iter('test-case')} for p in sys.argv[1:])
print('missing since the previous gate:', sorted(old - new) or 'none', '| new:', len(new - old))
P
suites="NpcVisitCardRayClick BlockiverseInputSmokeTests BlockiverseInteraction BlockiverseLocomotion BlockiverseSwim ControllerAccess \
EquippedTool ToolkitKeyboard TeleportLanding WaterRendering LightingCycle BootScene MenuFlow MetaAvatarTracking FieldJournal"
filter=; for s in $suites; do [[ $s == *Tests ]] || s=${s}PlayModeTests; filter="$filter;$s"; done
echo "== with the simulator"
XR_RUNTIME_JSON="$SIM" UNITY_TEST_DIAGNOSTIC_LOGS=1 UNITY_PLAYMODE_NOGRAPHICS=0 bash scripts/unity/run-tests.sh --platform PlayMode --filter "${filter#;}" --results-name Simulator > "$R/simulator-gate.log" 2>&1 ||
  { failed=1; tail -20 "$R/simulator-gate.log"; }
python scripts/diagnostics/nunit_summary.py "$R/Simulator.xml"
grep -q 'OpenXR runtime name: Meta XR Simulator' "$R/Simulator.log" || { failed=1; echo "The simulator was not the headset runtime in this run."; }
date +%T; echo "Files changed by Unity, to look at and restore:"; git status --short
[ $failed = 0 ] && echo "Gate passed." || echo "GATE FAILED."
exit $failed

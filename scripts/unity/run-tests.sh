#!/usr/bin/env bash
# Purpose: local Unity test gate for developer machines. This script runs the
# Unity EditMode and PlayMode suites in the local editor, where LAN/multiplayer
# PlayMode tests are meaningful and stable enough to diagnose product behavior.
# Quest CI runs static project checks. Run this gate and build the Android
# player locally before a release PR.
set -euo pipefail

PROJECT_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
# shellcheck source=scripts/unity/editor-path.sh
source "$PROJECT_ROOT/scripts/unity/editor-path.sh"
RESULTS_DIR="${UNITY_TEST_RESULTS_DIR:-$PROJECT_ROOT/TestResults/Unity}"
TEST_PLATFORM="all"
TEST_FILTER=""
RESULTS_NAME=""

usage() {
  cat <<'USAGE'
Usage: scripts/unity/run-tests.sh [options]

Runs Unity tests for Blockiverse VR. With no options, runs the full EditMode
suite followed by the full PlayMode suite and writes:
  TestResults/Unity/EditMode.xml
  TestResults/Unity/PlayMode.xml

Options:
  --platform EditMode|PlayMode|all  Test platform to run. Default: all.
  --filter <test-filter>            Unity test filter, such as a fixture or test fullname.
  --results-name <slug>             Result XML name without extension.
                                    Single platform: <slug>.xml
                                    all: <slug>-EditMode.xml and <slug>-PlayMode.xml
  --results-dir <path>              Result directory. Default: TestResults/Unity or UNITY_TEST_RESULTS_DIR.
  -h, --help                        Show this help.

Set UNITY_TEST_NATIVE_LEAK_TRACES=1 to capture native allocation stacks and
temporary job validation in the per-suite log. Use a separate run for timing.
USAGE
}

die() {
  echo "run-tests.sh: $*" >&2
  echo >&2
  usage >&2
  exit 2
}

require_value() {
  local option="$1"
  local value="${2:-}"

  if [ -z "$value" ] || [[ "$value" == --* ]]; then
    die "$option requires a value."
  fi
}

while [ "$#" -gt 0 ]; do
  case "$1" in
    --platform)
      require_value "$1" "${2:-}"
      TEST_PLATFORM="$2"
      shift 2
      ;;
    --platform=*)
      TEST_PLATFORM="${1#*=}"
      shift
      ;;
    --filter)
      require_value "$1" "${2:-}"
      TEST_FILTER="$2"
      shift 2
      ;;
    --filter=*)
      TEST_FILTER="${1#*=}"
      shift
      ;;
    --results-name)
      require_value "$1" "${2:-}"
      RESULTS_NAME="$2"
      shift 2
      ;;
    --results-name=*)
      RESULTS_NAME="${1#*=}"
      shift
      ;;
    --results-dir)
      require_value "$1" "${2:-}"
      RESULTS_DIR="$2"
      shift 2
      ;;
    --results-dir=*)
      RESULTS_DIR="${1#*=}"
      shift
      ;;
    -h|--help)
      usage
      exit 0
      ;;
    *)
      die "Unknown option: $1"
      ;;
  esac
done

case "$TEST_PLATFORM" in
  EditMode|PlayMode|all)
    ;;
  *)
    die "--platform must be EditMode, PlayMode, or all."
    ;;
esac

if [ -n "$RESULTS_NAME" ] && [[ ! "$RESULTS_NAME" =~ ^[[:alnum:]_][[:alnum:]_.-]*$ ]]; then
  die "--results-name must be a filename slug, not a path."
fi

if [ ! -x "$UNITY_EDITOR" ]; then
  {
    echo "Unity editor not found or not executable: $UNITY_EDITOR"
    echo "Install Unity Hub, then install Unity $EDITOR_VERSION with Android Build Support."
    echo "Set UNITY_EDITOR to the Unity executable path if it is installed elsewhere."
  } >&2
  exit 127
fi

mkdir -p "$RESULTS_DIR"

# Meta XR 210 ships the optional operator layer next to the editor plugin.
# Let the Windows loader find it when this checkout already opts in to the layer.
case "$(uname -s)" in
  MINGW*|MSYS*)
    layer_dir="$PROJECT_ROOT/Packages/com.meta.xr.sdk.core/Editor/MetaXROperator/x64"
    if [[ -f "$layer_dir/XrApiLayer_METAX_operator.json" ]] &&
       grep -q 'name: XR_APILAYER_METAX_operator' "$PROJECT_ROOT/Assets/XR/Settings/OpenXR Package Settings.asset"; then
      export XR_API_LAYER_PATH="$(cygpath -w "$layer_dir")${XR_API_LAYER_PATH:+;$XR_API_LAYER_PATH}"
    fi
    ;;
esac

python_bin=""
for candidate in python3 python; do
  if "$candidate" -c 'import sys; sys.exit(sys.version_info < (3, 6))' >/dev/null 2>&1; then
    python_bin="$candidate"
    break
  fi
done
[ -n "$python_bin" ] || die "Python 3.6+ is required to verify Unity test reports."

report_path() {
  local platform="$1"
  local results_file="$RESULTS_DIR/${platform}.xml"

  if [ -n "$RESULTS_NAME" ]; then
    if [ "$TEST_PLATFORM" = "all" ]; then
      results_file="$RESULTS_DIR/${RESULTS_NAME}-${platform}.xml"
    else
      results_file="$RESULTS_DIR/${RESULTS_NAME}.xml"
    fi
  fi

  printf '%s' "$results_file"
}

run_test_platform() {
  local platform="$1"
  local results_file
  results_file="$(report_path "$platform")"
  local unity_log="-" trace="${UNITY_TEST_NATIVE_LEAK_TRACES:-0}"
  if [ "${UNITY_TEST_DIAGNOSTIC_LOGS:-0}" = 1 ] || [ "$trace" = 1 ]; then
    unity_log="${results_file%.xml}.log"
    if [ -f "$unity_log" ]; then
      mv -- "$unity_log" "$unity_log.previous"
    fi
  fi
  local unity_args=(
    "$UNITY_EDITOR"
    -batchmode
    -projectPath "$PROJECT_ROOT"
    -runTests
    -testPlatform "$platform"
    -testResults "$results_file"
    # The default Performance Testing callback also writes TestResults.xml in
    # the shared player profile. The CLI callback writes only this run's file.
    -perfTestResults "${results_file%.xml}-performance.json"
    -logFile "$unity_log"
  )

  if { [ "$platform" = EditMode ] && [ "${UNITY_EDITMODE_NOGRAPHICS:-1}" = 1 ]; } ||
     { [ "$platform" = PlayMode ] && [ "${UNITY_PLAYMODE_NOGRAPHICS:-0}" = 1 ]; }; then
    unity_args+=(-nographics)
  fi

  # Opt-in diagnostic reruns only. Native allocation stacks change timing.
  if [ "$trace" = 1 ]; then
    local -x UNITY_JOBS_NATIVE_LEAK_DETECTION_MODE=2
    unity_args+=(-diag-job-temp-memory-leak-validation)
  fi

  if [ -n "$TEST_FILTER" ]; then
    unity_args+=(-testFilter "$TEST_FILTER")
  fi

  "${unity_args[@]}"
  if [ "$trace" = 1 ] && { ! grep -Fq 'Native leak detection mode: EnabledWithStackTrace' "$unity_log" ||
                          ! grep -Fq 'JobTempMemoryLeakValidation: True' "$unity_log"; }; then
    echo "Unity did not confirm both native allocation diagnostics. Inspect $unity_log" >&2
    return 1
  fi
  local check=(--report "$platform" "$results_file")
  if [ -n "$TEST_FILTER" ]; then
    check+=(--filtered)
  fi
  "$python_bin" "$PROJECT_ROOT/scripts/unity/check-test-suites.py" "${check[@]}"
}

platforms=("$TEST_PLATFORM")
if [ "$TEST_PLATFORM" = "all" ]; then
  platforms=(EditMode PlayMode)
fi

# Invalidate both reports up front. If EditMode fails before PlayMode starts,
# the old PlayMode XML must not look like the result of this invocation.
for platform in "${platforms[@]}"; do
  report="$(report_path "$platform")"
  perf="${report%.xml}-performance.json"
  for output in "$report" "$perf" "$perf.tmp"; do
    if [ -f "$output" ]; then
      mv -- "$output" "$output.previous"
    fi
  done
done
for platform in "${platforms[@]}"; do
  run_test_platform "$platform"
done

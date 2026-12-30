#!/usr/bin/env bash
# Purpose: build a development-signed Quest APK for smoke testing and CI build
# validation. This proves the Android target can compile and package, but it is
# not suitable for Meta release-channel upload.
set -euo pipefail

PROJECT_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
# shellcheck source=scripts/unity/editor-path.sh
source "$PROJECT_ROOT/scripts/unity/editor-path.sh"
OUTPUT_PATH="${1:-${UNITY_ANDROID_BUILD_OUTPUT:-$PROJECT_ROOT/Builds/Android/BlockiverseVR-development.apk}}"
build_method=Blockiverse.Editor.BlockiverseBuildSmoke.BuildDevelopmentAndroid
if [ "${2:-}" = --review ]; then
  case "${1:-}" in
    *-review.apk) build_method=Blockiverse.Editor.BlockiverseBuildSmoke.BuildReviewAndroid ;;
    *) echo 'Use a separate output ending in -review.apk for public Quest review.' >&2; exit 64 ;;
  esac
elif [ "${2:-}" = --comparison ]; then
  case "${1:-}" in
    *-comparison.apk) build_method=Blockiverse.Editor.BlockiverseBuildSmoke.BuildComparisonAndroid ;;
    *) echo 'Use a separate output ending in -comparison.apk for hardware comparisons.' >&2; exit 64 ;;
  esac
elif [ "${2:-}" = --private-dialogue-side-by-side ]; then
  case "${1:-}" in
    *-side-private.apk) build_method=Blockiverse.Editor.NpcPilotBuild.BuildSideBySide ;;
    *) echo 'Use a separate output ending in -side-private.apk for a parallel pilot.' >&2; exit 64 ;;
  esac
elif [ "$#" -gt 1 ]; then
  echo 'Usage: build-development-apk.sh [output.apk] [--review | --comparison | --private-dialogue-side-by-side]' >&2
  exit 64
else
  case "$OUTPUT_PATH" in
    -*|*-review.apk|*-comparison.apk|*-private.apk) echo 'Select a build target explicitly after the output path.' >&2; exit 64 ;;
  esac
fi
if [ "$#" -gt 2 ]; then exit 64; fi
BASE_VERSION_FILE="$PROJECT_ROOT/ProjectSettings/BlockiverseVersion.txt"

if [ ! -x "$UNITY_EDITOR" ]; then
  {
    echo "Unity editor not found or not executable: $UNITY_EDITOR"
    echo "Install Unity Hub, then install Unity $EDITOR_VERSION with Android Build Support."
    echo "Set UNITY_EDITOR to the Unity executable path if it is installed elsewhere."
  } >&2
  exit 127
fi

if [ ! -f "$BASE_VERSION_FILE" ]; then
  echo "Blockiverse version file not found: $BASE_VERSION_FILE" >&2
  exit 66
fi

base_version="$(tr -d '[:space:]' < "$BASE_VERSION_FILE")"
if ! printf '%s' "$base_version" | grep -Eq '^[0-9]+\.[0-9]+\.[0-9]+$'; then
  echo "ProjectSettings/BlockiverseVersion.txt must contain MAJOR.MINOR.PATCH without a leading v." >&2
  exit 64
fi

mkdir -p "$(dirname "$OUTPUT_PATH")"
OUTPUT_PATH="$(cd "$(dirname "$OUTPUT_PATH")" && pwd)/$(basename "$OUTPUT_PATH")"

# The SDK's editor initializer runs before the C# build method. Seed its empty
# preset directory on a clean checkout. Existing imported source assets stay intact.
preset_dir="$PROJECT_ROOT/Assets/Oculus/Avatar2_SampleAssets/SampleAssets/SampleAssets"
mkdir -p "$preset_dir"
touch "$preset_dir/.blockiverse-no-sample-presets"

unity_args=(
  -batchmode
  -nographics
  -blockiverseExitAfterReload
  -buildTarget Android
  -projectPath "$PROJECT_ROOT"
  -executeMethod "$build_method"
  -blockiverseBuildOutput "$OUTPUT_PATH"
  -logFile "${UNITY_BUILD_LOG:-${OUTPUT_PATH%.apk}.log}"
)

# A runtime override cannot isolate the OpenXR frames that precede the first scene.
if [ "${UNITY_REVIEW_FIXED_VIEWPORT:-0}" = 1 ]; then
  if [ "${2:-}" != --review ] && [ "${2:-}" != --comparison ]; then
    echo "A fixed startup viewport requires --review or --comparison." >&2
    exit 64
  fi
  unity_args+=(-blockiverseReviewFixedViewport)
fi

# A local development build does NOT stamp a version (ADR 0005). It keeps whatever
# ProjectSettings.asset already carries, and the version arguments are passed ONLY when the
# caller sets them explicitly.
#
# This script used to synthesise "${base_version}-dev.local.$(date)" unconditionally, which meant
# every build rewrote a tracked file, and -- because BlockiverseNetworkSession refuses a join when
# the peer's Application.version differs -- two development APKs built minutes apart could not
# connect to each other, breaking exactly the local LAN testing a dev build exists for.
if [ -n "${UNITY_ANDROID_VERSION_NAME:-}" ]; then
  unity_args+=(-blockiverseBuildVersionName "$UNITY_ANDROID_VERSION_NAME")
fi

if [ -n "${UNITY_ANDROID_VERSION_CODE:-}" ]; then
  unity_args+=(-blockiverseBuildVersionCode "$UNITY_ANDROID_VERSION_CODE")
fi

{
  echo "Building Blockiverse Android development APK"
  echo "  method: $build_method"
  echo "  output: $OUTPUT_PATH"
  echo "  log: ${UNITY_BUILD_LOG:-${OUTPUT_PATH%.apk}.log}"
  echo "  versionName: ${UNITY_ANDROID_VERSION_NAME:-<unchanged from ProjectSettings>}"
  echo "  versionCode: ${UNITY_ANDROID_VERSION_CODE:-<unchanged from ProjectSettings>}"
}

"$UNITY_EDITOR" "${unity_args[@]}"

if [ "${2:-}" = --review ] || [ "${2:-}" = --comparison ]; then
  # Run the same recorded-cast and public package checks as the ordinary gate.
  source_dir="$(dirname "$UNITY_EDITOR")"
  case "$(uname -s)" in
    MINGW*|MSYS*) extract="$source_dir/Data/Tools/WebExtract.exe" ;;
    Darwin) extract="$source_dir/../Tools/WebExtract" ;;
    *) extract="$source_dir/Data/Tools/WebExtract" ;;
  esac
  for py in python3 python; do
    if "$py" -c 'import sys; sys.exit(sys.version_info < (3, 10))' >/dev/null 2>&1; then
      exec "$py" -B "$PROJECT_ROOT/scripts/unity/review/check_resident_builds.py" --ordinary "$OUTPUT_PATH" --web-extract "$extract"
    fi
  done
  echo 'Python 3.10+ required for packaged resource verification.' >&2
  exit 1
fi

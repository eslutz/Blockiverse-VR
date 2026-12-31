#!/usr/bin/env bash
# Purpose: build the Linux x86-64 dedicated server. The resulting tree is what ships
# both as the downloadable archive and as the container image, so the two are cut
# from one artifact and cannot drift.
#
# The version matters here in a way it does not for a client build: a server
# advertises it in the connection-approval payload, and a client whose version
# differs is refused with GameVersionMismatch. Server and client must be built at
# the same version or nobody can join.
set -euo pipefail

PROJECT_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
# shellcheck source=scripts/unity/editor-path.sh
source "$PROJECT_ROOT/scripts/unity/editor-path.sh"
OUTPUT_PATH="${1:-${UNITY_LINUX_SERVER_BUILD_OUTPUT:-$PROJECT_ROOT/Builds/LinuxServer/BlockiverseServer}}"
BASE_VERSION_FILE="$PROJECT_ROOT/ProjectSettings/BlockiverseVersion.txt"

if [ ! -x "$UNITY_EDITOR" ]; then
  {
    echo "Unity editor not found or not executable: $UNITY_EDITOR"
    echo "Install Unity Hub, then install Unity $EDITOR_VERSION with the"
    echo "Linux Dedicated Server Build Support module (module id: linux-server)."
    echo "Set UNITY_EDITOR to the Unity executable path if it is installed elsewhere."
  } >&2
  exit 127
fi

case "$UNITY_EDITOR" in
  */Contents/MacOS/Unity) playback_engines="$(dirname "$UNITY_EDITOR")/../../../PlaybackEngines" ;;
  *) playback_engines="$(dirname "$UNITY_EDITOR")/Data/PlaybackEngines" ;;
esac
if [ ! -d "$playback_engines/LinuxStandaloneSupport/Variations/linux64_server_nondevelopment_mono" ] &&
   [ ! -d "$playback_engines/LinuxStandaloneSupport/Variations/linux64_server_nondevelopment_il2cpp" ]; then
  echo "Install Linux Dedicated Server Build Support (linux-server) for Unity $EDITOR_VERSION." >&2
  exit 69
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

# Use the same default as the development APK. Connection approval compares
# the full game version, including its prerelease suffix.
client_version="$(sed -n 's/^  bundleVersion: //p' "$PROJECT_ROOT/ProjectSettings/ProjectSettings.asset" | tr -d '\r')"
BLOCKIVERSE_SERVER_VERSION="${BLOCKIVERSE_SERVER_VERSION:-$client_version}"
if ! [[ "$BLOCKIVERSE_SERVER_VERSION" =~ ^[0-9]+\.[0-9]+\.[0-9]+([-+][A-Za-z0-9.-]+)*$ ]]; then
  echo "Set BLOCKIVERSE_SERVER_VERSION to the matching client version." >&2
  exit 64
fi

mkdir -p "$(dirname "$OUTPUT_PATH")"
OUTPUT_PATH="$(cd "$(dirname "$OUTPUT_PATH")" && pwd)/$(basename "$OUTPUT_PATH")"

unity_args=(
  -batchmode
  -nographics
  -blockiverseExitAfterReload
  -buildTarget Linux64
  -projectPath "$PROJECT_ROOT"
  -executeMethod Blockiverse.Editor.BlockiverseBuildSmoke.BuildLinuxServer
  -blockiverseBuildOutput "$OUTPUT_PATH"
  -blockiverseBuildVersionName "$BLOCKIVERSE_SERVER_VERSION"
  -logFile "${UNITY_BUILD_LOG:--}"
)

{
  echo "Building Blockiverse Linux dedicated server"
  echo "  output:  $OUTPUT_PATH"
  echo "  version: $BLOCKIVERSE_SERVER_VERSION"
  echo "  note:    clients must be built at this same version or joins are refused"
}

"$UNITY_EDITOR" "${unity_args[@]}"

# The build regenerates Server.unity, so check the scene that was actually just built rather than
# whatever was on disk beforehand.
#
# This catches a failure mode no test can: a component whose script lives in an assembly excluded
# from LinuxStandalone64 deserializes as "The referenced script on this Behaviour is missing!" on
# every server start. The build SUCCEEDS -- it is a runtime log line, not a compile error -- so
# without this gate a broken artifact ships green. The shared network manager prefab carries exactly
# such a component (SurvivalVitalsRuntime, from Blockiverse.Gameplay).
python_bin=""
for candidate in python3 python; do
  if "$candidate" -c 'import sys; sys.exit(sys.version_info < (3, 6))' >/dev/null 2>&1; then
    python_bin="$candidate"
    break
  fi
done
if [ -n "$python_bin" ]; then
  echo "Checking the generated server scene for components from excluded assemblies"
  if ! "$python_bin" "$PROJECT_ROOT/scripts/unity/check-prefab-assemblies.py" \
      --platform LinuxStandalone64 \
      --assets "$PROJECT_ROOT/Assets" \
      --asset "$PROJECT_ROOT/Assets/Blockiverse/Scenes/Server.unity"; then
    {
      echo
      echo "The server scene contains components the server build cannot load."
      echo "Strip them in BlockiverseProjectBootstrapper.Server.StripClientOnlyComponents."
    } >&2
    exit 65
  fi
  # Both scenes instantiate the same network manager prefab and are configured by one method, so
  # they agree by construction -- this makes that structural, instead of something to remember.
  echo "Checking client/server Netcode connection-config parity"
  if ! "$python_bin" "$PROJECT_ROOT/scripts/unity/check-netcode-config-parity.py"; then
    {
      echo
      echo "A scene overrides a NetworkConfig field that Netcode hashes into the connection config."
      echo "Clients would be dropped before approval, with no rejection reason on either side."
    } >&2
    exit 65
  fi
else
  echo "Warning: Python 3 is unavailable. Skipped server scene and netcode parity checks." >&2
fi

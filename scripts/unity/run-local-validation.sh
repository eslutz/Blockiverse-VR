#!/usr/bin/env bash
# Purpose: local pre-review validation wrapper. This script runs repository
# shell syntax checks, the full local Unity test gate, and a development APK
# build. Use it before pushing Unity-impacting changes when local Unity
# licensing and Android build support are healthy.
set -euo pipefail

PROJECT_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
APK_PATH="${1:-/tmp/blockiverse-vr-development.apk}"

cd "$PROJECT_ROOT"

for script in scripts/unity/*.sh; do
  bash -n "$script"
done
source "$PROJECT_ROOT/scripts/unity/editor-path.sh"
export UNITY_EDITOR
python_bin=""
for candidate in python3 python; do
  if "$candidate" -c 'import sys; sys.exit(sys.version_info < (3, 10))' >/dev/null 2>&1; then
    python_bin="$candidate"
    break
  fi
done
[ -n "$python_bin" ] || { echo "Python 3.10+ required for packaged resource verification." >&2; exit 1; }
export GIT_BASH="${GIT_BASH:-$(command -v bash)}"
"$python_bin" -B scripts/unity/local_gate.py "$APK_PATH"

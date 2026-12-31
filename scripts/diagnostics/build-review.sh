#!/usr/bin/env bash
# Build the review app from the current commit and print what is inside it.
# Usage: UNITY_EDITOR=<Unity> ANDROID_PLAYER=<.../AndroidPlayer> build-review.sh [<output folder>]
# A build can leave generated files changed. They are listed at the end and not touched.
set -uo pipefail
cd "$(dirname "$0")/../.."
[ -z "$(git status --porcelain)" ] || { echo "Commit first, so the build matches a commit."; git status --short; exit 1; }
APK=${1:-Builds/Android}/$(git rev-parse --short=8 HEAD)-review.apk
mkdir -p TestResults/Diagnostics
bash scripts/unity/build-development-apk.sh "$APK" --review > TestResults/Diagnostics/build-review.log 2>&1 ||
  { tail -20 TestResults/Diagnostics/build-review.log; exit 1; }
bash scripts/diagnostics/apk-identity.sh "$APK" || exit 1
echo "$APK"
git status --short

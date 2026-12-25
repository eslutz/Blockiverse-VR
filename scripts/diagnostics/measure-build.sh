#!/usr/bin/env bash
# Measure one review build on the headset: the walking route first, while it is cool, then the fixed
# views. About 20 minutes. The rules and the owner's approval of quest-measure.sh apply.
# Usage: measure-build.sh --serial <serial> --adb <adb> --apk <review.apk> --out <folder> --label <name>
set -uo pipefail
here=$(cd "$(dirname "$0")" && pwd)
OUT= LABEL= pass=()
while [ $# -gt 1 ]; do
  case "$1" in --out) OUT=$2 ;; --label) LABEL=$2 ;; --mode) echo "Runs both modes."; exit 2 ;; *) pass+=("$1" "$2") ;; esac; shift 2
done
[ -n "$OUT" ] && [ -n "$LABEL" ] || { sed -n '2,5p' "$0"; exit 2; }
for mode in timing probe; do
  bash "$here/quest-measure.sh" "${pass[@]}" --out "$OUT" --label "$mode-$LABEL" --mode $mode || exit $?
done
native() { cygpath -m "$1" 2>/dev/null || echo "$1"; }
python "$here/quest_gpu_legs.py" "$(native "$OUT")" "timing-$LABEL"
python "$here/quest_compare_legs.py" "$(native "$OUT/timing-$LABEL.json")"
python "$here/quest_probe.py" "$(native "$OUT")" "probe-$LABEL"
echo "Shader errors in the log, if any. A broken shader can look fast:"
grep -haiE "shader.*(error|not supported|failed)|pipeline.*(fail|error)" "$OUT/timing-$LABEL.log" "$OUT/probe-$LABEL.log" | sort | uniq -c | head
exit 0

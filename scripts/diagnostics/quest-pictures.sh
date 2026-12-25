#!/usr/bin/env bash
# Save what the review app shows on the headset, every few seconds, until the app closes. Start it next to
# quest-measure.sh --mode probe, then name the pictures with quest_name_pictures.py. Taking pictures
# slows the app down, so never use that run for timing. It captures only while the review app is in front.
# Usage: quest-pictures.sh --serial <serial> --adb <adb> --out <new folder> [--every 9] [--wait 600]
set -uo pipefail
export MSYS_NO_PATHCONV=1
SERIAL= ADB= OUT= EVERY=9 WAIT=600
while [ $# -gt 1 ]; do
  case "$1" in --serial) SERIAL=$2 ;; --adb) ADB=$2 ;; --out) OUT=$2 ;; --every) EVERY=$2 ;; --wait) WAIT=$2 ;;
    *) echo "Unknown option $1" >&2; exit 2 ;; esac; shift 2
done
[ -n "$SERIAL" ] && [ -x "$ADB" ] && [ -n "$OUT" ] && [ ! -e "$OUT" ] || { sed -n '2,6p' "$0"; exit 2; }
mkdir -p "$OUT"
front() { "$ADB" -s "$SERIAL" shell dumpsys activity activities </dev/null 2>/dev/null | grep -m1 -E 'topResumedActivity|mResumedActivity' | grep -q 'dev.ericslutz.blockiversevr.review/'; }
until front; do [ $SECONDS -gt "$WAIT" ] && { echo "The review app never came to the front."; exit 1; }; sleep 2; done
n=0
while front; do
  at=$("$ADB" -s "$SERIAL" shell date +%H%M%S </dev/null | tr -d '\r')
  "$ADB" -s "$SERIAL" exec-out screencap -p </dev/null > "$OUT/$at.png" && n=$((n + 1))
  sleep "$EVERY"
done
echo "$n pictures in $OUT"

#!/bin/bash
# Builds the Linux (x86_64) player and packs it as a .tar.gz. Runs on macOS or Linux, from anywhere:
#   tools/build-linux.sh          release player
#   tools/build-linux.sh --dev    development player (needed for -rts-aitest, -rts-stress and the other test flags)
# Needs Unity 6000.6.11f1 with the "Linux Build Support (Mono)" module (Unity Hub > Installs > Add modules).
# Set UNITY to the editor binary if it isn't in the usual Hub location. Unity must not have this project open.
# Output: Builds/Linux/ (the player) and Builds/ShatteredMeridian-linux-x86_64.tar.gz; log in Logs/build-linux.log.
set -u
ROOT=$(cd "$(dirname "$0")/.." && pwd)
VERSION=$(sed -n 's/^m_EditorVersion: //p' "$ROOT/ProjectSettings/ProjectVersion.txt")
if [ -z "${UNITY:-}" ]; then
  for c in "/Applications/Unity/Hub/Editor/$VERSION/Unity.app/Contents/MacOS/Unity" \
           "$HOME/Unity/Hub/Editor/$VERSION/Editor/Unity" \
           "/opt/unity/Editor/Unity"; do
    [ -x "$c" ] && { UNITY=$c; break; }
  done
fi
[ -n "${UNITY:-}" ] && [ -x "$UNITY" ] || { echo "Unity $VERSION not found; set UNITY to the editor binary."; exit 2; }

DEV=""; SUFFIX=""
[ "${1:-}" = "--dev" ] && { DEV="-rts-dev"; SUFFIX="-dev"; }
OUT=$ROOT/Builds/Linux
LOG=$ROOT/Logs/build-linux.log
rm -rf "$OUT"; mkdir -p "$OUT" "$ROOT/Logs"

echo "== building Linux player with $UNITY"
"$UNITY" -batchmode -nographics -projectPath "$ROOT" -quit -logFile "$LOG" \
  -buildTarget Linux64 -executeMethod RTS.EditorTools.BuildTools.BuildLinux -rts-out "$OUT/ShatteredMeridian.x86_64" $DEV
code=$?
if ! grep -q "RTS build: Succeeded" "$LOG" || [ $code != 0 ]; then
  echo "FAILED (unity exit $code). See $LOG"
  grep -E "error CS|RTS build:|not installed" "$LOG" | sort -u | head -20
  exit 1
fi

TAR=$ROOT/Builds/ShatteredMeridian-linux-x86_64$SUFFIX.tar.gz
rm -f "$TAR"
tar -czf "$TAR" -C "$ROOT/Builds" Linux || exit 1
echo "built $OUT/ShatteredMeridian.x86_64"
echo "packed $TAR ($(du -h "$TAR" | cut -f1))"
echo "On Linux: tar -xzf $(basename "$TAR") && ./Linux/ShatteredMeridian.x86_64"

#!/bin/zsh
# Green check for this project on macOS, run from the repo root:  tools/verify.sh [--bench]
# 1. batch compile + project setup (fails on any compile error or any warning from Assets/Game)
# 2. development macOS player build
# 3. headless smoke test of both scenarios (20 s each, 4x speed, staged battle, pause/resume): fails on any exception
# 4. with --bench: 150-a-side stress benchmark in a 1920x1080 window, High and Low tiers
# Unity must not have this project open. Output goes to Logs/ and Builds/verify/.
set -u
UNITY=${UNITY:-/Applications/Unity/Hub/Editor/6000.6.11f1/Unity.app/Contents/MacOS/Unity}
ROOT=$(cd "$(dirname "$0")/.." && pwd)
OUT=$ROOT/Builds/verify
mkdir -p $ROOT/Logs $OUT
fail=0

echo "== compile + setup"
"$UNITY" -batchmode -nographics -projectPath "$ROOT" -quit -logFile "$ROOT/Logs/verify-compile.log" -executeMethod RTS.EditorTools.EditorSetup.Setup
errs=$(grep -c "error CS" "$ROOT/Logs/verify-compile.log")
warns=$(grep -E "warning CS" "$ROOT/Logs/verify-compile.log" | grep "Assets/Game" | sort -u | wc -l | tr -d ' ')
echo "compile errors: $errs, warnings in Assets/Game: $warns"
grep -E "error CS|warning CS.*Assets/Game" "$ROOT/Logs/verify-compile.log" | sort -u | head -20
[ "$errs" = 0 ] && [ "$warns" = 0 ] || fail=1

echo "== player build"
"$UNITY" -batchmode -nographics -projectPath "$ROOT" -quit -logFile "$ROOT/Logs/verify-build.log" -executeMethod RTS.EditorTools.BuildTools.BuildMac -rts-out "$OUT/RTS.app"
grep -E "RTS build" "$ROOT/Logs/verify-build.log" | tail -1
PLAYER=$(ls "$OUT/RTS.app/Contents/MacOS/"* 2>/dev/null | head -1)
[ -n "$PLAYER" ] || { echo "build failed"; exit 1; }

echo "== smoke tests"
for sc in skirmish holdout; do
  perl -e 'alarm 120; exec @ARGV' "$PLAYER" -batchmode -nographics -logFile "$ROOT/Logs/verify-$sc.log" -rts-start $sc -rts-fast 4 -rts-quit-after 20 > /dev/null 2>&1
  ex=$(grep -c "Exception" "$ROOT/Logs/verify-$sc.log")
  done_line=$(grep "RTS smoke test" "$ROOT/Logs/verify-$sc.log")
  echo "$sc: $ex exception lines | ${done_line:-NO COMPLETION LINE}"
  [ "$ex" = 0 ] && [ -n "$done_line" ] || { fail=1; grep -B2 -A8 "Exception" "$ROOT/Logs/verify-$sc.log" | head -30; }
done

if [ "${1:-}" = "--bench" ]; then
  echo "== benchmark (150 a side)"
  for q in high low; do
    perl -e 'alarm 120; exec @ARGV' "$PLAYER" -screen-fullscreen 0 -screen-width 1920 -screen-height 1080 -logFile "$ROOT/Logs/verify-bench-$q.log" -rts-stress 150 -rts-quality $q > /dev/null 2>&1
    grep "RTS stress" "$ROOT/Logs/verify-bench-$q.log"
  done
fi

[ $fail = 0 ] && echo "== GREEN" || echo "== NOT GREEN"
exit $fail

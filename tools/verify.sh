#!/bin/bash
# Green check for this project on macOS or Linux, run from anywhere:  tools/verify.sh [--bench]
#  1. batch compile (fails on any compile error, any warning from Assets/Game, or a Unity failure exit)
#  2. EditMode unit tests (Assets/Game/Tests/EditMode)
#  3. development player build for this OS, macOS or Linux x86_64 (must log "RTS build: Succeeded")
#  4. headless smoke test of both scenarios and campaign mission 3 (20 s, 4x speed, staged battle, pause/resume): no exceptions, must finish
#  5. phone-layout run: touch on, phone DPI and notch, Low tier, screenshots incl. the folded HUD: no exceptions
#  5b. campaign screens at 1280x720 touch with a notch: screenshots, every element inside the safe area
#  6. short stress run (50 a side): no exceptions, must finish
#  6b. ability and research test (-rts-abilitytest): every check must pass
#  6b1. worker automation (-rts-workertest): idle workers back to mining, ore and flux shared
#  6b4. weekly mutations (-rts-mutationtest): every rotation entry applies and scores
#  6b2. phone army cap: an AI-vs-AI skirmish at Squad size never goes over the cap
#  6b5. playtest log written by a skirmish; tools/playtest_report.py --selftest
#  6b3. commanders (-rts-commandertest): squad following, release and Follow, respawn
#  6c. campaign test (each mission scripted to victory, unlocks) and save test (save, clear, load, compare)
#  7. with --bench: the 150-a-side benchmark on High and Low (numbers only)
# Unity must not have this project open. Output: Logs/verify-*.log, Builds/verify/. Old output is removed first,
# so a failed step can never be hidden by an earlier run's files.
# Unity is looked for in the usual Hub folder for the project's editor version; set UNITY to the editor binary otherwise.
# Linux needs the "Linux Build Support (Mono)" module. The phone, campaign-screen and stress runs open a window:
# with no display (DISPLAY/WAYLAND_DISPLAY unset) they run under xvfb-run, so install xvfb on a headless machine.
set -u
ROOT=$(cd "$(dirname "$0")/.." && pwd)
OUT=$ROOT/Builds/verify
VERSION=$(sed -n 's/^m_EditorVersion: //p' "$ROOT/ProjectSettings/ProjectVersion.txt")
OS=$(uname -s)
case $OS in
  Darwin) TARGET_ARGS=(); BUILD_METHOD=BuildMac; BUILD_OUT=$OUT/RTS.app ;;
  Linux)  TARGET_ARGS=(-buildTarget Linux64); BUILD_METHOD=BuildLinux; BUILD_OUT=$OUT/Linux/RTS.x86_64 ;;
  *) echo "Unsupported OS: $OS (macOS or Linux only)"; exit 2 ;;
esac
if [ -z "${UNITY:-}" ]; then
  for c in "/Applications/Unity/Hub/Editor/$VERSION/Unity.app/Contents/MacOS/Unity" \
           "$HOME/Unity/Hub/Editor/$VERSION/Editor/Unity" \
           "/opt/unity/Editor/Unity"; do
    [ -x "$c" ] && { UNITY=$c; break; }
  done
fi
[ -n "${UNITY:-}" ] && [ -x "$UNITY" ] || { echo "Unity $VERSION not found; set UNITY to the editor binary."; exit 2; }
# windowed player runs on a Linux machine with no display go through a virtual X server
DISPLAY_WRAP=()
if [ "$OS" = Linux ] && [ -z "${DISPLAY:-}" ] && [ -z "${WAYLAND_DISPLAY:-}" ]; then
  command -v xvfb-run > /dev/null || { echo "No display and no xvfb-run; install xvfb (sudo apt install xvfb) or run from a desktop session."; exit 2; }
  DISPLAY_WRAP=(xvfb-run -a -s "-screen 0 1920x1080x24")
  echo "no display: windowed runs use xvfb-run"
fi
rm -rf "$OUT" "$ROOT"/Logs/verify-*
mkdir -p "$ROOT/Logs" "$OUT"
fail=0
step_fail() { echo "FAILED: $1"; fail=1; }

if pgrep -if "Unity.*-projectPath $ROOT/?( |$)" > /dev/null; then
  echo "Unity has this project open; close it first."; exit 2
fi

echo "== compile"
perl -e 'alarm 1200; exec @ARGV' "$UNITY" -batchmode -nographics -projectPath "$ROOT" ${TARGET_ARGS[@]+"${TARGET_ARGS[@]}"} -quit -logFile "$ROOT/Logs/verify-compile.log"
code=$?
errs=$(grep -c "error CS" "$ROOT/Logs/verify-compile.log")
warns=$(grep -E "warning CS" "$ROOT/Logs/verify-compile.log" | grep "Assets/Game" | sort -u | wc -l | tr -d ' ')
echo "unity exit $code, compile errors: $errs, warnings in Assets/Game: $warns"
grep -E "error CS|warning CS.*Assets/Game" "$ROOT/Logs/verify-compile.log" | sort -u | head -20
[ $code = 0 ] && [ "$errs" = 0 ] && [ "$warns" = 0 ] || step_fail compile
[ $fail = 0 ] || { echo "== NOT GREEN"; exit 1; }

echo "== EditMode tests"
if [ -d "$ROOT/Assets/Game/Tests" ]; then
rm -f "$ROOT/Logs/verify-tests.xml"
perl -e 'alarm 1200; exec @ARGV' "$UNITY" -batchmode -nographics -projectPath "$ROOT" ${TARGET_ARGS[@]+"${TARGET_ARGS[@]}"} -runTests -testPlatform EditMode -testResults "$ROOT/Logs/verify-tests.xml" -logFile "$ROOT/Logs/verify-tests.log"
code=$?
if [ -f "$ROOT/Logs/verify-tests.xml" ]; then
  summary=$(grep -m1 -o '<test-run[^>]*>' "$ROOT/Logs/verify-tests.xml")
  total=$(echo "$summary" | sed -n 's/.* total="\([0-9]*\)".*/\1/p'); failed=$(echo "$summary" | sed -n 's/.* failed="\([0-9]*\)".*/\1/p')
  echo "unity exit $code, tests: $total run, $failed failed"
  [ "$failed" = 0 ] && [ "${total:-0}" -gt 0 ] && [ $code = 0 ] || { step_fail tests; grep -B1 -A6 'result="Failed"' "$ROOT/Logs/verify-tests.xml" | grep -E "fullname|message" | head -20; }
else
  step_fail "tests (no results file, unity exit $code)"
fi
else
  echo "no tests folder; skipped"
fi

echo "== player build"
perl -e 'alarm 1200; exec @ARGV' "$UNITY" -batchmode -nographics -projectPath "$ROOT" ${TARGET_ARGS[@]+"${TARGET_ARGS[@]}"} -quit -logFile "$ROOT/Logs/verify-build.log" -executeMethod RTS.EditorTools.BuildTools.$BUILD_METHOD -rts-out "$BUILD_OUT" -rts-dev
code=$?
grep -q "RTS build: Succeeded" "$ROOT/Logs/verify-build.log" && [ $code = 0 ] || { step_fail "player build (unity exit $code)"; echo "== NOT GREEN"; exit 1; }
if [ "$OS" = Darwin ]; then PLAYER=$(ls "$BUILD_OUT/Contents/MacOS/"* | head -1); else PLAYER=$BUILD_OUT; fi
[ -n "$PLAYER" ] && [ -x "$PLAYER" ] || { step_fail "player build (no player at $BUILD_OUT)"; echo "== NOT GREEN"; exit 1; }
echo "built $PLAYER"

# run_player NAME COMPLETION-PATTERN ARGS...  (fails on a missing log, any exception, failed assert or logged error,
# or no completion line). RUN_TIMEOUT (seconds, default 150) limits each run.
run_player() {
  local name=$1 pattern=$2; shift 2
  ${DISPLAY_WRAP[@]+"${DISPLAY_WRAP[@]}"} perl -e "alarm ${RUN_TIMEOUT:-150}; exec @ARGV" "$PLAYER" -logFile "$ROOT/Logs/verify-$name.log" "$@" > /dev/null 2>&1
  local log="$ROOT/Logs/verify-$name.log"
  [ -f "$log" ] || { step_fail "$name (no log)"; return; }
  local ex=$(grep -cE "Exception|Assertion failed|Debug:LogError" "$log") done_line=$(grep -m1 -E "$pattern" "$log")
  echo "$name: $ex exception/error lines | ${done_line:-NO COMPLETION LINE}"
  [ "$ex" = 0 ] && [ -n "$done_line" ] || { step_fail $name; grep -B3 -A6 -E "Exception|Assertion failed|Debug:LogError" "$log" | head -30; }
}

echo "== smoke tests"
for sc in skirmish holdout mission3; do
  run_player $sc "RTS smoke test" -batchmode -nographics -rts-start $sc -rts-fast 4 -rts-quit-after 20 -rts-pausecheck
done

echo "== phone layout (touch, iPhone 15 DPI and notch, Low tier)"
run_player phone "RTS screenshot: .*6-folded" -screen-fullscreen 0 -screen-width 1278 -screen-height 590 -rts-start skirmish -rts-touch on -rts-dpi 230 -rts-safe 88,88,0,32 -rts-quality low -rts-shots "$OUT/phone-shots"

echo "== campaign screens on a 16:9 touch screen with a notch (no DPI: the 1280-wide touch layout)"
run_player campaignshots "RTS campaign shots: PASS" -screen-fullscreen 0 -screen-width 1280 -screen-height 720 -rts-touch on -rts-safe 88,88,0,32 -rts-campaignshots "$OUT/campaign-shots"

echo "== short stress run (50 a side)"
run_player stress "RTS stress test" -screen-fullscreen 0 -screen-width 1280 -screen-height 720 -rts-stress 50

echo "== ability and research test"
run_player abilities "RTS ability test: .*passed" -batchmode -nographics -rts-abilitytest

echo "== phone army cap (one AI-vs-AI skirmish in Squad size: neither side may go over the cap)"
RUN_TIMEOUT=240 run_player squadai "RTS aitest army: .*size=squad" -batchmode -nographics -rts-aitest 480 -rts-army squad -rts-ai-p0 hard -rts-ai-p1 hard -rts-step 0.1

echo "== playtest log (a skirmish writes match lines) and the report tool's own check"
rm -f "$OUT/playtest.jsonl"
run_player playtest "RTS smoke test" -batchmode -nographics -rts-start skirmish -rts-fast 4 -rts-quit-after 12 -rts-playtestlog "$OUT/playtest.jsonl"
grep -q '"event":"match_start"' "$OUT/playtest.jsonl" 2>/dev/null && echo "playtest log: match_start written" || step_fail "playtest log (no match_start in $OUT/playtest.jsonl)"
python3 -I "$ROOT/tools/playtest_report.py" --selftest || step_fail "playtest report selftest"

echo "== worker automation (stopped workers go back to work, spread over ore and flux)"
RUN_TIMEOUT=120 run_player workers "RTS worker test: PASS" -batchmode -nographics -rts-workertest

echo "== commanders (squad skirmish: commanders, followers, release and Follow, respawn)"
RUN_TIMEOUT=120 run_player commanders "RTS commander test: PASS" -batchmode -nographics -rts-commandertest

echo "== weekly mutations (each one: mutators applied, a wave scaled, a scored end)"
RUN_TIMEOUT=180 run_player mutations "RTS mutation test: PASS" -batchmode -nographics -rts-mutationtest

echo "== match pacing (opening milestones, the decisive-moment offer: final twist and claim victory)"
run_player pacing "RTS pacing test: PASS" -batchmode -nographics -rts-pacingtest

echo "== opening doctrine (the pick holds the match, applies, survives a load)"
run_player doctrine "RTS doctrine test: PASS" -batchmode -nographics -rts-doctrinetest

echo "== faction powers (Mandate by defending, Barrage and Hush on a group, rising cost)"
run_player powers "RTS power test: PASS" -batchmode -nographics -rts-powertest

echo "== keystones (one per tier, the other closes, effects apply, a load keeps them)"
run_player keystones "RTS keystone test: PASS" -batchmode -nographics -rts-keystonetest

echo "== medal drills (each sets up, its goal ends it with a medal, no saves)"
run_player drills "RTS drill test: PASS" -batchmode -nographics -rts-drilltest

echo "== the Gauntlet (a fight from the map, boons and twists, saved between fights, leaving loses)"
run_player gauntlet "RTS gauntlet test: PASS" -batchmode -nographics -rts-gauntlettest

echo "== campaign and save checks"
RUN_TIMEOUT=360 run_player campaigntest "RTS campaign test: PASS" -batchmode -nographics -rts-campaigntest
RUN_TIMEOUT=240 run_player savetest "RTS save test: PASS" -batchmode -nographics -rts-savetest

if [ "${1:-}" = "--bench" ]; then
  echo "== benchmark (150 a side, 1920x1080; desktop Low has no 70% render scale, that's phones only)"
  for q in high low; do
    ${DISPLAY_WRAP[@]+"${DISPLAY_WRAP[@]}"} perl -e 'alarm 150; exec @ARGV' "$PLAYER" -screen-fullscreen 0 -screen-width 1920 -screen-height 1080 -logFile "$ROOT/Logs/verify-bench-$q.log" -rts-stress 150 -rts-quality $q > /dev/null 2>&1
    grep "RTS stress" "$ROOT/Logs/verify-bench-$q.log" || echo "bench $q: no result"
  done
fi

[ $fail = 0 ] && echo "== GREEN" || echo "== NOT GREEN"
exit $fail

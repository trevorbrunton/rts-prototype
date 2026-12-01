#!/bin/zsh
# Self-play: many fast, repeatable AI-vs-AI skirmishes, then a markdown report.
#   tools/selfplay.sh ROUND [MATCHES_PER_PAIRING] [PARALLEL]
# Builds a development player, plays every difficulty pairing (mirrors and cross) with factions swapped
# every other match, so each slot plays each faction exactly half the time (MATCHES_PER_PAIRING must be even).
# Writes logs to Logs/selfplay/<round>/ and the report to docs/selfplay/<round>-data.md.
# Each match: fixed 1/30 s step, seeded, 1500 s game-time limit (timeouts are scored on army and structures).
set -u
ROUND=${1:?round name, e.g. round-1}; N=${2:-20}; PAR=${3:-8}
UNITY=${UNITY:-/Applications/Unity/Hub/Editor/6000.6.11f1/Unity.app/Contents/MacOS/Unity}
ROOT=$(cd "$(dirname "$0")/.." && pwd)
OUT=$ROOT/Logs/selfplay/$ROUND
(( N % 2 == 0 )) || { echo "MATCHES_PER_PAIRING must be even so both slots play both factions equally"; exit 1; }
rm -rf "$OUT"; mkdir -p "$OUT" "$ROOT/docs/selfplay"
perl -e 'alarm 1200; exec @ARGV' "$UNITY" -batchmode -nographics -projectPath "$ROOT" -quit -logFile "$OUT/build.log" -executeMethod RTS.EditorTools.BuildTools.BuildMac -rts-out "$ROOT/Builds/selfplay/RTS.app"
grep -q "RTS build: Succeeded" "$OUT/build.log" || { echo "build failed"; exit 1; }
PLAYER=$(ls "$ROOT/Builds/selfplay/RTS.app/Contents/MacOS/"* | head -1)

PAIRS=(easy:easy normal:normal hard:hard hard:normal normal:easy hard:easy)
# matches per process. The player swaps factions every other match, starting with the faction given; each batch
# starts on faction (start % 2), so slot 0's faction follows the seed's parity across batches of any size and the
# split is exactly even whenever MATCHES_PER_PAIRING is.
BATCH=5
jobs_list=()
for pair in $PAIRS; do
  p0=${pair%%:*}; p1=${pair##*:}
  for ((start=0; start<N; start+=BATCH)); do
    seed=$((1000 + start)); count=$(( N - start < BATCH ? N - start : BATCH ))
    jobs_list+=("$p0 $p1 $seed $count $((start % 2))")
  done
done
echo "running ${#jobs_list} jobs ($N matches per pairing, ${#PAIRS} pairings), $PAR at a time"
i=0
for job in $jobs_list; do
  set -- ${=job}
  log="$OUT/$1-vs-$2-seed$3.log"
  ( perl -e 'alarm 1500; exec @ARGV' "$PLAYER" -batchmode -nographics -logFile "$log" -rts-aitest 1500 -rts-ai-p0 $1 -rts-ai-p1 $2 -rts-faction $5 -rts-seed $3 -rts-matches $4 > /dev/null 2>&1 ) &
  i=$((i+1))
  if (( i % PAR == 0 )); then wait; fi
done
wait
# every process must log as many result lines as matches it was asked for; flag the ones that didn't (crash or
# time limit) before the report, which lists them too
rm -f "$OUT/incomplete.txt"
for job in $jobs_list; do
  set -- ${=job}
  log="$OUT/$1-vs-$2-seed$3.log"
  got=$(grep -c "RTS aitest result:" "$log" 2>/dev/null); got=${got:-0}
  if (( got != $4 )); then echo "$(basename "$log"): $got of $4 results" | tee -a "$OUT/incomplete.txt"; fi
done
[ -f "$OUT/incomplete.txt" ] && echo "WARNING: incomplete batches (above); the report covers only the matches that finished"
python3 -I "$ROOT/tools/selfplay_report.py" "$OUT" "$ROOT/docs/selfplay/$ROUND-data.md" "$ROUND"

#!/bin/zsh
# Self-play: many fast, repeatable AI-vs-AI skirmishes, then a markdown report.
#   tools/selfplay.sh ROUND [MATCHES_PER_PAIRING] [PARALLEL]
# Builds a development player, plays every difficulty pairing (mirrors and cross) with factions swapped
# every other match, writes logs to Logs/selfplay/<round>/ and the report to docs/selfplay/<round>-data.md.
# Each match: fixed 1/30 s step, seeded, 1500 s game-time limit (timeouts are scored on army and structures).
set -u
ROUND=${1:?round name, e.g. round-1}; N=${2:-20}; PAR=${3:-8}
UNITY=${UNITY:-/Applications/Unity/Hub/Editor/6000.6.11f1/Unity.app/Contents/MacOS/Unity}
ROOT=$(cd "$(dirname "$0")/.." && pwd)
OUT=$ROOT/Logs/selfplay/$ROUND
rm -rf "$OUT"; mkdir -p "$OUT" "$ROOT/docs/selfplay"
perl -e 'alarm 1200; exec @ARGV' "$UNITY" -batchmode -nographics -projectPath "$ROOT" -quit -logFile "$OUT/build.log" -executeMethod RTS.EditorTools.BuildTools.BuildMac -rts-out "$ROOT/Builds/selfplay/RTS.app"
grep -q "RTS build: Succeeded" "$OUT/build.log" || { echo "build failed"; exit 1; }
PLAYER=$(ls "$ROOT/Builds/selfplay/RTS.app/Contents/MacOS/"* | head -1)

PAIRS=(easy:easy normal:normal hard:hard hard:normal normal:easy hard:easy)
BATCH=5   # matches per process
jobs_list=()
for pair in $PAIRS; do
  p0=${pair%%:*}; p1=${pair##*:}
  for ((start=0; start<N; start+=BATCH)); do
    seed=$((1000 + start))
    jobs_list+=("$p0 $p1 $seed $BATCH")
  done
done
echo "running ${#jobs_list} jobs ($N matches per pairing, ${#PAIRS} pairings), $PAR at a time"
i=0
for job in $jobs_list; do
  set -- ${=job}
  log="$OUT/$1-vs-$2-seed$3.log"
  ( perl -e 'alarm 1500; exec @ARGV' "$PLAYER" -batchmode -nographics -logFile "$log" -rts-aitest 1500 -rts-ai-p0 $1 -rts-ai-p1 $2 -rts-faction 0 -rts-seed $3 -rts-matches $4 > /dev/null 2>&1 ) &
  i=$((i+1))
  if (( i % PAR == 0 )); then wait; fi
done
wait
python3 -I "$ROOT/tools/selfplay_report.py" "$OUT" "$ROOT/docs/selfplay/$ROUND-data.md" "$ROUND"

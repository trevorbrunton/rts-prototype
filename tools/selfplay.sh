#!/bin/zsh
# Self-play: many fast, repeatable AI-vs-AI skirmishes, then a markdown report.
#   tools/selfplay.sh ROUND [MATCHES_PER_PAIRING] [PARALLEL]
# Builds a development player, plays every faction pairing against every difficulty pairing (mirrors and cross),
# with sides swapped every other match, so in each pairing each slot plays each faction exactly half the time
# (MATCHES_PER_PAIRING must be even). Writes logs to Logs/selfplay/<round>/ and the report to
# docs/selfplay/<round>-data.md. Each match: fixed 1/30 s step, seeded, 1500 s game-time limit (timeouts are scored
# on army and structures).
# Environment overrides (space-separated lists):
#   FACTIONS="0:1 0:2 1:2"    faction pairings by index (0 Compact, 1 Drift, 2 Seamkin); default: every pairing of two
#                             different factions. Add 2:2 and so on for mirror matches.
#   DIFFS="normal:normal ..." difficulty pairings, p0:p1; default: the six below.
#   MIRROR_STARTS=1           swap the two start positions (slot 0 in the far corner) without swapping factions or
#                             slots, to tell a map bias from a slot bias. Test only.
#   NO_BUILD=1                reuse the player already in Builds/selfplay instead of building it again.
#   PERTURB=eval              self-play perturbations (off, eval, train or a list; see MatchVariation.cs); default off
#   TUNING=path/to/file       balance and AI overrides for every match (see TuningOverrides.cs and tools/tune)
#   RIVAL0=unsung RIVAL1=dane rival commanders for slot 0 and slot 1 in every match (Rivals.cs: unsung, dane, rhee;
#                             default classic). Rivals stay in their slot when factions swap sides.
#   TRACE=10                  also log an "RTS aitest trace:" state line per side every TRACE game seconds (-rts-trace)
#   FEEL=1                    both sides play their difficulty's feel (DifficultyFeel.cs: reaction delay, mistakes,
#                             adaptation delay, later first scout); default off
#   BRAIN=1                   log each AI's decisions per match ("RTS aitest brain:", AI/BrainLog.cs); changes nothing
set -u
ROUND=${1:?round name, e.g. round-1}; N=${2:-20}; PAR=${3:-8}
UNITY=${UNITY:-/Applications/Unity/Hub/Editor/6000.6.11f1/Unity.app/Contents/MacOS/Unity}
ROOT=$(cd "$(dirname "$0")/.." && pwd)
OUT=$ROOT/Logs/selfplay/$ROUND
(( N % 2 == 0 )) || { echo "MATCHES_PER_PAIRING must be even so both slots play both factions equally"; exit 1; }
rm -rf "$OUT"; mkdir -p "$OUT" "$ROOT/docs/selfplay"
if [ "${NO_BUILD:-0}" = 1 ]; then
  [ -d "$ROOT/Builds/selfplay/RTS.app" ] || { echo "NO_BUILD=1 but no player in Builds/selfplay"; exit 1; }
else
  perl -e 'alarm 1200; exec @ARGV' "$UNITY" -batchmode -nographics -projectPath "$ROOT" -quit -logFile "$OUT/build.log" -executeMethod RTS.EditorTools.BuildTools.BuildMac -rts-out "$ROOT/Builds/selfplay/RTS.app"
  grep -q "RTS build: Succeeded" "$OUT/build.log" || { echo "build failed"; exit 1; }
fi
MIRROR=(); [ "${MIRROR_STARTS:-0}" = 1 ] && MIRROR=(-rts-mirror-starts)
PLAYER=$(ls "$ROOT/Builds/selfplay/RTS.app/Contents/MacOS/"* | head -1)

EXTRA=()
[ -n "${PERTURB:-}" ] && EXTRA+=(-rts-perturb "$PERTURB")
[ -n "${RIVAL0:-}" ] && EXTRA+=(-rts-rival0 "$RIVAL0")
[ -n "${RIVAL1:-}" ] && EXTRA+=(-rts-rival1 "$RIVAL1")
[ "${FEEL:-0}" = 1 ] && EXTRA+=(-rts-feel)
[ -n "${TRACE:-}" ] && EXTRA+=(-rts-trace "$TRACE")
[ "${BRAIN:-0}" = 1 ] && EXTRA+=(-rts-brain)
[ -n "${TUNING:-}" ] && EXTRA+=(-rts-tuning "$(cd "$(dirname "$TUNING")" && pwd)/$(basename "$TUNING")")
FPAIRS=(${=${FACTIONS:-0:1 0:2 1:2}})
PAIRS=(${=${DIFFS:-easy:easy normal:normal hard:hard hard:normal normal:easy hard:easy}})
# matches per process. The player swaps sides every other match, starting with the factions given; a batch that
# starts on an odd match number starts swapped, so slot 0's faction follows the seed's parity across batches of any
# size and the split is exactly even whenever MATCHES_PER_PAIRING is.
BATCH=5
jobs_list=()
for fpair in $FPAIRS; do
  f0=${fpair%%:*}; f1=${fpair##*:}
  for pair in $PAIRS; do
    p0=${pair%%:*}; p1=${pair##*:}
    for ((start=0; start<N; start+=BATCH)); do
      seed=$((1000 + start)); count=$(( N - start < BATCH ? N - start : BATCH ))
      if (( start % 2 == 0 )); then a=$f0; b=$f1; else a=$f1; b=$f0; fi
      jobs_list+=("$p0 $p1 $seed $count $a $b $f0$f1")
    done
  done
done
echo "running ${#jobs_list} jobs ($N matches per pairing, ${#FPAIRS} faction pairings x ${#PAIRS} difficulty pairings), $PAR at a time"
i=0
for job in $jobs_list; do
  set -- ${=job}
  log="$OUT/f$7-$1-vs-$2-seed$3.log"
  ( perl -e 'alarm 1500; exec @ARGV' "$PLAYER" -batchmode -nographics -logFile "$log" -rts-aitest 1500 -rts-ai-p0 $1 -rts-ai-p1 $2 -rts-faction $5 -rts-faction1 $6 -rts-seed $3 -rts-matches $4 $MIRROR $EXTRA > /dev/null 2>&1 ) &
  i=$((i+1))
  if (( i % PAR == 0 )); then wait; fi
done
wait
# every process must log as many result lines as matches it was asked for; flag the ones that didn't (crash or
# time limit) before the report, which lists them too
rm -f "$OUT/incomplete.txt"
for job in $jobs_list; do
  set -- ${=job}
  log="$OUT/f$7-$1-vs-$2-seed$3.log"
  got=$(grep -c "RTS aitest result:" "$log" 2>/dev/null); got=${got:-0}
  if (( got != $4 )); then echo "$(basename "$log"): $got of $4 results" | tee -a "$OUT/incomplete.txt"; fi
done
[ -f "$OUT/incomplete.txt" ] && echo "WARNING: incomplete batches (above); the report covers only the matches that finished"
python3 -I "$ROOT/tools/selfplay_report.py" "$OUT" "$ROOT/docs/selfplay/$ROUND-data.md" "$ROUND"

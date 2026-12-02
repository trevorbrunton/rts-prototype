# League search for the rival commanders (ML phase 3)

An overnight search over one rival's numbers (its launch curves, hold bar, unit weights, target values and personality dials), scored for **fun, not strength**. It never changes the game: it writes a report and a `champion.tuning` file, and a person copies the numbers they like into `Assets/Game/Scripts/AI/Rivals.cs`.

```sh
tools/tune.sh build                                 # the development player, once per code change
tools/tune.sh league --rival rhee --estimate        # matches and hours, nothing played
tools/tune.sh league --rival rhee --hours 8         # overnight; stop and rerun to resume
tools/tune.sh league --rival dane --only holdBar,edge.from,edge.to --hours 3
```

Results go to `docs/selfplay/league/<rival>/`: `report.md` (each generation and the champion against the hand-made numbers), `champion.tuning`, `generations.jsonl` (every score) and `state.json` (where to resume). Match logs go to `Logs/league/`. Run one search at a time on the Mac, and not on a night the balance loop runs.

## How it works

- **Candidates.** An evolution strategy samples versions of the rival around the current mean (6 a generation, in mirrored pairs), moves the mean toward the best half, and widens its step after a promotion and narrows it otherwise. Each number may move at most `--span` (default 25%) of its full range from the hand-made value, so the rival keeps its habit. A curve's `to` always stays above its `from`, also when only one end is searched.
- **The league.** Every candidate, and the champion, plays slot 0 at Normal against: the classic AI, the champion and the last two past champions (the same rival with their numbers, through `rival1.*` lines), the other two rivals, and the two strongest exploit builds in `docs/selfplay/tuning/exploits.json` (moved to slot 1). Each opponent is played on all three faction pairings, 2 matches each, with `-rts-perturb eval`. All versions in a generation play the same seeds.
- **Fitness.** The mean of each match's fun (FunMeter: close 0.4, comeback 0.3, lead changes up to 3 worth 0.3), minus 2 x how far the win rate falls outside: 45-65% against the classic AI, at least 45% against past champions, at least 50% against exploit builds. A version is disqualified (it scores -1 and can never be promoted or beat a qualified version) if any of its matches logs an exception (including a match that never finishes), or if fewer than 95% of its planned matches finish.
- **Promotion.** The best candidate must beat the champion by 0.03 on the generation's seeds and again on a confirm on fresh seeds (4 matches per pairing). The old champion joins the past champions.

About 170 matches a generation with no exploit file (4 opponents), about 0.3 h at 6 at once, so roughly 25 generations a night.

## Adopting a champion

Read `report.md`: the champion's numbers next to Rivals.cs, and how its fun and win rates moved. Watch a couple of its matches, check the habit still reads as written in Rivals.cs, then copy the numbers by hand and run a normal self-play report. The search runs against the game as built: rerun it after balance changes.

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
- **Benching quiet opponents** (arXiv 2307.04893). After each generation, every opponent gets a separation score. The score is the variance, across the qualified versions, of each version's mean result against it (win plus fun), minus the variance that luck alone gives a mean of that many matches. If an opponent scores under 0.002 two generations running, the versions differ against it no more than chance would make them, so it is benched. A benched opponent is played again every 5 generations, so a change in the champion can bring it back, and it returns to the league as soon as it separates the versions. The classic AI is never benched. After a promotion, the champion and past-champion slots start fresh, because the versions behind those names have changed.
- **Ratings** (arXiv 2611.28368). Every match of every version is added to a Bradley-Terry model, fitted by minorization-maximization. Each player gets one virtual drawn match against the classic AI, so a player who won or lost everything still has a finite rating. Ratings use the Elo scale, with the classic AI fixed at 1500 and 95% intervals from 100 bootstrap resamples. A past champion is rated as the same player whether it plays as a candidate or as an opponent, which links the whole league.
- **Promotion.** The best candidate must beat the champion's fitness by 0.03 on the generation's seeds and again on a confirm on fresh seeds (4 matches per pairing). It must also not be clearly weaker than the champion: its rating interval must reach the champion's rating. The search is for fun, not strength, so the build plan's "interval above the champion's rating" was relaxed to this. The confirm plays every opponent, including benched ones, so no floor goes unchecked before a promotion. Opponents benched at that point, and those whose order against the champion is already settled (the two intervals don't overlap), get about half the matches there (rounded up to an even number, at least 2). Only versions that weren't disqualified feed the ratings. The old champion joins the past champions.

About 170 matches a generation with no exploit file (4 opponents), about 0.3 h at 6 at once, so roughly 25 generations a night. `--estimate` counts every opponent, so it gives the worst case. Benched opponents make a generation shorter.

The report's generation table shows, for each generation:
- how many opponents were played, with the number skipped that generation in brackets (a benched opponent on its retry generation is played, so it isn't counted)
- **same**: the share of candidates' matches that ended as the champion's did on the same seed
- the matches played

If "same" stays near 100%, the candidates rarely change who wins. Check the fitness column before acting, because fun can still differ when the winner doesn't. If fitness barely moves too, the step is probably too small: try a larger `--span` or start sigma, rather than more generations. The Ratings table lists the classic AI, the other rivals and exploit builds, the champion, past champions, and the 5 best-rated other candidates.

## Adopting a champion

Read `report.md`: the champion's numbers next to Rivals.cs, and how its fun and win rates moved. Watch a couple of its matches, check the habit still reads as written in Rivals.cs, then copy the numbers by hand and run a normal self-play report. The search runs against the game as built: rerun it after balance changes.

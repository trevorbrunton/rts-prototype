# Balance search

`tools/tune.sh balance` finds values for a few balance dials that bring every faction matchup to its target win rate. It is item A of the [arXiv build plan](../../research/arxiv/build-plan.md). It sits beside the LLM tuning loop: the model can suggest which dials to move and how far, and the search finds the values.

## Run it

```
tools/tune.sh build
tools/tune.sh balance --estimate --dials seamkin.purl.bonusDamage:2:6:1,seamkin.purl.ore:60:90,seamkin.thrum.hp:40:60
tools/tune.sh balance --dials seamkin.purl.bonusDamage:2:6:1,seamkin.purl.ore:60:90,seamkin.thrum.hp:40:60 --hours 6 --par 8
```

- `--dials key:lo:hi[:step],...` lists the numbers to search and their bounds. Keys come from the tuning catalogue (`tools/tune.sh catalog`). Whole-number keys move in steps of 1; decimal keys default to a twentieth of the range. AI keys and on/off switches are refused, and so is a range that leaves out the value now in force.
- `--target` is a JSON file of cells. The default is [target.json](target.json): every faction pair at 50% ±10 points at Easy, Normal and Hard mirror difficulty, 9 cells. A cell's `target` is the first faction's share of points (a draw counts half), so `{"pair": "drift-seamkin", "difficulty": "hard", "target": 0.6}` asks Drift to win 60% against Seamkin on Hard.
- `--base` is tuning that stays in force under every setting. It defaults to `accepted.tuning`, so the search starts from the game as the loop has left it. The dials' own lines come after it and win.
- `--hours` stops starting new settings after that long, including during the starting design (counted from this start, so a resumed run gets the full time again); `--iterations` caps the number of search settings (default 40).
- `--check-seed` (default 91000) is the first seed of the final check. Give a later search its own, for example 92000, so it isn't checked on the same luck as the last one.
- `--min-matches` / `--max-matches` (default 6 / 20) are matches per cell for each setting, `--check-matches` (default 40) for the final check.
- A run keeps `state.json` in `--out` (default `docs/selfplay/tuning/balance/`) after every setting, so running the same command again resumes. A resume must use the same dials and bounds, target, base tuning and `--perturb`. Anything else is refused, so use another `--out`. Jobs that time out or crash are listed in the report.

## What it does

1. **Starting design.** The values in force first (played exactly, even if they sit off the step grid), then `2 × dials` settings spread over the ranges (a Latin hypercube), each at `--min-matches` per cell.
2. **Model.** One Gaussian process per cell models that cell's win share as a smooth function of the dials. Each measurement counts according to its binomial noise, so a 6-match result counts for less than a 20-match one. This is why the search models each cell rather than the overall loss: a 6-match cell is off by about 20 points by chance alone, but its win share still moves smoothly with a dial.
3. **Loss.** For each cell, the squared distance outside its tolerance, plus a quarter of the plain squared distance (so settings that are all inside still rank), averaged over cells. This is paper 1's matchup-matrix loss with a tolerance band. A setting where any match throws an exception is never chosen and never played again.
4. **Next setting.** 800 candidates (random ones, plus small moves around the current best) are scored by Expected Improvement: the average amount, over 48 draws from the cell models, by which the candidate would beat the best expected loss so far. Every candidate is scored on the same 48 draws. The winner plays between `--min-matches` and `--max-matches` per cell, with more matches when its Expected Improvement is larger. This follows paper 2's adaptive replication.
5. **Check.** The setting the model expects to be best and the values in force both play `--check-matches` per cell on the same fresh seeds, which no search setting has used. **Passed** means:
   - every cell finished at least 95% of its planned matches (a short cell can't pass on what is left)
   - no exceptions
   - every cell's 90% interval overlaps its band
   - a loss no worse than the values in force.

   The report also shows the stricter "measured rate inside the band" result for reference. Requiring that in all 9 cells would fail a perfectly balanced game most of the time: at 50% and 20 matches, one cell lands within 10 points about 74% of the time, so all 9 cells do about 6% of the time.

Every setting plays its own seeds (from 21000, 50 apart), apart from tuning rounds, screens, confirms and the league. Perturbations follow `--perturb` (default `eval`).

## Output

- `report.md`:
  - the best setting next to the shipped values
  - the check, cell by cell
  - every setting played, with its measured loss, its Expected Improvement, and the model's best expected loss so far, which should fall as the search learns
- `best.tuning`: the best setting's lines, for a person to check and port into `Defs.cs` in a normal PR. Nothing is written into the game.
- `catalog.txt` and `state.json`.

## Budget

`--estimate` prints the worst case, in which every setting plays `--max-matches`. In simulation, a three-dial search with the defaults (7 starting settings, 40 search settings, and the check) played 3,850 to 4,400 matches, check included. At the 4.8 s per match that `league.py` budgets with 8 at once, that is about 5 to 6 hours of Mac time. `--hours` stops it starting new settings after that long, and `--iterations 25` brings it to about 4.5 hours.

## Why not Optuna

The build plan named Optuna's GP sampler. The search stays in the standard library instead, like the rest of `tools/tune`, so the Mac needs no extra install. The Gaussian process is small: at most a few dozen settings, one 1-3 dimensional model per cell. The tests in `tools/tune/tests/test_balance.py` run it against a simulated game, where Seamkin's win chance depends on the dials, and check that it finds the even setting.

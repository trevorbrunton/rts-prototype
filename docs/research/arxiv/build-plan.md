# What to build from the arXiv papers

Status on 3 December 2026: **A, B and C are approved for the queue** (Trevor), and all three are built. **D to J are recommendations, not yet decided.** Paper numbers refer to [README.md](README.md).

Ground rules carried over from earlier decisions: no shipped neural net, nothing runs an LLM inside a match, every in-game change is opt-in and off by default until a tuning round turns it on, small PRs with an independent review, and no gameplay merges on a tuning night.

## Order

| Step | Item | Size | Touches | When |
|---|---|---|---|---|
| 1 | A. Matchup-matrix target and adaptive Bayesian dial search | medium | `tools/tune/` only | before balance round 5 |
| 2 | B. League opponent pruning and Bradley-Terry ratings | small-medium | `tools/tune/league.py` | before the first overnight league run |
| 3 | C. Gap-scaled comeback objective | medium | game code, opt-in | after round 5, measured in self-play |
| 4 | E. Fit the fight predictor from self-play fights | small-medium | offline script + numbers in `FightPredictor.cs` | before `fightPredictor` goes on by default (T3) |
| 5 | I. Win estimate, and easing off when far ahead | small | `AI/`, opt-in | with C |
| 6 | D. Balance boundary map | small | `tools/tune/` | after round 5 lands |
| 7 | J. Confirmed-lessons file for the tuning coach | small | `tools/tune/llm.py` prompts | any time |
| 8 | F. MAP-Elites mode for the league | medium | `tools/tune/league.py` | after B, before monthly rival drops |
| 9 | H. Offline regions and chokepoints per map | medium | editor tool + map data | with H3 squads |
| 10 | G. Thompson-sampling stance picker | medium | `AI/` strategy layer, opt-in | with H6 |

Later, not now: K (Bayesian mid-campaign difficulty, needs real player data), L (player-seat personas), unit generation (paper 19), adversarial co-evolution for exploits (paper 20). Not practical: LLM difficulty testing (paper 9) needs turn-by-turn play.

## A. Matchup-matrix target with adaptive Bayesian search (papers 1, 2) — approved, built

**Built** as `tools/tune.sh balance` ([docs/selfplay/tuning/balance.md](../../selfplay/tuning/balance.md)). It differs from the plan below in three ways:

- **No Optuna.** It uses a pure-Python Gaussian process, so the Mac needs no install.
- **One model per cell.** Each cell's win rate gets its own model, and the loss is computed from those models. A single model of the noisy loss could not find the even setting in simulation.
- **A fair check.** The check plays the best setting and the shipped values on the same 40 fresh seeds per cell. It passes when every cell finished at least 95% of its matches, no match threw an exception, every cell's 90% interval overlaps its band, and the best setting is no worse than shipped. Requiring every measured rate inside the band at 20 matches would fail a perfectly balanced game about 94% of the time.


**What.** A new `tools/tune.sh balance --target <file> --dials <list>` mode beside the LLM loop.

- **Target file** `docs/selfplay/tuning/target.json`: one cell per faction pair and mirror difficulty (Easy, Normal, Hard), each with a target win rate for the row faction and a tolerance. The Seamkin thread's suggested start: every pair at 50% ±10 points with 20 matches per cell. Rival-vs-rival cells can be added later (for example rusher over fortress at 60%).
- **Loss.** Mean squared distance between measured and target win rates over the cells, as in paper 1, with cells inside tolerance counting zero. Reuse `metrics.Summary` and the pairing in `plan.py`.
- **Search.** Gaussian-process Bayesian optimisation with Expected Improvement over the listed dials and their bounds, as in paper 2. Each candidate gets 6 to 24 matches per cell depending on its Expected Improvement (paper 2 used 16 to 64 games per candidate). Dials are rounded to their natural step (whole ore, whole hp) before playing. Library: Optuna's `GPSampler` (a Gaussian process with an Expected Improvement style acquisition, matching paper 2); its TPE sampler (paper 1) is the fallback if the GP sampler struggles with integer dials. scikit-optimize, which paper 2 used, is largely unmaintained and often fails to install against current numpy.
- **First dials** (from the Seamkin thread): `seamkin.purl.bonusDamage` (4), `seamkin.purl.ore` (70), `seamkin.thrum.hp` (50); keep `compact.picket.ore` 45 and turret damage 15 fixed unless the search is told to move them. Diagnostics to log, not search: `seamkin.fieldDamageBonus`, `seamkin.fieldRegenPercent`, Thrum cooldown.
- **Where the LLM coach fits.** It picks the dials and bounds from the round report, and explains the winning setting. It no longer guesses the values themselves.
- **Done when.** A run finds a setting whose held-out check (fresh seeds, 20 matches per cell) is inside tolerance in every cell, and the report shows the loss falling by iteration.
- **Budget.** Paper 2 needed about 3,500 games for 12 parameters. Our tools budget 4.8 s of wall time per match with 8 at once (`league.py` `estimate`), so 3,500 matches is about 4.7 hours, one night on the Mac. With 3 dials the built search played 3,850 to 4,400 matches in simulation (5 to 6 hours), because it spends its matches on noise as well as dials.
- **Coordinate with** "Set up LLM-tuned self-play rounds" (owns `tools/tune/loop.py`) and "Even out the Seamkin balance gaps" (current dials).

## B. League opponent pruning and Bradley-Terry ratings (papers 6, 7) — approved, built

**Built** in `tools/tune/league.py` ([docs/selfplay/league/README.md](../../selfplay/league/README.md)). It differs from the plan below in one way. The promotion guard is "the challenger's interval reaches the champion's rating" (not clearly weaker), not "sits above it". The league searches for fun, not strength, and requiring a stronger rival at every promotion would push rivals towards walls. The sigma question is answered by a new "same as champion" column in the report. The "25% more generations" test needs a real overnight run.


**What.** Two changes to `tools/tune/league.py`.

1. **Helpful opponents only (paper 7).** After each generation, give every opponent a separation score: how much candidates' results against it differ (variance of each candidate's score against that opponent). An opponent with no separation for two generations running is benched; benched opponents are re-tried every 5 generations so a change in the champion can bring them back. The classic AI is never benched (it anchors the win band). Expected effect: fewer matches per generation, so more generations a night, and a stronger signal than the PR #40 smoke test, where a sigma 0.2 step left 21 of 24 confirm games identical (noted in that PR's thread, not in a repo report).
2. **Ratings with intervals (paper 6).** Fit a Bradley-Terry model over every version and opponent played so far (minorization-maximization, a few lines), show Elo-scale ratings with bootstrap 95% intervals in `report.md`, anchored to the classic AI. Promotion then also needs the challenger's interval to sit above the champion's centre. Pairs whose order is settled get fewer confirm matches (paper 6's target reduction).

Also worth checking in the same PR: whether `sigma` 0.2 with `span` 0.25 is simply too small a step for these dials (the stall may be the search, not the opponents).

**Done when.** A one-night run on one rival plays at least 25% more generations than the estimate for the same hours, and the report shows ratings with intervals.

## C. Gap-scaled comeback objective (paper 4) — approved, built

**Built** as the Seam Surge node ([docs/selfplay/seam-surge.md](../../selfplay/seam-surge.md)), off by default and turned on with `objective.seamSurge = 1`. It differs from the plan below in two ways. The burst is ore only (no damage and repair field), which keeps it to the economy every faction already has. The AI holds the node with its home army while it gathers (in `ManageArmy`), not through a new strategy-layer stance, so the classic AI and every rival contest it too, and the strategy layer still decides when to attack. **Measured** in three 360-match self-play runs ([results](../../selfplay/seam-surge.md#results)). After the run 1 fixes, army comebacks rose in every mirror and faction balance stayed even. Run 3 moved `baseOre`/`gapOre` to 40 / 350, which brought holder wins inside the guard in normal and hard mirrors; those are now the defaults. It stays experimental: easy mirrors still favour the holder (86%), and with the node on Compact reaches 61%.

**What paper 4 says, after reading it in full.** In games where early wins snowball (its MOBA model), the best "game changer" has a real reward even between equal sides, and the reward should grow as the gap between the sides grows. Too big a reward turns the match into a chase for the objective.

**Plan.**
- An opt-in skirmish rule. Tuning keys today must start with ai, slot, seat, rival or a faction name (`TuningOverrides.Validate` rejects anything else), so C adds an `objective.*` key family to `TuningOverrides` (parse, validate, apply), with `objective.seamSurge = 1` to turn it on. A neutral Seam Surge node appears mid-map after the first clash (round 4 traces put Normal's first clash near 278 s, and matches end around 495-518 s), so anchor the first spawn to the first clash or make the spawn time one of the searched dials; a fixed 6-minute spawn would often fire only once. Holding it for a few seconds grants a burst (ore, or a short damage and repair field) of size `base` for whoever captures it, plus `k x army gap` only when the capturer is the side behind (the gap is the FunMeter army lead at the moment of capture). A leading side that takes the node gets the base alone, so the node never widens a lead by more than the base, and it still matters when the sides are even.
- The AI needs one new stance input so it contests the node; the utility strategy layer is the natural place.
- **Tune in self-play** with A's search over `base` and `k`, scored on FunMeter (army comebacks, lead changes, close games) with a guard that the side holding the node does not win more than about 65%.
- **Note on "as a weekly mutator".** Weekly mutations today are holdouts against raid waves (`Mutations.cs`), not 1v1 skirmishes, so comebacks there mean surviving waves, not beating an opponent. **Decided (Trevor, 3 Dec):** build and measure it as an optional skirmish rule first. A wave-mission version (for example a mid-map relic that pays more when your base is under pressure) is decided later, from the self-play results.
- **Done when.** Self-play shows army comebacks above the 22% baseline with Normal faction balance still inside 45-55%.

## D. Balance boundary map (paper 3)

After round 5 lands: `tools/tune.sh boundary --dials ...` steps each dial up and down from the shipped value, screens each step with a few matches, runs the closest-to-the-edge few in full, and shrinks the step, until it finds where each matchup leaves 45-55%. Output: a table of safe ranges per dial in `docs/selfplay/tuning/boundaries.md`. Use it before monthly drops change a number.

## E. Fit the fight predictor (paper 5)

**First fit run (round `fights-1`, Dec 2026): no case for changing the numbers yet, and one open question.** 360 self-play matches at dba3466 on Mousey (Linux, 4 at a time), 2603 fights logged, 901 used (878 with power at first contact on both sides), split by match into a fitting half (436) and a held-out half (442):

| Power used | Steep | Held-out log loss | Brier | Accuracy |
|---|---|---|---|---|
| committed | shipped 4.00 | **0.185** | **0.054** | 93% |
| committed | fitted 2.94 | 0.194 | 0.058 | 93% |
| at first contact | shipped 4.00 | 0.794 | 0.141 | 83% |
| at first contact | fitted 1.08 | 0.421 | 0.131 | 83% |

- On committed power (everyone who ended up in the fight) the fitted 2.94 does no better than the shipped 4 on fights it didn't see, so the halves disagree and the gap is noise: no evidence to move `Steep`, which stays 4 for now.
- Open question: which power matches what the AI sees when it calls `WinChance`? Committed power is only known after the fight. On power at first contact the shipped 4 is overconfident (log loss 0.79, worse than a coin flip's 0.69) and 1.08 fits far better. The AI passes its army tally against the enemy it knows of, which sits somewhere between the two. The left-out fights (no clear winner, nobody died, so most retreats) also push the fit steeper.
- Next: score the AI's own calls instead. With `BRAIN=1` each fight decision logs its odds (`brain.Board("fight", ...)`); join those to the fight that followed and check the odds against how often it was won. Change `Steep` only if that says so.
- The square law beats the linear law for the share the winner keeps (mean error 0.106 against 0.193 on 330 fights to the end), so `Survivors` stays as shipped.
- Same round, mirror difficulty: Compact 48%, Drift 50%, Seamkin 52%; slot 0 won 44% (the far-corner start again). Report: `fights-1-data.md` on Mousey (not committed).

The method, for the next fit:

**Logging and the fit.** `FIGHTS=1 tools/selfplay.sh ROUND` (or `-rts-fights`) logs one `RTS aitest fight:` line per engagement (`SelfPlay/FightLog.cs`, which changes no decision), and `tools/fit_fights.py Logs/selfplay/ROUND` fits `FightPredictor.Steep` on half the matches and scores it against the shipped 4 on the other half, with committed power and with power at first contact, and scores the square-law share left against the linear law. Fights a turret could reach, fights where nobody died and fights without a clear winner are left out. The AIs choose which fights happen, so the fit describes the fights they pick; faction powers aren't told apart from other damage. `selfplay.sh` now also runs on Linux (it needs zsh and perl there). Refit after a change to unit stats or the fight rules, and change `FightPredictor.cs` only when the fitted number wins on the held-out half.

The plan as written:

Self-play logs don't record single fights yet: BrainLog only shows a live `fight` overlay line when `fightPredictor` is on, and each match logs one `RTS aitest brain:` summary. So first add an `RTS aitest fight:` line per engagement (both sides' power at contact, the winner, the share of power left), behind `-rts-brain` or a new flag. Then add an offline script that collects those lines and fits the logistic slope in `FightPredictor.cs`, plus a variant where a side's damage falls as its units die. Keep whichever predicts better on held-out fights. Do it in T3, before `ai.all.fightPredictor` is considered for default.

## I. Win estimate and easing off (papers 13, 14)

A small `WinEstimate` from army power (fight predictor), income and bases, logged every 10 s like FunMeter. Uses: the Civ "decisive moment" offer, item C's gap, and an opt-in DifficultyFeel rule that makes Easy and Normal slow their attacks when the estimate passes about 85%.

## J. Confirmed lessons for the tuning coach (paper 16)

A `docs/selfplay/tuning/lessons.md` file the coach reads each night. A new lesson starts as "seen once" and only shapes proposals after a later run supports it; a contradicted lesson is struck through, not deleted. Stops one noisy night steering the dials.

## F. MAP-Elites league mode (paper 8, with 21)

`tools/tune.sh league --rival X --qd`: instead of one champion, keep the most fun version in each cell of a grid over two behaviour features from the match logs (for example first attack time and army share of spending). The grid is a catalogue of distinct rivals to hand-pick from for monthly drops. Check rivals really differ by clustering the same features (paper 21's idea without the neural net).

## H. Regions and chokepoints per map (paper 18, idea from 17)

An editor tool that splits each map into regions and finds chokepoints once, saved with the map. H3 squads move region to region; H4 rival plans can say "hold the choke" or "flank through region X". Nothing is computed on the phone at runtime.

## G. Thompson-sampling stance picker (paper 11)

An opt-in alternative to the fixed utility scores in the strategy layer: a table of discounted wins and losses per (game stage, army strength band, stance), sampled with Thompson sampling at the start, about every 30 s and when scouting shows something new, with a Dirichlet-smoothed belief about the player's style from what has been scouted. Saved per player profile so the AI adapts across matches, which is H6's "adapt". Off by default; must pass a phone CPU check.

# Seam Surge: the comeback node (build plan item C)

An opt-in skirmish rule from arXiv paper 2405.19843 (see [the build plan](../research/arxiv/build-plan.md#c-gap-scaled-comeback-objective-paper-4--approved-built)). **Off by default.** Plain skirmishes only (never medal drills or Gauntlet fights). Nothing in a normal skirmish, the campaign or holdouts changes, and nothing is built or ticked unless the rule is on.

## The rule

- A neutral node opens in the middle of the map (the nearest free cell to the centre) 20 s after the first unit is lost. It never opens before 3:00, and it always opens by 5:30 even if nobody has fought.
- A side **captures** it by holding it alone for 6 s with fighting units within 4.5 cells (workers, phased and gated units don't count). If both sides are on it, progress waits. If it is left empty, progress starts again.
- The capturer gets an ore burst: **40 + 350 × army gap** (run 3's numbers; runs 1 and 2 used 75 + 250), where the gap is how far the capturer's army was behind at that moment (the FunMeter army lead, 0 to 1). A side that is ahead or even gets the 40 alone, so the node never widens a lead by more than 40 ore, and it still matters between even sides.
- After a capture the node closes for 75 s, then opens again.
- Once it has opened, the computer players keep their home army by it instead of at the rally point, also while it is closed between captures (so they don't march home and back). They don't when attacked at home, with under 6 supply at home, straight after a retreat (while regrouping), when their whole home army has under half the power of what they know of the enemy (its army plus known turrets at part weight), or when it has over 1.3 times that power (a clear leader keeps to its attack plan, so the node goes to the side that needs it). Time spent waiting by the node counts toward the idle move-out, so an army there still launches attacks. A rival's home guard stays at home. Attacks, retreats and raids work as before, and attacks launch from the node.
- A ring marks the node: grey while closed, violet when open, and the holder's colour while a side is capturing it.

Saved with the match: a loaded skirmish puts the node back where it stood, in the state it was in (waiting, open with a side part way through a hold, or closed until a set time), with its capture tally and the rule numbers the match started with, whatever today's tuning says. A save without it loads without it. Not in this version: a menu switch for human skirmishes (the rule is turned on by tuning lines only) and the wave-mission version (decided later, from these results).

## Numbers (`objective.*` tuning keys)

| Key | Default | What it does |
|---|---|---|
| `objective.seamSurge` | 0 | 1 turns the rule on |
| `objective.baseOre` | 40 | burst for any capture (75 before run 3) |
| `objective.gapOre` | 350 | extra ore per unit of army gap, side behind only (250 before run 3) |
| `objective.holdSeconds` | 6 | seconds held alone to capture |
| `objective.radius` | 4.5 | capture area |
| `objective.afterClash`, `objective.earliest`, `objective.fallback` | 20, 180, 330 | when it first opens |
| `objective.respawn` | 75 | seconds closed after a capture |
| `objective.contestRatio`, `objective.contestAhead`, `objective.contestMinSupply` | 0.5, 1.3, 6 | when the AI goes for it |

The LLM tuning rounds never see or accept `objective.*` keys (tools/tune/proposals.py): a balance round must not switch a game rule on.

## Measuring it

```
TUNING=docs/selfplay/tuning/seam-surge.tuning PERTURB=eval tools/selfplay.sh surge-1
```

The report gains a **Seam Surge** section (captures per match, the share taken by the side behind, ore paid, when it first opened, and how often the side that took it more often won). Compare the Fun proxies with the same run without `TUNING`.

**Done when** (build plan): army comebacks above the 22% baseline, Normal faction balance still inside 45 to 55%, and the side that takes the node more often wins no more than about 65% of matches. If it misses, tune `baseOre` and `gapOre` (the balance search in `tools/tune.sh balance` can move them with `--base` set to a copy of `accepted.tuning` with `objective.seamSurge = 1` added: `--base` replaces the accepted file, so a file with the switch alone would drop the accepted balance numbers).

## Results

**Run 1 (4 Dec, 46683d5, 360 matches with `PERTURB=eval`, the same seeds off and on): not done.** The node went to the side already ahead. Only 8 to 18% of captures were by the side behind, and the side that took it more often won 77 to 93% of matches (the guard is about 65%). Army comebacks rose in some pairings (hard vs normal 32% to 65%, normal mirrors 25% to 33%). However, Normal Drift fell from 55% to 35%, and sides that never launched an attack jumped (normal mirrors 0 to 19 sides). Waiting by the node reset the idle move-out timer, because units on it skirmish and get shoved about.

Changes for run 2: a clear leader (over 1.3 times the known enemy power) no longer goes for the node, and waiting by the node counts toward the idle move-out.

**Run 2 (4 Dec, 3308402, same 360 seeds): mostly done, still experimental.**

| | Off | Run 1 | Run 2 |
|---|---|---|---|
| Faction share, all mirror matches (Compact / Drift / Seamkin) | 62 / 47 / 42% | 63 / 38 / 49% | 48 / 48 / 54% |
| Normal mirrors (Compact / Drift / Seamkin) | 62 / 55 / 32% | 68 / 35 / 48% | 40 / 55 / 55% |
| Army comebacks, easy / normal / hard mirrors | 27 / 25 / 27% | 37 / 33 / 27% | 40 / 38 / 32% |
| Captures made by the side behind | - | 8-18% | 26-60% |
| Holder wins, easy / normal / hard mirrors | - | 93 / 82 / 84% | 88 / 67 / 69% |
| Sides never attacking, easy / normal / hard mirrors | 0 / 0 / 0 | 36 / 19 / 12 | 13 / 3 / 2 |
| Upsets (lower difficulty beat higher, of 180) | 4 | 9 | 5 |

Against the plan's "done when":
- **Army comebacks:** passed. They are above the 22% baseline in every mirror.
- **Faction balance:** passed overall (48 / 48 / 54). Normal Compact sits at 40%, below the 45-55% band. That is 40 matches per faction, so the 90% interval is about ±13 points, and this run doesn't settle it.
- **Holder wins:** about at the 65% guard in normal and hard mirrors, but 88% in easy mirrors.

Open:
- Easy AIs still often sit on the node and never attack (13 sides).
- In lopsided pairings the stronger side wins faster, so "close" in normal vs easy fell from 65% to 32%.
- Next levers: `gapOre` up and `baseOre` down, and the easy profile's idle move-out. Search `baseOre` and `gapOre` against fun and balance before any player sees it.

**Run 3 (10 Dec, c473894, same 360 seeds, `baseOre` 40 and `gapOre` 350 from `tuning/seam-surge-run3.tuning`): holder wins inside the guard except in easy mirrors.** Run on Mousey with `PERTURB=eval BRAIN=1 FIGHTS=1`, Surge off and on. The support units were in the game by then, so the "Off" column is a new baseline.

| | Off (c473894) | Run 3 |
|---|---|---|
| Faction share, all mirror matches (Compact / Drift / Seamkin) | 56 / 57 / 38% | 61 / 51 / 39% |
| Army comebacks, easy / normal / hard mirrors | 30 / 25 / 23% | 45 / 25 / 27% |
| Captures made by the side behind | - | 29-41% (59% in hard vs normal) |
| Holder wins, easy / normal / hard mirrors | - | 86 / 55 / 59% |
| Sides never attacking, easy / normal / hard mirrors | 0 / 1 / 0 | 7 / 5 / 2 |
| Upsets (of 180) | 5 | 2 |

Against the plan's "done when":
- **Army comebacks:** passed, at or above the 22% baseline in every mirror, and up from 30% to 45% in easy mirrors.
- **Holder wins:** passed in normal and hard mirrors (55% and 59%, down from 67% and 69% in run 2), and about 68% across the three mirrors together. Easy mirrors are still at 86%.
- **Faction balance (the plan asks for Normal faction balance inside 45 to 55%):** not met, on two counts. Seamkin is at 38 to 39% with the Surge off and on alike, so it comes from the `PERTURB=eval` setting at this commit, not from the node. The same commit without the perturbations (round support-1) had Seamkin at 52%. With the node on, Compact rises from 56% to 61%, outside the band, and Drift falls from 57% to 51%. A run without the perturbations is needed before the rule could be on by default.

Result: run 3's numbers are now the defaults (`SeamSurgeRules`), and the rule stays off by default. Open: the easy AI's move-out while the node is up (the easy mirror is the outlier on holder wins and never-attacking sides), and why Seamkin does badly under the eval perturbations.

Run 3 data: `surge-off3-data.md` and `surge-on3-data.md` on Mousey (`~/Projects/rts-test-9ajuqj/docs/selfplay`). Earlier data: `surge-off-data.md`, `surge-on-data.md`, `surge-on2-data.md` on the Mac (`~/projects/rts-pr50/docs/selfplay`). Not committed, because they are 3 large generated reports.

# Self-play round 4: Compact vs Drift, and comebacks

**The asks.** The Normal Compact won 2 of 20 against the Normal Drift, unchanged by the scouting fix (PR #35). And self-play matches almost never had a comeback, with or without difficulty feel (PR #39).

**The change.**
- **Picket 50 → 45 ore.**
- **Turrets 10 → 15 damage** for every faction: Redoubt, Gun Mast and Knell.
- **An army lead in the fun meter.** The fun line and the report gain *army comebacks* and *army lead changes*, worked out on fighting power alone. The old score-based columns stay as they were, so earlier rounds still compare.

**Setup.** All runs were on Trevor's Mac in a separate worktree, using Ridgeline, seeds 1000-1019, a fixed 1/30 s step and sides swapped every other match. The probes were tuning files (`docs/selfplay/tuning/probes-cd/`) played on one build. The full rounds were 360 matches each: 3 faction pairings × 6 difficulty pairings × 20 matches.
- [full-base-data.md](full-base-data.md): main at a0e8c52 (#21 rivals, #35 scouting fix and #39 difficulty feel merged). It also serves as a fresh baseline.
- [full-cand-a-data.md](full-cand-a-data.md): the same build with `cand-a.txt`, which holds the two balance changes above.

## Results

| Full round, 360 matches | Main (a0e8c52) | Picket 45 + turrets 15 |
|---|---|---|
| Faction balance, mirror difficulties | Compact 21%, Drift 52%, Seamkin 78% | **Compact 42%, Drift 41%, Seamkin 68%** |
| Compact vs Drift, all difficulties | Drift 76-44 (63%) | **Compact 62-58** |
| Compact vs Drift, mirror difficulties | Drift 41-19 | **Compact 32-28** |
| Compact vs Seamkin, mirror difficulties | Seamkin 54-6 | Seamkin 42-18 |
| Drift vs Seamkin, mirror difficulties | Seamkin 39-21 | Seamkin 39-21 |
| Normal vs Normal (Compact / Drift / Seamkin) | 15% / 68% / 68% | **50% / 48% / 52%** |
| Hard vs Hard | 30% / 45% / 75% | 52% / 38% / 60% |
| Easy vs Easy | 18% / 42% / 90% | 22% / 38% / 90% |
| Higher difficulty won (cross matches) | 171 of 180 | 179 of 180 |
| Median length | 495 s | 518 s |
| Timeouts / exceptions | 3 / 0 | 3 / 0 |
| Sides supply-blocked over a minute | 2 | 16 |

| Fun, Normal vs Normal (60 matches) | Main | Picket 45 + turrets 15 |
|---|---|---|
| Army comebacks | 12% | **22%** |
| Army lead changes per match | 0.4 | **0.8** |
| Score comebacks | 0% | 0% |
| Score lead changes | 0.2 | 0.3 |
| Close at three quarters | 97% | 87% |
| Median length | 470 s | 576 s |

Across all difficulty pairings, army comebacks moved from 8-20% to 3-25%. They went up most in Normal vs Normal (12% → 22%) and Hard vs Normal (12% → 25%), and down in Normal vs Easy (17% → 3%), where Normal now wins all 60 matches.

## Why the Compact lost

The 10-second traces of 20 Normal Compact vs Drift matches (`TRACE=10`, read with `tools/selfplay_trace.py`) all ran the same way:
1. For 4½ minutes both sides build almost the same army. At 270 s both armies had about 1000 power: the Compact had 28 units and the Drift 33.
2. Both attack at about 278 s, because Normal's first attack is at 260 s with 12 supply, and the armies meet in the middle.
3. Whoever wins that fight keeps about two thirds of its army. The other side keeps almost nothing, and the match is effectively over. The Drift won it 18 times in 20.

Single changes on Normal Compact vs Drift (20 matches each):

| Probe | Compact wins |
|---|---|
| None (baseline) | 2 |
| No salvage | 1 |
| Riggers as fast as Divers | 1 |
| Muster Yard and Bunkhouse as quick as the Drift's | 1 |
| Divers as slow as Riggers | 3 |
| First attack at 360 s with 20 supply (both sides) | 2 |
| Normal never holds an attack for a fresh look | 5 |
| **Picket 40 ore and 14 s** | **16** |
| Picket 14 s only | 1 |
| **Picket 45 ore** | **9** |
| Picket 45 ore and 14 s | 14 |

Delaying the first attack gave both sides 1250 power by the clash, and the Drift still won 18 of 20. So the Compact weren't losing on build-up; they were losing that one evenly matched fight. A 10% cheaper Picket gives them about 10% more Pickets in it, and the fight is a knife edge: the square law turns a small edge in numbers into a big one in survivors.

Two AI changes were tried and dropped, because neither moved the result:
- Don't retreat from a fight the enemy would run down (the Compact are slower): Compact 3 of 20.
- When outmatched, gather at the main base's turrets instead of walking out to the attack: Compact 2 of 20, and the hold almost never triggered because the attack goes straight to the main.

## Why comebacks were rare

- **The first big fight decides the match.** The loser's new units then walk out one or two at a time and die on arrival. The winner's leftover army is enough to finish the base.
- **The comeback measure couldn't see swings.** The score is supply × 10 plus the cost of standing structures. Structures are most of it and only fall at the end, so the loser's score barely moves until it has lost. Across 420 earlier matches, the eventual loser's best lead was a median 0.03, and the measure needed the winner to be 0.2 behind. Army power on its own does swing, so the report now shows both.

**Comeback probes** (Normal, all three pairings, 60 matches, each with Picket 45):

| Probe | Compact / Drift / Seamkin | Army comebacks | Army lead changes | Median length |
|---|---|---|---|---|
| Picket 45 only | 32 / 50 / 68% | 10% | 0.4 | 476 s |
| Three turrets per base (AI) | 38 / 45 / 68% | 15% | 0.5 | 536 s |
| **Turrets 15 damage** | **50 / 48 / 52%** | **22%** | **0.8** | 576 s |
| Main bases carry a gun | 49 / 50 / 51% | 38% | 1.1 | 744 s, 4 timeouts |
| Retreat at 0.9 instead of 0.7 | 30 / 52 / 68% | 13% | 0.6 | 480 s |
| Turrets 15 damage, Picket 50 | 15 / 72 / 62% | 17% | 0.7 | 534 s |

Stronger turrets give the side that loses the first fight a real defender's advantage. The winner's depleted army now stalls at the base, so the loser can rebuild. It is also what evens out Compact vs Seamkin: the Compact are the turtling faction. Neither change works alone: turrets with a 50-ore Picket leave the Compact at 15%.

A gun on every main base gave the most comebacks, but matches ran longer and 4 of 60 hit the time limit. It is also a new mechanic rather than a number. It's worth a playtest, not a merge.

## Not fixed here

- **The Normal and Hard Compact now counter Deckhands with Pickets, not Rimriders.** At 45 ore the Picket is the better buy per ore by the AI's own sum (0.49 against 0.44), so `CounterPicker` picks it. The Rimrider still comes in through the variety picks; the full round measured this behaviour. `AILogicTests.BarracksPicksTheBetterBuyAgainstLightArmies` records it.

- **More sides get supply-blocked** (2 → 16 of 720 sides for over a minute). That's probably cheaper Pickets filling supply faster than the AI adds supply structures. It's small (the Normal average is 4 s a match), but worth a look in the next AI pass.

- **The Easy Seamkin win 90%** of Easy vs Easy, before and after. Easy AIs don't counter-pick and attack late, which suits fields. That needs its own look.
- **Score comebacks are still 0%.** The army measure shows swings, but a side that is well behind on structures still never wins. Defence alone won't change that. It would need more ways back, such as rebuilding, a power spent on defence, or a decisive-moment card for the loser.
- **The holdout and campaign get stronger turrets too.** Last Light, the weekly mutations and Hold the Line are a little easier for the player. They should be re-checked in the iPhone playtest, and if they're too easy the waves can be tuned up.

## Reproduce

The probe files in `docs/selfplay/tuning/probes-cd/` change the numbers as they were *before* this round: Picket 50 ore, turrets 10 damage. On the merged build, the `compact.picket.ore = 45` lines do nothing, and the `damage *= 1.5` lines would give 22.5 damage. To repeat a probe exactly, build a0e8c52 (main before this round) with this round's `Defs.cs` changes undone but its tooling kept: the army comeback columns and `TRACE` need this round's `FunMeter.cs`, `DevHooks.cs`, `selfplay.sh`, `selfplay_report.py` and `selfplay_trace.py`, which a0e8c52 lacks. On a0e8c52 alone, the probes give the win rates and score columns only.

```
FACTIONS="0:1" DIFFS="normal:normal" TRACE=10 tools/selfplay.sh cd-base 20 8
python3 -I tools/selfplay_trace.py Logs/selfplay/cd-base 30
NO_BUILD=1 DIFFS="normal:normal" TUNING=docs/selfplay/tuning/probes-cd/d2-turretdmg.txt tools/selfplay.sh cb-d2 20 8   # Picket 50 / turret 10 build, see above
tools/selfplay.sh round-4 20 8     # the full round on the merged numbers
```

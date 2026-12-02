# Rival commanders and fun metrics

Phases 1 and 2 of the ML report ([Opponent AI Options](https://claude.ai/artifact/WcJd7ZGRZS81PXR3ABTPKH)): measure fun in self-play, and give the computer opponent named personalities whose habits a player can learn and counter. No neural network: the rivals choose by utility scoring (response curves over plain numbers), so later self-play search can tune them.

## Fun metrics (phase 1)

Every self-play match now logs an `RTS aitest fun:` line (`Assets/Game/Scripts/SelfPlay/FunMeter.cs`), and `tools/selfplay_report.py` adds a **Fun proxies** section to the data report, by difficulty pairing and, when rivals play, by rival pairing.

| Metric | What it means |
| --- | --- |
| Lead | (score0 - score1) / (score0 + score1), sampled every 10 s. A score is supply x 10 plus the cost of standing structures (the same score that decides timeouts). |
| Close | The winner led by 0.25 or less three quarters of the way through the match. |
| Comeback | The winner was behind by 0.2 or more at some point after the first 2 minutes. |
| Lead changes | Times the lead passed from one side to the other, ignoring wobbles inside ±0.1. |
| Length p10 / median / p90 | The spread of match lengths. |
| First attack | Median game time of each side's first launched attack (also `firstAttack=` on each side of the result line). |
| First loss | When either side first lost a unit. |

These are proxies. They tell us whether matches stay open and swing, not whether a person enjoyed them; the iPhone playtest checks that.

## Rival commanders (phase 2)

A rival sits on top of a difficulty. It changes a few profile numbers, then makes three choices by utility scoring instead of fixed thresholds (`Assets/Game/Scripts/AI/Rivals.cs`, `UtilityAI.cs`):

1. **When to go out.** Attack, move out and push on are each scored from curves over our power against the known enemy's, our army size against the attack target, and how long the army has idled. The best launches if it beats the rival's hold bar. The classic locks still apply: no attack before the first attack time, after a retreat, while defending, or on old news without a look first.
2. **What to train.** Each unit scores the rival's taste for its role times how well it counters the enemy army seen (Easy knows no counters). The pick is soft, so the mix varies.
3. **Where to attack.** Every known enemy structure is scored: bases over production over turrets, outlying bases more for an economy raider, guarded targets less, near ones more.

No rival (`classic`, the default) is the existing AI decision for decision, so balance baselines and campaign missions don't move.

| Id | Proposed name | Style | Habit (told to the player) | How to beat it |
| --- | --- | --- | --- | --- |
| `unsung` | The Unsung | Rusher | Attacks early and often with whatever it has, and rarely retreats. | Hold the ramp, then punish its thin economy. |
| `dane` | Chancellor Aurel Dane | Fortress | Builds turrets, researches and saves up heavies, then makes one big push. | Expand and out-mine it, and don't attack into the turrets. |
| `rhee` | Captain Rhee Aldana | Raider | Raids your workers and outlying bases with fast units, and backs off from even fights. | Turrets at the mineral line; hit her main while the raiders are away. |

Names come from the story outline and are proposals until Trevor approves them and the habits.

## Personality dials and faction know-how

Each rival also has five dials. Aggression, risk and patience scale its profile the same way the self-play `Personality` does; greed sets expansion; grudge sends attacks back where the last one failed; mood swing lets a rival that is losing badly turn desperate, or winning big turn cocky, and attack on worse odds (logged as `mood=`, ready for taunts later).

| Rival | Aggression | Risk | Patience | Greed | Grudge | Mood swing | Signature units |
| --- | --- | --- | --- | --- | --- | --- | --- |
| The Unsung | 1 | 0.8 | -1 | -0.4 | 0.3 | 0.8 | Picket, Deckhand, Thrum |
| Chancellor Dane | -0.6 | -0.6 | 1 | 0.2 | 0 | 0.3 | Gantry, Rambarge, Bourdon |
| Captain Rhee | 0.3 | -0.4 | 0 | 0.8 | 0.6 | 0.5 | Ringrunner, Scrapjack, Purl |

Every rival uses its faction's tricks (the switches do nothing for a faction without the mechanic):

- **Compact Gate Anchors on the attack** (`gateOffense`): attackers and reinforcements with a long walk go through the anchors when that saves enough of it. The classic AI uses the anchors only to defend.
- **Seamkin resonance fields** (`fieldFighting`): the army waits inside the nearest field, and a fight inside our field counts the field's damage bonus when deciding whether to retreat.
- **Drift salvage** (`salvageTrades`): kills pay back salvage, so the army accepts worse odds before retreating (retreat ratio x (1 - salvage share)).

## Knobs for later stages

All are `AIProfile` fields, so the tuning harness can set and search them (`ai.normal.reactionDelay = 1.5`, `slot0.flankShare = 0.3`). Every default is today's behaviour, and a knob at its default draws no random numbers.

| Knob | Default | What it does |
| --- | --- | --- |
| `greed` | 0 | -1..1: expand later and smaller, or sooner and wider (also more workers; one base more at 0.5+, one fewer at -0.5 or below). Tuning it (`ai.greed`) moves the classic AI; a rival keeps its own greed. |
| `grudge` | 0 | 0..1: rivals' attacks favour targets near where the last attack failed, fading over 3 minutes. |
| `moodSwing` | 0 | 0..1: rivals lower their hold bar when desperate or cocky. |
| `reactionDelay` | 0 | Seconds an attack at home goes unanswered. A fair difficulty knob. |
| `mistakeRate` | 0 | 0..1 chance per think to skip topping up production or the launch decision. A fair difficulty knob. |
| `adaptDelay` | 0 | Seconds counter-picking lags behind what scouting has seen. |
| `raidSize`, `raidMin` | 4, 3 | Harass appetite with `harass`, `harassTime`, `harassInterval`. |
| `flankShare` | 0 | Share of a launching army sent at a second target (multi-prong). |
| `homeGuardShare` | 0 | Share of the army kept home when an attack goes out (defensive posture, with `turretsPerBase`). |
| `mapControl` | 0 | How far toward the map centre the army waits. |
| `armorFirst` | off | Tech path: armour before weapons (with `researchMaxLevel`, `prioritiseResearch`). |
| `gateOffense`, `fieldFighting`, `salvageTrades` | off | Faction know-how for the classic AI, once a balance round has measured it. |

Already in the profile and listed here for completeness: scouting diligence (`scoutTime`, `rescoutInterval`, `unitMemory`, `intelFreshness`), adaptation (`counterPick`, `bestPickChance`), retreat threshold (`retreatRatio`), think speed (`thinkInterval`). Rivals add target priority (`baseValue`, `productionValue`, `turretValue`, `economyBias`, `defenceAversion`) and signature units.

Not built yet: going for the player's commander unit (waits for the commanders PR), and taunts.

## Difficulty feel (phase 4)

`DifficultyFeel` sets each difficulty's feel from human-like limits rather than resource cheats. Off by default, so balance baselines don't move; self-play turns it on with `-rts-feel` (`FEEL=1 tools/selfplay.sh ...`) and logs `RTS aitest feel:` with the values each side really plays with. A rival's own settings (the Unsung answers attacks at once) and tuned values (`ai.normal.reactionDelay = ...`) win over the feel. Starting points for training round T4:

| Difficulty | Reaction delay | Mistake rate | Adaptation delay | First scout later by |
|---|---|---|---|---|
| Easy | 6 s | 15% | none (Easy doesn't counter-pick) | 20 s |
| Normal | 3 s | 6% | 45 s | 10 s |
| Hard | 1 s | 2% | 15 s | 0 s |

`SkillEstimate` is an Elo-style rating for picking the next mission's difficulty: Easy plays at 850, Normal at 1000, Hard at 1200, a new player starts at 1000, and each result moves the rating by 64 (first 5 missions) or 32 times the surprise. `Suggest` picks the difficulty the player should beat about 60% of the time. Not wired into the menus yet.

## Running

```sh
# one rival against the classic AI, Normal mirrors, 10 matches per faction pairing
RIVAL0=unsung DIFFS="normal:normal" tools/selfplay.sh rivals-unsung 10
# two rivals against each other
RIVAL0=dane RIVAL1=rhee tools/selfplay.sh rivals-dane-rhee 10
```

The player options are `-rts-rival0 ID` and `-rts-rival1 ID`. A rival stays in its slot when factions swap sides, and `-rts-trace S` lines show the scores behind the last launch (`last=`).

## Tuning a rival's numbers (phase 3)

`-rts-tuning` takes `rival0.<field>` and `rival1.<field>` lines for the rival in that seat, for example `rival0.holdBar = 0.4` or `rival1.edge.from = 0.7` (a curve's `from`, `to` or `steep`). They change a copy of the rival for that run only, so the same rival can play a tuned copy of itself. A line for a seat without `-rts-rivalN` stops the run. `-rts-rival-catalog FILE` writes every rival's numbers.

`tools/tune.sh league --rival rhee` runs the overnight league search on these numbers; see [docs/selfplay/league/README.md](../selfplay/league/README.md).

## Not yet

- A menu pick and saving the rival in a save.
- Switching the difficulty feel on for players, and using the skill estimate in mission setup, after T4 tunes them.
- Running the league search overnight (after T3), and copying the champions it finds into Rivals.cs (by hand, after a look at each report).

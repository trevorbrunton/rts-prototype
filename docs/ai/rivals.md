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

## Running

```sh
# one rival against the classic AI, Normal mirrors, 10 matches per faction pairing
RIVAL0=unsung DIFFS="normal:normal" tools/selfplay.sh rivals-unsung 10
# two rivals against each other
RIVAL0=dane RIVAL1=rhee tools/selfplay.sh rivals-dane-rhee 10
```

The player options are `-rts-rival0 ID` and `-rts-rival1 ID`. A rival stays in its slot when factions swap sides, and `-rts-trace S` lines show the scores behind the last launch (`last=`).

## Not yet

- A menu pick and saving the rival in a save (after the habits are approved).
- Tuning the rivals' curves with self-play search (phase 3), and difficulty knobs such as reaction delay and mistake rate (phase 4).

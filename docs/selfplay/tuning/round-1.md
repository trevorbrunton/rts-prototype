# Tuning round 1: balance

Provider claude-cli, model cost $0.51 in 1 call(s), 280.7 minutes. Perturbations: eval. Screens: about 40 matches each; confirms: full runs of 20 a pairing.

## Baseline (accepted changes so far in force)

Matches: 360. Slot 1 share in mirror-difficulty matches: 41%.

| Faction | Win rate vs other factions, same difficulty |
|---|---|
| compact | 42% |
| drift | 57% |
| seamkin | 50% |

| Higher vs lower difficulty | Higher won |
|---|---|
| hard>easy | 100% |
| hard>normal | 88% |
| normal>easy | 95% |

## Stop criteria

- No faction above 55% in mirror-difficulty matches: **not met**
- Difficulty order holds (each higher difficulty wins at least 60%): **met**
- No exploit beats Normal more than 70%: **not measured yet**

Balance tweaks are judged on the compact, the faction furthest from 50%.

## Proposals

| Proposal | Changes | Screen gain | Confirmed gain | p | Verdict |
|---|---|---|---|---|---|
| picket-faster-build | compact.picket.buildTime = 13 | -0.061 | - | - | - |
| picket-speed-scout | compact.picket.speed = 3.5 | +0.046 | - | - | - |
| diver-speed-trim | drift.diver.speed = 3.6 | +0.092 | - | - | - |
| deckhand-range-trim | drift.deckhand.range = 5 | +0.092 | - | - | - |
| salvage-further-trim | drift.salvageShare = 0.07 | +0.026 | - | - | - |
| gantry-build-time | compact.gantry.buildTime = 24 | +0.010 | - | - | - |
| gantry-cheaper | compact.gantry.ore = 130 | +0.015 | - | - | - |
| redoubt-damage | compact.redoubt.damage = 12 | +0.048 | - | - | - |
| compact-turret-range | compact.turretRangeBonus = 2.5 | +0.038 | - | - | - |
| mooring-hp-trim | drift.mooring.hp = 1150 | +0.038 | - | - | - |
| slipway-slower | drift.slipway.buildTime = 36 | +0.099 | - | - | - |
| scrapjack-speed-trim | drift.scrapjack.speed = 5.2 | +0.117 | +0.010 | 0.210 | not accepted: p = 0.210 |
| rambarge-damage-trim | drift.rambarge.damage = 21 | +0.061 | - | - | - |
| ringrunner-cheaper | compact.ringrunner.ore = 70; compact.ringrunner.buildTime = 15 | +0.077 | - | - | - |
| muster-yard-faster | compact.muster_yard.buildTime = 34 | -0.077 | - | - | - |
| bunkhouse-cheaper | compact.bunkhouse.ore = 90 | +0.123 | +0.004 | 0.839 | not accepted: p = 0.839 |
| deckhand-ability-trim | drift.deckhand.ability.amount = 18 | +0.092 | - | - | - |
| rigger-faster | compact.rigger.buildTime = 9 | +0.063 | - | - | - |
| gantry-bold-buff | compact.gantry.hp = 290; compact.gantry.bonusDamage = 15 | +0.010 | - | - | - |
| gun-mast-range-trim | drift.gun_mast.range = 6 | +0.038 | - | - | - |

## Accepted

Nothing this round.

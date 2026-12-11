# Tuning round 3: ai

Provider claude-cli, model cost $0.38 in 1 call(s), 140.6 minutes. Perturbations: eval. Screens: about 40 matches each; confirms: three times the screen, on fresh seeds.

## Baseline (accepted changes so far in force)

Matches: 360. Slot 1 share in mirror-difficulty matches: 39%.

| Faction | Win rate vs other factions, same difficulty |
|---|---|
| compact | 56% |
| drift | 46% |
| seamkin | 48% |

| Higher vs lower difficulty | Higher won |
|---|---|
| hard>easy | 100% |
| hard>normal | 95% |
| normal>easy | 98% |

| AI behaviour | Share |
|---|---|
| Idle armies (sides idle over half the match) | 35% |
| Normal found the enemy main | 92% |
| Close games | 71% |
| Comebacks | 3% |

## Stop criteria

- No faction above 55% in mirror-difficulty matches: **not met**
- Difficulty order holds (each higher difficulty wins at least 60%): **met**
- No exploit beats Normal more than 70%: **not measured yet**

T3 stop rule, this round's baseline against B0 (idle 32%, scouting 92%, close 70%, comebacks 2%):

- Idle armies under 15% of sides: **not met**
- Normal finds the enemy main in 90% of games (per Normal side): **met**
- Close games up on B0: **met**
- Comebacks up on B0: **met**

Balance tweaks are judged on the compact, the faction furthest from 50%.

## Proposals

| Proposal | Changes | Screen gain | Confirmed gain | p | Verdict |
|---|---|---|---|---|---|
| normal-predict-commit-lower | ai.normal.predictCommit = 0.5 | +0.000 | - | - | - |
| hard-predict-commit-lower | ai.hard.predictCommit = 0.5 | -0.048 | - | - | - |
| hard-predictor-bold-aggression | ai.hard.predictCommit = 0.42; ai.hard.predictRetreat = 0.2 | +0.024 | -0.092 | 0.013 | not accepted: no better head to head |
| normal-predict-retreat-earlier | ai.normal.predictRetreat = 0.32 | +0.000 | - | - | - |
| hard-stance-switch-margin | ai.hard.stanceSwitchMargin = 0.07 | +0.024 | +0.033 | 0.454 | not accepted: p = 0.454 |
| normal-stance-commit-shorter | ai.normal.stanceCommitSeconds = 11 | -0.071 | - | - | - |
| normal-idle-moveout-sooner | ai.normal.idleMoveOut = 55 | +0.000 | - | - | - |
| hard-idle-moveout-sooner | ai.hard.idleMoveOut = 45 | +0.000 | - | - | - |
| normal-moveout-thresholds | ai.normal.moveOutSupply = 30; ai.normal.moveOutRatio = 0.6 | +0.000 | - | - | - |
| hard-moveout-supply-lower | ai.hard.moveOutSupply = 36 | -0.024 | - | - | - |
| hard-first-attack-supply | ai.hard.firstAttackSupply = 22 | +0.000 | - | - | - |
| normal-scout-more | ai.normal.scoutTime = 55; ai.normal.rescoutInterval = 90 | +0.000 | - | - | - |
| normal-pull-back-hurt | ai.normal.pullBackHurt = 1 | -0.024 | - | - | - |
| normal-focus-fire | ai.normal.focusFire = 1 | +0.000 | - | - | - |
| hard-retreat-ratio-lower | ai.hard.retreatRatio = 0.65 | +0.000 | - | - | - |
| normal-attack-power-ratio | ai.normal.attackPowerRatio = 1 | -0.024 | - | - | - |
| hard-attack-cooldown-shorter | ai.hard.attackCooldown = 45 | +0.000 | - | - | - |
| normal-push-window-longer | ai.normal.pushWindow = 27 | +0.000 | - | - | - |
| hard-reengage-faster | ai.hard.reattackLock = 14; ai.hard.retreatTimeout = 19 | +0.024 | - | - | - |
| easy-idle-moveout-modest | ai.easy.idleMoveOut = 70 | +0.012 | - | - | - |

## Accepted

Nothing this round.

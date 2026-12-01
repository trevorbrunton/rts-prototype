# Self-play round 1b: balance and AI fixes from round 1

**Setup.** The same harness as [round 1](round-1.md): 120 skirmishes on Ridgeline, every difficulty pairing, 20 matches each, factions swapped every other match, fixed 1/30 s step, seeds 1000-1019. Full numbers: [round-1b-data.md](round-1b-data.md). Re-run with `tools/selfplay.sh round-1b 20 6`.

**Re-run after review (PR #4).** The first version of this report had a slot bias. Each process played 5 matches starting on the same faction, so slot 0 was the Directorate in 12 of the 20 matches of every pairing. The harness now starts each batch on faction `start % 2`, so slot 0's faction follows the seed's parity and each slot plays each faction exactly 10 times per pairing. The re-run also includes the review's AI fixes (see "Fixes after review" below), so the changes from the first version can't all be put down to the split. All numbers in this report come from the re-run.

**Health.** No exceptions, no incomplete batches. One match hit the 1500 s limit (round 1: none). Median length 510 s (round 1: 528 s).

**Determinism.** One batch of every pairing (seeds 1005-1009, 30 matches) was played again from the same build in fresh processes: all 30 result lines came out identical. (The first version was run twice from two builds: 120 of 120 identical.)

## What changed

### Balance (all in `Defs.cs`)

| | Round 1 | Round 1b |
|---|---|---|
| Ravager | 60 ore, 75 HP, 9 damage, +4 vs light | 70 ore, 62 HP, 8 damage, +3 vs light |
| Spiner | 35 HP, 12 s build | 32 HP, 14 s build |
| Trooper | 45 HP, range 5 | 50 HP, range 5.5 |
| Bastion | 150 ore + 75 flux | 140 ore + 60 flux |
| Anchor (Bastion) | shots splash 50% | shots splash 35% |
| Thornwild regeneration | after 5 s out of combat, 1%/s + 0.5 HP/s | after 8 s, 1%/s, nothing flat |

The regeneration numbers moved out of `Entity.Regenerate` into `FactionDef` (`regenDelay`, `regenPercent`, `regenFlat`), read through `RegenRules.PerSecond`.

The report's four proposals (Ravager, regeneration, Trooper 50 HP, Bastion price) were applied first, together with the AI changes below. That brought mirrors from 90% to 79% Thornwild (60 matches). The rest came from ten tuning runs:

- **Trooper range 5.5 and Ravager bonus +3.** Spiners outranged Troopers, and Ravagers still beat Lancers one on one.
- **Spiner 32 HP and 14 s build.** Easy builds mostly the first unit in each structure's list, so Easy mirrors came down to Spiner swarms against Troopers. The Spiner now builds as fast as a Trooper.
- **Anchor splash 35%.** Once Hard used Anchor, anchored Bastions decided every Hard mirror on their own: Directorate won 20 of 20, with kills 222 to 79. With 35% splash, the same run went 11-9.
- **Lancer unchanged.** A Lancer at 65 HP (tried twice) turned Hard mirrors into 100% Directorate.

### AI behaviours added (`AI/`)

- **Research** (`ResearchPlanner`, `AIController.ManageResearch`). Order: Weapons 1, Armour 1, then the level 2s, at an idle research structure. It starts a level only when ore and flux each cover the cost plus a reserve, and never while saving for a base or under attack. Hard builds the research structure as soon as its barracks is up and holds production back to pay for research (reserve 0, 50 for level 2s). Normal researches with a 50 reserve (150 for level 2s). Easy researches level 1s only, after 10 minutes, with a 150 reserve.
- **Abilities** (`AbilityAI`, `AI/AIController.Abilities.cs`). The AI uses the same calls as player orders. Hard decides every 1 s, Normal every 1.2 s at a 70% chance per opening, and Easy every 5 s at 25%. Every ability that costs flux keeps 75 flux in the bank.
  - **Overclock:** when the target is in range and the unit keeps half its health after paying.
  - **Anchor:** when holding ground (at home, or the attack is stalled in a fight around the Bastion) with an enemy in anchored reach. Unanchor when nothing is in reach, the army moves on, or it retreats. Anchored Bastions are checked every think at every difficulty. Easy doesn't anchor.
  - **Barbed Volley:** Hard targets a kill first, then a heavy, then the weakest. Normal and Easy target the nearest.
  - **Pounce:** Hard targets a kill first, then light prey, never into the heavies. Normal and Easy target the nearest.
  - **Surge Dash:** closes a gap one dash can cross. Raiders dash onto workers; other Lancers dash onto their target or the nearest enemy.
  - **Quake Stomp:** when 3 or more enemies are in the radius, one Behemoth per crowd.
  - **Mend / Field Repair:** a worker heals the most-hurt unit near home once no enemy is near it.
- **Less idling** (`MoveOutLogic`, `IdleClock`).
  - An army idle at home for 60, 75 or 90 s (Hard, Normal, Easy) moves out unless the known enemy is far stronger (below 0.8, 0.7 or 0.6 of its power). An army of 46, 40 or 34 supply at home moves out whatever the odds.
  - Normal and Hard counter-attack within 25 or 20 s of beating off an attack, if still stronger than the enemy army they know about.
  - Both kinds of launch skip the attack cooldown. The first attack time and the 20 s lock after a retreat still hold.
  - First attacks moved earlier: Easy 7 to 6 min, Normal 5 min to 4:20, Hard 6 to 5 min.
- **Easy scouting.** The worker scout leaves at 70 s (was 150 s). At 150 s the enemy already had units at its rally point, which killed the scout before it saw their base.
- **Rebuilding.** Round 1 never rebuilt for two reasons: the AI had always spent its ore by the time its last base fell, and its workers died first. Now:
  - It keeps a new HQ's price in the bank while its only base is overrun: below 60% health, or facing more than twice the defending power.
  - It sends the worker farthest from the fight to start a base elsewhere as soon as that happens.
  - With no base left, it cancels queued units and research (full refunds) to raise the money.
  - If every site is ruled out by recent failures or nearby enemies, it falls back to any site with ore.
- **New result-line fields:** `moveOuts`, `pushes`, `evacuations`, `research`, `abilities`, `abilityMix`. The report has a new "Research, abilities and moving out" section.

### Fixes after review (PR #4)

- **Overrun needs a real attack at the main base.** The enemy near the main base must add up to 4 supply or more, and our turrets there count as defenders with the army. Before, one fighter near any building, with the army out attacking, counted as overrun: production froze and a worker went off to build a second main base. The money is kept until the new foundation is placed, including the walk there (saving for a trip gives way under attack).
- **A push needs a real defence** (4 or more enemy supply at its peak), and a push or move-out now skips the cooldown even when the army is also ready to attack.
- **Every launch waits for a look on stale news**, move-outs and pushes too, on Normal and Hard. A look that arrived or failed lately lets it go.
- **Evacuations only go to sites not ruled out** by recent failures or enemies nearby. The fallback to any site with ore is kept for a side with no base left, which now picks the site before cancelling its queue.
- **Anchor ignores enemy workers**, and with no base left anchored units unanchor so they can join the all-in or the rebuild.
- **Units built counts only trained units.** The six starting workers no longer count, so rigger and tender counts are 6 lower than in round 1.
- **Harness:** the even faction split by slot (above), a check that every process logged as many results as it was asked for, and a "p0 vs p1 by slot" line in the report.

## Before and after

| | Round 1 | Round 1b (first version) | Round 1b (re-run) |
|---|---|---|---|
| Thornwild share of mirror wins | 54 of 60 (90%) | 30 of 60 (50%) | **44 of 60 (73%)** |
| Easy mirror (Thornwild wins) | 100% | 75% | 85% |
| Normal mirror | 80% | 65% | 90% |
| Hard mirror | 90% | 10% | 45% |
| Mirror wins by slot, p0-p1 (easy / normal / hard) | - | 7-13 / 5-15 / 10-10 | **11-9 / 12-8 / 9-11** |
| Higher difficulty wins cross matches | 51 of 60 | 55 of 60 | 58 of 60 |
| Hard beats Easy / Normal / Normal beats Easy | 20/20, 18/20, 13/20 | 20/20, 16/20, 19/20 | 20/20, 18/20, 20/20 |
| Idle army, Easy / Normal / Hard (s per side) | 313 / 252 / 246 | 317 / 204 / 198 | 313 / 223 / 204 |
| Idle share of the match, Easy / Normal / Hard | about 59% / 50% / 45% | 50% / 37% / 36% | 52% / 42% / 38% |
| Sides idle for more than half the match | 132 of 240 | 46 of 240 | 70 of 240 |
| Attacks per side, Easy / Normal / Hard | 0.8 / 1.2 / 1.5 | 1.2 / 1.9 / 2.4 | 1.2 / 1.5 / 1.9 |
| Pushes per side, Normal / Hard | - | 0.5 / 1.6 | 0.15 / 0.95 |
| Research levels per side, Easy / Normal / Hard | 0 / 0 / 0 | 0.1 / 2.0 / 3.9 (of 4) | 0.15 / 2.15 / 3.95 (of 4) |
| Ability uses per side, Easy / Normal / Hard | 0 / 0 / 0 | 11 / 63 / 142 | 10 / 61 / 129 |
| Easy sides that never found the enemy base | 50 of 80 | 8 of 80 | 11 of 80 |
| Lost main bases rebuilt | 0 | 38 (36 sides) | 16 (16 sides) |
| Evacuations started | - | about 85 | 45 |
| Sides that ended all-in | 109 | 108 | 102 |
| Median match length | 528 s | 555 s | 510 s |

Round 1's idle shares are estimated from its idle seconds and median match lengths. Round 1b's are measured per side.

**Do the conclusions hold?** Partly.

- **The faction balance doesn't.** The first version's 50% Thornwild was partly the slot split. With slot 0 the Directorate in 12 of 20 matches, the first version reported a slot bias (Normal mirror: p1 won 75%) that was really a faction effect. With the split even, mirrors are 73% Thornwild and slot no longer matters much (p0 won 32 of 60, 53%). Easy and Normal mirrors are mostly Thornwild (85% and 90%). Hard mirrors are close to even (Directorate 55%), not 90% Directorate.
- **The difficulty order holds and is cleaner:** Hard > Normal > Easy, 58 of 60 cross matches to the higher difficulty, both upsets Hard Directorate losing to Normal Thornwild.
- **The AI improvements hold, a little weaker.** Research, abilities and scouting are much as before. Fewer pushes and attacks, and more idling (70 sides idle for over half the match, against 46), since a lone raider no longer opens a push and stale news now holds move-outs for a look. Rebuilds dropped from 38 to 16 because a passing fighter no longer starts an evacuation. None of the 16 rebuilt sides won.

## Still off

- **Faction balance.** Thornwild wins 73% of mirrors: 85% of Easy ones and 90% of Normal ones, while Hard mirrors are close to even. The reading from the first version still fits: Directorate's strength is in active play (Anchor, Overclock, Dash, focus fire), so it does best under Hard, while Thornwild's regeneration works the same at every difficulty. With the split even, the gap at Easy and Normal is larger than the first version showed. The next balance pass should look at Easy and Normal Directorate (Trooper against Spiner and Ravager without micro), as well as the Lancer against the Ravager and the Behemoth against the Bastion under Hard.
- **Idle share** is over a third of the match at every difficulty, and Easy idles half of it. Most of it comes before the first attack, which stays late on purpose (Easy 6 min). Holding move-outs for a look on stale news adds some.
- **Rebuilds rarely save a match.** 16 sides rebuilt and none went on to win. Most rebuilds come while the enemy army is still on the old base. All-in endings are as common as before.
- **Easy researches almost nothing** (6 of 80 sides), as intended ("late or not at all"): its 150 reserve plus the cost is rarely in the bank after 10 minutes.
- **Losers that never attacked:** 22 of 120 (round 1: 16; first version: 27). Not looked into yet.
- **One timeout** (1500 s), scored on supply and structures.

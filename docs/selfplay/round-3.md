# Self-play round 3: trimming the Drift

**Setup.** The same as [round 2](round-2.md): 360 AI-vs-AI skirmishes on Ridgeline, all three faction pairings × all six difficulty pairings × 20 matches, sides swapped every other match, fixed 1/30 s step, seeds 1000-1019, 1500 s limit.
- **Round 3** ([round-3-data.md](round-3-data.md)): `tools/selfplay.sh round-3 20 8` on balance-round-3 at 8ae6f58. It took 36 minutes, sharing the Mac with other runs.
- **Round 3b** ([round-3b-data.md](round-3b-data.md)): the same, plus Drift salvage 15% → 10%. It used the same job list, seeds and arguments as `tools/selfplay.sh`. To save time it ran alongside round 3, with its own player built with that one change, driven by a copy of the script's job loop.
- **Build.** story-3d at 8aa5144, merged with main at 5e2440d. That includes the story-3d review fixes that came in while round 2 was running (Moorings edge cases, mission code). To check they didn't move the numbers on their own, I re-ran the unchanged Deckhand at this commit for the Drift's Normal and Hard mirrors (below). Normal matched round 2 exactly (92.5%), and so did Hard (68%).

**Health.** Round 3: 0 exceptions, 0 incomplete batches, 1 timeout. Median length 540 s (range 358-1500 s). Round 3b: 0 exceptions, 0 incomplete batches, 4 timeouts. Median length 535 s (range 358-1500 s).

**Final version: round 3c** (Deckhand 14 s, salvage 10%), run and results in [its own section](#round-3c-deckhand-14-s-the-version-to-merge) below.

## The change

**Deckhand build time 13 s → 15 s.** Nothing else on the Deckhand moved. It stays at 32 HP, 7 damage, 40 ore, 5.5 range.

The task was to part-revert the story-3a review buff (30 HP / 6 damage → 32 / 7). That can't be done with the balance tests passing: `LightUnitsTradeRoughlyEvenlyForTheirCost` already sits at a 19% gap at the current numbers (Picket 0.174 against Deckhand 0.141, limit 20%). Any cut to hit points, damage or rate of fire, or any rise in cost, lowers the Deckhand's value and fails it:

| Deckhand | Value vs Picket | Gap to the Picket | Test |
|---|---|---|---|
| 32 HP, 7 dmg, 40 ore (now) | 0.141 | 19% | passes |
| 30 HP, 7 dmg | 0.132 | 24% | fails |
| 32 HP, 6.5 dmg | 0.129 | 26% | fails |
| 30 HP, 6 dmg (pre-review) | 0.110 | 37% | fails |
| 32 HP, 7 dmg, 45 ore | 0.112 | 36% | fails |

The review buff was what brought the Deckhand inside the test when the test began counting armour. So the trim went on build time, which the test doesn't see.

## Before and after

Faction win shares are of decided matches, faction mirrors left out.

| | Round 2 | Round 3 (Deckhand 15 s) | Round 3b (+ salvage 10%) |
|---|---|---|---|
| **Faction balance, mirror difficulties** | Drift 76%, Seamkin 39%, Compact 35% | Drift 62%, Seamkin 48%, Compact 40% | **Drift 58%**, Seamkin 51%, Compact 41% |
| Compact vs Drift (mirror) | Drift 48-12 (80%) | Drift 42-18 (70%) | Drift 41-19 (68%) |
| Drift vs Seamkin (mirror) | Drift 43-17 (72%) | Drift 32-28 (53%) | Seamkin 31-29 (Drift 48%) |
| Compact vs Seamkin (mirror) | 30-30 | 30-30 | 30-30 |
| Easy mirrors | Drift 68%, Seamkin 42%, Compact 40% | Drift 62%, Seamkin 45%, Compact 42% | Drift 55%, Seamkin 50%, Compact 45% |
| Normal mirrors | Drift 92%, Compact 30%, Seamkin 28% | Drift 88%, Compact 32%, Seamkin 30% | Drift 85%, Compact 32%, Seamkin 32% |
| Hard mirrors | Drift 68%, Seamkin 48%, Compact 35% | **Seamkin 70%**, Compact 45%, Drift 35% | Seamkin 70%, Compact 45%, Drift 35% |
| Slot bias (mirror difficulties) | p1 103-77 (57%); Easy 38-22, Normal 32-28, Hard 33-27 | p1 102-78 (57%); Easy 36-24, Normal 34-26, Hard 32-28 | p1 98-82 (54%); Easy 31-29, Normal 35-25, Hard 32-28 |
| Difficulty order (cross matches) | higher won 166 of 180 | higher won 170 of 180 | higher won 173 of 180 |

Per pairing and difficulty in round 3 (mirror difficulties, 20 matches each):

| | Easy | Normal | Hard |
|---|---|---|---|
| Compact vs Drift | Drift 14-6 | Drift 18-2 | 10-10 |
| Drift vs Seamkin | Drift 11-9 | Drift 17-3 | Seamkin 16-4 |
| Compact vs Seamkin | Compact 11-9 | Compact 11-9 | Seamkin 12-8 |

And in round 3b:

| | Easy | Normal | Hard |
|---|---|---|---|
| Compact vs Drift | Drift 13-7 | Drift 18-2 | 10-10 |
| Drift vs Seamkin | Seamkin 11-9 | Drift 16-4 | Seamkin 16-4 |
| Compact vs Seamkin | Compact 11-9 | Compact 11-9 | Seamkin 12-8 |

## What the build time did

**It moved Hard a lot and Normal barely.**

- **Hard:** Drift 68% → 35%. The baseline re-run at this commit (13 s Deckhand, Hard mirrors, 40 matches: [Compact vs Drift](probe-hard-bt13-cd-data.md) 6-14, [Drift vs Seamkin](probe-hard-bt13-ds-data.md) 13-7) gave the Drift 27 of 40, the same as round 2, so the drop is the build time. Hard AIs run up to four Slipways on a 44-worker economy, so they are limited by production time, not ore. Two more seconds per Deckhand cost them about 13% of their output. The Hard Drift now loses its army by 10 minutes (army power 124 at 10 minutes, against 378 in round 2). The Hard Seamkin gained most: 70%. That overshoots: Hard is now as lopsided against the Drift as it was for them.
- **Normal:** 92% → 88%. Normal AIs are capped at three Slipways and spend from a 30-worker economy, so they are short of ore, not time. They built *more* Deckhands than before (54 per winning match, cut from other units).
- **Easy:** 68% → 62%.

## Why Normal didn't move: it isn't the Deckhand

Before the full round I tried each lever on the Drift's Normal mirrors only (Compact vs Drift and Drift vs Seamkin, 20 each, the same seeds). These are 40-match samples, so ±3 wins is noise:

| Normal-mirror probe (one change each) | Drift wins of 40 | Data |
|---|---|---|
| None: the round-2 Deckhand at this commit | 37 (92.5%) | [probe-base](probe-base-data.md) |
| Deckhand build time 13 → 15 s (this round) | 35 (88%) | [probe-bt15](probe-bt15-data.md) |
| Deckhand range 5.5 → 5.0 | 35 (88%) | [probe-range5](probe-range5-data.md) |
| Salvage 15% → 10% | 37 (92.5%) | [probe-salv10](probe-salv10-data.md) |
| Diver speed 4.0 → 3.6 | 34 (85%) | [probe-diver36](probe-diver36-data.md) |
| Deckhand back to 30 HP / 6 dmg (fails BalanceTests; probe only) | 35 (88%) | [probe-dh30-6](probe-dh30-6-data.md) |
| Build time 15 s + salvage 10% + Diver speed 3.6 together | 31 (78%) | [probe-combo](probe-combo-data.md) |

Nothing on the Deckhand moves Normal. Even the full revert to 30 HP / 6 damage left the Drift at 88%. The AI then built 15 Deckhands a match instead of 73 and won with other units. The Normal Drift edge is somewhere else.

**The likeliest place is scouting.** In round 3, a Normal side facing the Drift almost never finds the Drift's main base. Against each other, the Compact and the Seamkin nearly always do. No side in round 3 won a match without finding the enemy main.

| Round 3, mirror difficulties | Sides | Never found the enemy main | Wins |
|---|---|---|---|
| Normal Compact vs Drift | 20 | 18 | 2 |
| Normal Seamkin vs Drift | 20 | 9 | 3 |
| Normal Compact vs Seamkin | 20 | 4 | 11 |
| Normal Seamkin vs Compact | 20 | 0 | 9 |
| Normal Drift vs either | 40 | 4 | 35 |
| Hard, any side | 120 | 0 | 60 |

I traced one match (seed 1000, Normal Compact vs Drift) with temporary logging. The traces aren't committed.
- The Compact's worker scout leaves at 75 s and is killed about 30 cells short of the Mooring.
- Every later scout is a Picket, which is slower than every Drift unit. Each one dies on the way.
- The Drift's own scout reaches the Compact base at 107 s.
- A scout that dies is cleared without leaving any record. `scout != null` is false for a destroyed Unity object, so the death check in `Scouting()` never runs. The AI then keeps holding its attack for a look it never gets (`ScoutLogic.HoldAttackForLook`, intel freshness 60 s on Normal).

Easy has no intel hold (`intelFreshness = 0`). Hard has more scouts and raids, and found the base in every match.

Recording a dead scout as a finished look didn't change the result on its own: 35 of 40 ([probe-scoutfix](probe-scoutfix-data.md), probe only, not committed). So the dead scouts are a symptom. The Drift kill or outrun everything sent at them, and the Normal attackers never reach the Mooring. This needs an AI look, not another stat change. See the proposals.

## Salvage 15% → 10% (round 3b)

The Drift were still above 60% after round 3 (62%), so round 3b added the second lever on top of the 15 s Deckhand: `salvageShare` 0.15 → 0.10.

- **Overall:** Drift 62% → 58%. Drift vs Seamkin is now even (29-31). Compact vs Drift is 41-19 (68%), from 42-18.
- **Easy:** the only difficulty that moved. Drift 62% → 55%, and the Drift lost Drift vs Seamkin 9-11. Easy armies fight longest (median 732-834 s), so salvage has the most fights to pay out from.
- **Normal:** 88% → 85%, within noise. The Normal-only probe of salvage alone said the same (92.5%). Salvage isn't what wins Normal.
- **Hard:** unchanged (35%). The same matches went the same way.
- **Salvage itself:** winning Drift sides now salvage 783 ore a match, against 1194 in round 3 and 1238 in round 2.

## Mirrored starts: the slot bias is the map

New test-only option: `-rts-mirror-starts` (DevHooks), passed by `MIRROR_STARTS=1 tools/selfplay.sh ...`. Slot 0 starts in the far corner (110, 110) and slot 1 in the near one (14, 14). The factions, the slots and the AI tick order stay as they are. `Scenarios.RidgelineStart` holds the rule, and three EditMode tests cover it (MirrorStartsTests).

I ran Compact vs Seamkin, mirror difficulty, 20 matches with normal starts and 20 with mirrored starts, seeds 1000-1019, on Normal (the requested check) and again on Easy, where round 2's bias was largest:

| Compact vs Seamkin | Normal starts: p0 (near corner) - p1 (far) | Mirrored starts: p0 (far corner) - p1 (near) |
|---|---|---|
| Normal vs Normal | 9-11 | 13-7 |
| Easy vs Easy | 9-11 | 12-8 |
| Both | 18-22 (p1 55%) | 25-15 (p0 62%) |

**The bias flips with the starts.** With normal starts p1 is ahead. With mirrored starts p0 is ahead. Either way, the side in the far corner wins: 47 of 80 (59%). That matches the 57% p1 share in round 2 and round 3 (180 decided mirror matches each). So the far corner (110, 110) is the stronger start, by roughly 7-9 points.

Two caveats:
- 80 matches is small. 47 of 80 is about 1.6 standard deviations from 50%, so this points to the map without proving it. Together with the two 360-match rounds it is consistent.
- Outcomes are chaotic seed by seed. In only 10 of 20 Normal seeds did the same corner win both versions. The effect shows only in aggregate.

Faction balance was unaffected: Compact vs Seamkin came out 11-9 and 7-13 on Normal, and 11-9 and 12-8 on Easy (Compact first).

Data: [Normal, normal starts](round-3-starts-normal-data.md), [Normal, mirrored](round-3-starts-mirrored-data.md), [Easy, normal starts](round-3-starts-easy-normal-data.md), [Easy, mirrored](round-3-starts-easy-mirrored-data.md). The Easy pair ran with the round-3b player; salvage affects only the Drift.

Ridgeline is point-mirrored in code (rocks and expansions are reflected through the centre), so the asymmetry is in something the mirror doesn't cover. Candidates:
- The cell rounding of the ore arcs. `Mathf.FloorToInt` of mirrored positions is symmetric except on exact integers.
- The order expansions are listed in (`expansionSites`). The AI breaks distance ties by list order.
- Map-edge clamping near (0, 0) against (127, 127).

## Round 3c: Deckhand 14 s (the version to merge)

Trevor chose to pull the Deckhand back to 14 s, keeping salvage at 10%, because 15 s overshot on Hard. `tools/selfplay.sh round-3c 20 8` on balance-round-3c at cb9a5c4, same seeds and job list as rounds 3 and 3b ([round-3c-data.md](round-3c-data.md)). Health: 360 matches, 0 exceptions, 0 incomplete batches, 0 timeouts; median length 512 s (range 346-1497 s). main (army cap, iOS stripping fixes) was merged in after the run; the army cap is off on desktop, so self-play is unaffected.

| Mirror difficulties | Round 2 (13 s, 15%) | Round 3b (15 s, 10%) | **Round 3c (14 s, 10%)** |
|---|---|---|---|
| Overall | Drift 76%, Seamkin 39%, Compact 35% | Drift 58%, Seamkin 51%, Compact 41% | **Drift 59%, Seamkin 50%, Compact 41%** |
| Easy | Drift 68%, Seamkin 42%, Compact 40% | Drift 55%, Seamkin 50%, Compact 45% | Drift 55%, Compact 48%, Seamkin 48% |
| Normal | Drift 92%, Compact 30%, Seamkin 28% | Drift 85%, Compact 32%, Seamkin 32% | Drift 75%, Seamkin 40%, Compact 35% |
| Hard | Drift 68%, Seamkin 48%, Compact 35% | Seamkin 70%, Compact 45%, Drift 35% | **Seamkin 62%, Drift 48%, Compact 40%** |
| Compact vs Drift | Drift 80% | Drift 68% | Drift 41-19 (68%) |
| Drift vs Seamkin | Drift 72% | Drift 48% | 30-30 |
| Compact vs Seamkin | 30-30 | 30-30 | 30-30 |
| Slot bias (p1) | 103-77 (57%) | 98-82 (54%) | 99-81 (55%); Easy 35-25, Normal 33-27, Hard 31-29 |
| Difficulty order (cross) | 166 of 180 | 173 of 180 | 169 of 180 |

- **Hard is fixed.** The Drift goes from 35% back to 48%, close to even; Seamkin from 70% to 62%.
- **Overall share holds** at 59% (58% in 3b), and Drift vs Seamkin stays even.
- **Normal reads 75%**, down from 85%. Each Normal row is 40 Drift matches, and no stat probe moved Normal before, so treat it as borderline (4 wins, just past the ±3 noise band above), likely noise around the known AI scouting problem (round 4, item 1) rather than a gain from the build time.
- Easy is unchanged.

**Recommendation: merge round 3c (Deckhand 14 s, salvage 10%).** This replaces the round 3b recommendation below, which is kept for the record.

## Round 3b recommendation (superseded by 3c above)

**Commit round 3b: Deckhand build time 15 s and salvage 10%.** Both are on balance-round-3.

- It is the closer of the two to the target. Overall Drift share is 58% (round 3: 62%, round 2: 76%), and Drift vs Seamkin is even.
- Easy is close to even, at 55% for the Drift.
- Compact vs Seamkin stays 30-30 in every variant.
- It doesn't hurt anything that round 3 alone got right.

What it doesn't fix:
- **Normal is still 85% Drift.** No stat change I tried moves it (see the probes). The cause looks like the Normal AI's scouting and attack-hold against the Drift, which needs AI work, not numbers.
- **Hard has swung to 35% Drift**, from 68%. The overshoot comes from the build time (Hard AIs are production-limited), not from salvage.

Round 3 alone (Deckhand 15 s, salvage 15%) is the other variant: Drift 62% overall, Easy 62%, Normal 88%, Hard 35%. It keeps the salvage trait at full strength, but it leaves Easy and Drift vs Seamkin further from even. It's worth going back to if salvage 10% turns out to make the Drift feel flat in play.

## Proposals for round 4

1. **The Normal AI against the Drift.** Find out why Normal sides never locate the Drift main. Then let a lost scout count as news, and send an army-sized look rather than single slow units. Measure the Normal mirrors first. Until that is fixed, Normal numbers don't tell us much about Drift balance.
2. **Hard.** Done in round 3c: 14 s brought the Hard Drift back from 35% to 48%. Hard Seamkin now leads at 62%; re-measure Hard after the Normal AI fix before touching it.
3. **The map.** Find what makes (110, 110) the better start. Check the ore-arc cells and the expansion order first. Until then, every round's slot numbers carry about a 57-43 tilt; swapping sides each match keeps faction shares fair.
4. **The light-unit test.** `LightUnitsTradeRoughlyEvenlyForTheirCost` leaves no room to trim the Deckhand's stats. If a stat trim is wanted, the test's tolerance or its pairing needs a decision first.

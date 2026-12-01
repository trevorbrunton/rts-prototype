# Self-play round 2: three factions, signatures in

**Setup.** 360 AI-vs-AI skirmishes on Ridgeline:
- **Pairings:** all three faction pairings (Compact vs Drift, Compact vs Seamkin, Drift vs Seamkin) × all six difficulty pairings × 20 matches each.
- **Swaps:** sides are swapped every other match, so each slot plays each faction exactly half the time in every pairing.
- **Match settings:** fixed 1/30 s step, seeds 1000-1019, 1500 s game-time limit.
- **Full numbers:** [round-2-data.md](round-2-data.md).
- **Re-run:** `tools/selfplay.sh round-2 20 8`, which took 29 minutes on 8 cores.

**Build.** story-3d at 4c689d3. This includes:
- the three factions;
- Phasing and resonance fields (Seamkin), Moorings (Drift) and Gate Anchors (Compact);
- every review fix up to PR #7's first CodeRabbit round.

The later fixes (the 3d review, and the PR #7 follow-ups on Land, the drift order and the cargo cube) came in while the round was running. They change mission code and rare Moorings edge cases, so I don't expect them to move these numbers much, but they weren't measured.

**Health.** 0 exceptions, 0 incomplete batches. 2 matches hit the 1500 s limit. Median length 507 s (range 337-1500 s).

## Headline

| | Result |
|---|---|
| Faction balance, mirror difficulties | **Drift 76%**, Seamkin 39%, Compact 35% |
| Compact vs Drift (mirror difficulties) | Drift 48-12 (80%) |
| Drift vs Seamkin (mirror difficulties) | Drift 43-17 (72%) |
| Compact vs Seamkin (mirror difficulties) | 30-30 |
| Normal mirrors only | Drift 37 of 40 (92%), Compact 30%, Seamkin 28% |
| Difficulty order (cross matches) | higher difficulty won 166 of 180 |
| Slot bias (mirror difficulties) | p1 wins 103-77 (57%); Easy 38-22 |

**The Drift are the problem.** In mirror-difficulty matches they beat the Compact 80% of the time and the Seamkin 72%. Across all difficulty pairings, which mixes in cross-difficulty games, those are 74% (89 of 120) and 62% (75 of 120). By difficulty, the Drift's mirror-difficulty win rate against both opponents combined is:
- Easy: 68%.
- Normal: 92%.
- Hard: 68%.

These per-difficulty figures pool both opponents, so they don't give the rate against each faction at each difficulty.

The Compact and the Seamkin are even with each other. That matches what round 1b and the story-3a check found: the Drift (and the Thornwild before them) have been strongest at Normal all along. The Seamkin's 42-53% in the story-3b and story-3c checks came from small samples; at 20 per pairing they sit at 39%.

**Difficulty still orders correctly.** Hard beat Easy 60-0 and Normal beat Easy 54-6. Hard beat Normal 52-8, and the 8 upsets were all Hard Compact losing to Normal Drift: the faction gap is bigger than the gap between Normal and Hard.

**Slot 1 wins more than it should.** In mirror-difficulty matches p1 wins 57%. It is worst on Easy (38-22) and close to even on Normal (32-28) and Hard (33-27). Each faction played each slot equally often, so the likeliest cause is the map or the start positions. That is a hypothesis, not a finding: even faction counts per slot don't rule out a faction interaction that depends on the slot. Round 1b, with two factions, measured 53% p0 (slightly the other way), so this is new or has grown. Worth one test: rerun a pairing with start positions mirrored. If the bias follows the start positions, it's the map.

## Why the Drift win

Read from the data's winner/loser tables and build-up figures:

- **Deckhand mass.** Drift winners trained 58 Deckhands per match against 45 in losses, and *fewer* Scrapjacks (18 against 26). The cheap ranged light unit, buffed to 32 HP / 7 damage in the story-3a review, is the core of every Drift win. Scrapjack-heavy armies lose.
- **Salvage snowball.** Winning Drift sides salvaged 1238 ore per match, losing ones 674. Salvage pays out after every won fight, so an early lead compounds.
- **An early army lead, then a fall-off.** At 5 minutes the Normal Drift has the most supply (65 against 47 and 56) and the largest army (909 against 573 and 822). By 10 minutes its average army power is the lowest of the three (294). These averages only cover matches still running at each time, so the 5- and 10-minute figures may not be the same matches. Our reading is a hypothesis: the Drift trade their army away winning the early fights and close games out, rather than out-scaling. Per-match build-up curves would confirm it.

## Signature mechanics in play

| | Easy | Normal | Hard |
|---|---|---|---|
| Drift sides that relocated a base (of 80) | 59 | 15 | 13 |
| Relocating Drift sides that went on to win | 12 | 0 | 0 |
| Compact Gate Anchor transits (all sides) | 0 | 47 | 166 |
| Seamkin Phase uses per side | 2.3 | 43.0 | 95.2 |

- **Moorings** work as a last resort and almost never save a game. The AI only lifts the Mooring when it is overrun, and every Normal and Hard side that did lost anyway. Drift worker evacuations are near 0 (0.07 / 0.00 / 0.01 per side), because relocation replaces them.
- **Gate Anchors** see real use on Hard: 166 transits, about 2 per Hard side. Normal sides rarely have two bases long enough to use them. Easy never builds them.
- **Phasing** is the Seamkin's most used ability on Normal and Hard, by far.
- **Seamkin Easy evacuates in every match (1.00 per side).** Easy Seamkin lose their base often enough to try, and evacuations aren't replaced by relocation for them. Not a bug, but it shows how often Easy Seamkin get overrun.

## AI health

- An idle army for more than half the match: 182 of 720 sides. Easy idles about half the match, Normal and Hard about 40%; similar to round 1b.
- Losers that never launched an attack: 79 of 360.
- Supply-blocked over a minute: 11 sides.
- Hard always scouts. 63 Easy and 66 Normal sides never scouted.

## Proposals for round 3

In order:

1. **Bring the Drift down, mainly through the Deckhand.** Revert part of the story-3a review buff, e.g. 32 HP / 7 damage to 30 HP / 6.5, or add 1 s to its build time. Then measure the Normal mirror first: it is the most lopsided.
2. **Salvage 15% → 10%**, if the Deckhand change alone doesn't get Compact vs Drift inside 40-60%. It shrinks the snowball without removing the trait.
3. **Leave Compact vs Seamkin alone.** It is 30-30.
4. **Check the slot bias.** Rerun one pairing with the start positions mirrored. If p1 still wins 57%, look at the Ridgeline starts: ore distance and ramp.
5. **AI:** make the Drift relocate *before* the base is lost, e.g. at the first serious attack while the army is away. Otherwise Moorings stay a death animation. Normal could use its Gate Anchors more once it holds two bases.

One balance number per change, re-measured each time, at 20 matches per pairing. The story-3 checks show that 6 per pairing swings by 10 points.

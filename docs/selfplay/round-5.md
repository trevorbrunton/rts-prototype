# Self-play round 5: the Seamkin gaps

**The ask.** After round 4 the Seamkin still beat the Compact 42-18 in mirror-difficulty matches and won 90% of Easy vs Easy.

**The change** (Trevor chose it from the probes below):
- **Sounding Posts no longer turn debris into ore** (was 0.2 a second from a 300-ore pile per post). The rule stays in code (`resonanceOre`, `debrisPool`) for missions and tuning files.
- **Dissonance only slows** (was 18 damage plus a 3 s slow to 60%). Like any hit it still does the 0.5 minimum damage.

**Setup.** Trevor's Mac, its own worktree, Ridgeline, seeds 1000-1019, a fixed 1/30 s step, sides swapped every other match. Probes were tuning files (`docs/selfplay/tuning/probes-sk/`) on main 88dd351, 20 matches per cell. The full check is 360 matches: [full-round5-data.md](full-round5-data.md). It is compared with [full-cand-a-data.md](full-cand-a-data.md), which equals main after round 4. Rebuilt with the coded change, Easy Compact vs Seamkin replayed identically to the tuning run.

## Results

| Full round, 360 matches | Main (round 4) | Round 5 |
|---|---|---|
| Faction balance, mirror difficulties | Compact 42%, Drift 41%, Seamkin 68% | **Compact 48%, Drift 50%, Seamkin 52%** |
| Compact vs Seamkin, mirror difficulties | Seamkin 42-18 | Seamkin 33-25, 2 draws |
| Drift vs Seamkin, mirror difficulties | Seamkin 39-21 | **Drift 32-28** |
| Compact vs Drift, mirror difficulties | Compact 32-28 | Compact 32-28 |
| Easy vs Easy (Compact / Drift / Seamkin) | 22% / 38% / 90% | **39% / 55% / 55%** |
| Normal vs Normal | 50% / 48% / 52% | 55% / 52% / 42% |
| Hard vs Hard | 52% / 38% / 60% | 50% / 42% / 58% |
| Higher difficulty won (cross matches) | 179 of 180 | 174 of 180 |
| Timeouts | 3 | 3 |
| Median length (Easy mirrors) | 518 s (623 s) | 527 s (812 s) |
| Normal army comebacks | 22% | 25% |
| Sides supply-blocked over a minute | 16 | 17 |

At 40 matches a row, every faction is within noise of 50% at each difficulty. The Normal Seamkin dip to 42% is the one to watch. Five of the six upsets involve a Normal Seamkin, either beating a Hard side or losing to an Easy one.

## Why the Easy Seamkin won

The traces (`TRACE=10`) show every Easy match running the same way, and nobody losing by attacking into the Seamkin base:
1. Both Easy armies leave home at 361 s with equal power (about 1300-1400 each).
2. They meet mid-map, and 20-30 s later the loser has 6-8 units left. The Seamkin keep 25-36.
3. The loser dies at home within 60-150 s. 18 of 18 Compact losers and 18 of 18 Drift losers took their biggest loss in that one clash.

At Normal the same clash happens around 300 s, but it is even: Compact vs Seamkin was 9-11 and had 30% army comebacks.

The AI's "power" rating left out the things that won the clash. The Seamkin army at 360 s was worth about 5% more ore, from debris. Dissonance hit from 7 range, past the 5.5-range rifles, for 18 damage. And the Purl's +4 bonus applied to almost every enemy unit, because they are all Light.

## Probes

Wins of 20 for the Seamkin's opponent, same seeds. "d" is a draw.

| Probe | Change | Compact, Easy | Drift, Easy | Compact, Normal | Drift, Normal |
|---|---|---|---|---|---|
| baseline | none (main 88dd351) | 2 | 2 | 9 | 10 |
| k1 | fields off | 0 | 1 | 6 | 10 |
| k2 | Purl bonus 2 | 0 | 0 | 7 | – |
| k3 | Purl 80 ore | 2 | 3 | 10 | – |
| k4 | Thrum health 45 | 1 | 5 | 6 | – |
| k5 | Thrum ability cooldown ×100 | 0 | 1 | 9 | – |
| k6 | no debris ore | 4 | 5 | 11 | – |
| k7 | Dissonance does no damage | 3 | 4 | 11 | – |
| k8 | Thrum 55 ore | 2 | 3 | 2 | – |
| k9 | Thrum health 40 | 1 | 5 | 8 | – |
| k10 | Thrum damage 5 | 2 | 7 | 7 | – |
| c1 | debris 0.1, Dissonance 10, Purl bonus 3 | 1 (+1d) | 5 | 10 (+1d) | 9 |
| c2 | debris 0, Dissonance 10, Purl bonus 3 | 4 | 6 | 9 | 13 |
| c3 | debris 0, Dissonance 0, Purl bonus 3 | 9 | 10 | 13 | 15 |
| c4 | debris 0.1, Dissonance 10 | 3 (+1d) | 1 (+1d) | 11 | 7 |
| d1 | debris 0, Dissonance 5, Purl bonus 3 | 6 | 7 | 10 | 15 |
| **d2** | **debris 0, Dissonance 0 (shipped)** | **8 (+2d)** | **9** | **11** | **12** |
| d3 | c3 + Phase cooldown 10 | 9 | 11 | 14 | 15 |
| d4 | debris 0, Dissonance 5 | 9 (+2d) | 7 | 10 | 13 |

- No single change moved the Easy Compact past 4 of 20. The best single change for the Easy Drift was Thrum damage 5 (k10, 7 of 20), and it cost the Compact at Normal. The Easy gap was several small edges added together.
- Debris ore only matters at 0: at 0.1 (c1, c4), Easy stays near the baseline.
- The Purl's bonus is what keeps Normal even. Cutting it to 3 (c3, d1) made the Seamkin lose at Normal.
- A higher Thrum price (k8) backfired at Normal: the Normal AI swapped to Purls and the Compact won 2 of 20.
- Faster Phase (d3) changed nothing, because the AI doesn't wait on its cooldown.
- d4 (Dissonance keeps 5 damage) did as well in its own full round: 47% / 49% / 53%, with 4 upsets and 6 timeouts. It's the fallback if a slow-only Dissonance feels flat in play.

## Not fixed here

- **Normal Seamkin at 42%** in mirrors, and five of the six cross-difficulty upsets involve a Normal Seamkin. Within noise at 40 matches, but the next balance search should watch it.
- **Easy games are longer**: the median Easy mirror is 812 s, up from 623 s, now that Easy Seamkin stomps are gone.
- **Text:** the README, the Seamkin design note, names.md and the player manual described Sounding Post ore and Dissonance damage; all are updated with this round. No campaign hint or objective mentions either.

## Reproduce

The probe files change the numbers as they were *before* this round. On this build, `resonanceOre = 0` and `ability.amount = 0` do nothing.

```
FACTIONS="0:2" DIFFS="easy:easy" TRACE=10 tools/selfplay.sh sk-ce 20 8
python3 -I tools/selfplay_trace.py Logs/selfplay/sk-ce 30
NO_BUILD=1 DIFFS="easy:easy" FACTIONS="0:2" TUNING=docs/selfplay/tuning/probes-sk/c3.txt tools/selfplay.sh c3-ce 20 8   # on 88dd351
tools/selfplay.sh round-5 20 8     # the full round on the merged numbers
```

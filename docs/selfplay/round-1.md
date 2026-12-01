# Self-play round 1: what 120 AI-vs-AI matches say

**Setup.** 120 skirmishes on Ridgeline, all three difficulties against each other and themselves (20 matches per pairing, factions meant to swap every other match; see the note below on how that worked out), fixed 1/30 s step, seeded and repeatable. Same seed, same result line. Full numbers: [round-1-data.md](round-1-data.md). Logs: `Logs/selfplay/round-1/` (not committed). The data was produced by the code at commit `0cae3af` (harness from `3e08c3d`); to reproduce it, check that commit out first (`git checkout 0cae3af`) and run `tools/selfplay.sh round-1 20 8` there. Later code plays differently, and from round 1b the harness splits factions evenly by slot and no longer counts the 6 starting workers as trained (the worker counts in round 1 include them).

**Faction split by slot.** Round 1's runner played each pairing as four processes of 5 matches, and each process restarted the faction alternation at Directorate for slot 0. So slot 0 was the Directorate in 12 of the 20 matches of every pairing (3 of each 5), not 10. Results by slot here are partly results by faction. This was fixed in [round 1b](round-1b.md), where each batch starts on faction `start % 2` and each slot plays each faction 10 times per pairing.

**Health.** Every match finished with a base destroyed (no timeouts), no exceptions, median length 8 min 48 s (6:27 to 13:41).

## Headlines

1. **The Thornwild are far too strong.** In mirror-difficulty matches they won **54 of 60 (90%)**. Easy vs Easy and Normal vs Normal are almost one-sided, and 8 of the 9 upsets in cross-difficulty matches were a Directorate AI losing to an *easier* Thornwild AI.
2. **Difficulty order mostly holds.** Hard beat Easy 20/20 and Normal 18/20; Normal beat Easy only 13/20, and all 7 Normal losses were Normal Directorate losing to Easy Thornwild. That's the faction imbalance again, not a broken difficulty.
3. **The AI never researches and never uses abilities.** Upgrade levels were 0 in all 240 sides, and abilities aren't in the AI's vocabulary yet (slice 4b added them for players, with an AI-facing API).
4. **Armies sit idle too long.** 132 of 240 sides had their army idle for more than half the match; the average is about 4-5 minutes of idle army per side, with only 1-1.5 attacks per match. Matches are decided by one or two big fights.
5. **Easy rarely finds the enemy** (50 of 80 Easy sides never scouted the enemy base), and **all-in endings are common** (53 of 80 Easy sides, 36 Normal, 20 Hard ended in all-in after losing the main base). No base rebuilds happened.

## Why the Thornwild win

Value per resource (hit points × damage per second ÷ cost², a rough "how much fight do I get for my money"):

| Unit | Cost | HP | Armour | DPS | Range | Value |
|---|---|---|---|---|---|---|
| Ravager (Thornwild raider) | 60 | 75 | 1 | 11.2 | 1.3 | **234** |
| Spiner (Thornwild light) | 40 | 35 | 0 | 6.2 | 5.5 | 137 |
| Trooper (Directorate light) | 50 | 45 | 0 | 7.5 | 5.0 | 135 |
| Lancer (Directorate raider) | 75 | 60 | 0 | 7.8 (+6 vs light) | 3.0 | 83 |
| Rigger / Tender (workers) | 50 | 40 | 0 | 3.3 | 1.2 | 53 |
| Behemoth (Thornwild heavy) | 175+100 | 320 | 1 | 17.1 | 1.8 | 52 |
| Bastion (Directorate heavy) | 150+75 | 220 | 2 | 10.0 | 6.5 | 32 |

- The **Ravager** is the outlier: cheaper than a Lancer, more health, armour 1 (which cuts Trooper and Spiner damage by a sixth), and the highest damage per second in the game for its cost. Thornwild winners trained ~45 per match.
- The Thornwild also **regenerate** (1%/s plus 0.5 HP/s after 5 s out of combat), so the survivors of every fight come back full while Directorate units don't.
- The Directorate AI answered with masses of **Lancers** (48 per win, 33 per loss), because Lancers get bonus damage against Light and every Thornwild unit except the Behemoth is Light. But the Lancer's bonus doesn't make up for paying 75 for 60 HP at range 3 against a 60-cost Ravager with 75 HP and armour.
- The **Bastion** is the worst value in the game on paper; its strength (range 6.5, bonus vs Armored) only matters against Behemoths, which the Thornwild build few of.

## Recommended fixes (round 1 → step 2)

**Balance (Defs.cs data only):**
- Ravager: 60 → **70 ore**, HP 75 → **62**, damage 9 → **8**. Still the fastest, hardest-hitting raider, but no longer better than everything.
- Thornwild regeneration: start after **8 s** out of combat (was 5) and drop the flat +0.5 HP/s, keeping 1%/s. It stays the faction's identity without erasing every fight's losses.
- Trooper: HP 45 → **50** (the Directorate's line unit should trade evenly with the Spiner).
- Bastion: **140 ore + 60 flux** (was 150 + 75), so the anchored siege unit is worth building.
- Re-run self-play after each change; target 45-55% faction win rate in mirror matches.

**AI (no cheating; uses the existing API):**
- **Research:** once a research structure is complete and the AI isn't saving for an expansion, research Weapons 1, then Armour 1, then level 2s, whenever ore and flux are above the cost plus a reserve. Hard prioritises it; Easy researches late or never.
- **Abilities in fights:** Overclock Troopers when they're in a fight, Anchor Bastions when enemies are within anchored range and unanchor when the fight moves on, Barbed Volley / Pounce the nearest enemy heavy or caster, Surge Dash Lancers onto fleeing workers in raids, Quake Stomp when three or more enemies are within reach, heal with Mend / Field Repair after fights. Easy uses few or none.
- **Less idling:** once supply passes a difficulty-based threshold, or the army has been idle for 60-90 s, move out (attack or at least contain/harass); after a win, push on instead of returning home to idle.
- **Easy scouting:** send the scout earlier (as Normal does) but keep Easy's slower reaction, so it can find the enemy.
- **Base loss:** prefer rebuilding a base over going all-in when workers and 400 ore are available (the logic exists; check why it never fired: it may be failing to find a free, seen site).

## What to watch in round 2

Faction win rate in mirrors (target 45-55%), difficulty order (Hard > Normal > Easy at 75%+ each), idle-army share (under a third of the match), research levels reached, ability uses per match, and whether matches get more varied (more fights, fewer single deciding battles).

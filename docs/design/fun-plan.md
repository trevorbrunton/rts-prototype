# Making Shattered Meridian far more fun: a plan

Written 10 December 2026, from the game as it stands on the `claude/project-thread-9ajuqj` branch (PR 52: support units, chapter 4, Seam Surge saves, the fight log, the iPhone build). Trevor's ask was "10 times more fun and addictive". This plan reads that as three things a player feels, and builds them with fair, player-respecting design:

1. **Moment to moment:** every minute of a match has something to react to, and actions feel good.
2. **Progression:** the player can see themselves getting better and getting somewhere, in a match, a run and the campaign.
3. **Replay hooks:** there is always a good reason to start one more match, and the next one plays differently.

"Addictive" here never means manipulation. Section 7 lists what we won't build.

## 1. The short version

The game is **rich in systems and thin in felt play.** It already has doctrines, keystones, faction powers, commanders, support units, the Gauntlet, medal drills, weekly mutations, the home ship, crew bonds, Lantern Tides and an 8-mission campaign. Very little of it has met a human on the target device, and the self-play numbers say the core match is quiet and one-sided:

- The computer **sits still for long stretches**. In round 5, each side's army was idle for 200 to 340 seconds a match on average, and 180 of 720 sides were idle for more than half the match.
- **Matches rarely swing.** Comebacks were 0 to 12% and lead changes 0.1 to 0.6 a match in every pairing. Matches are "close" (82 to 98% in mirrors) only because both sides grow in step, then one wins.
- **Nothing happens for about 5 minutes.** The first attack lands at 279 to 361 s. On a phone, in a 10 to 15 minute session, that is a third of the session.
- **The best fun tools are switched off.** Seam Surge (the comeback node), the rival commanders, difficulty feel and the skill estimate all exist and are all opt-in or not wired to a menu.
- **Choices are deliberately small.** Every doctrine, keystone, ship and crew perk is 10% or less. That keeps balance safe, but a 10% edge is invisible to a player, so picking one doesn't feel like a decision.
- **The first mission has no fight.** Landfall teaches gathering and building by hand and ends on "train 3 Pickets". A new player's first 10 minutes contain no combat.
- **Feedback is thin.** No screen shake, no hit pause, no kill confirms. The alert stings "haven't been listened to and tuned yet" (README). The models are stand-ins.

So the biggest gains are not more systems. They are: **put a human in front of it, make the computer play like a person with a personality, make the existing big moments loud, and make choices matter.** Then deepen the two modes built for replay (the Gauntlet and the weekly mutation) and add one quick-match format sized for phones.

## 2. How we'll know: the fun scorecard

We can't measure "10 times more fun". We can measure the things that make it, before and after each step. Two layers:

### 2a. Self-play (cheap, every change)

From the existing `RTS aitest fun:` lines and the Fun proxies table (`tools/selfplay_report.py`), measured at Normal mirrors unless a row says otherwise. "Now" is round 5 (`full-round5-data.md`).

| Measure | Now (Normal mirror) | Target | Why it matters |
|---|---|---|---|
| Army comebacks | 25% | 35% or more | A match you're losing is still worth playing |
| Army lead changes per match | 0.6 | 1.2 or more | The fight swings back and forth |
| Comebacks (overall score) | 3% | 10% or more | Swings that change the economy, not just the armies |
| Idle army seconds per side | 210 (all Normal sides, every pairing; the report has no mirror-only figure) | under 90, measured over the same population | The opponent is doing something |
| First attack | 279 s | 150 to 200 s | Contact inside the first third of a phone session |
| Sides never attacking | 0 (Easy vs Normal: 51) | 0 in every pairing | No match where nothing happens |
| Length median | 616 s | 480 to 720 s for skirmish; 300 to 480 s for Quick match | Fits a phone session |
| Faction balance (faction win shares, mirror difficulty) | Compact 55%, Drift 52%, Seamkin 42% | every faction inside 45 to 55% | Fun must not cost fairness |

New proxies worth adding to `FunMeter.cs` (small): **fights per match** (from the `FightLog` lines PR 52 adds), **power and ability casts per minute** for both sides, and **time to first fight** (not just first attack).

### 2b. People (the real test)

Self-play says whether a match swings. Only people say whether it's fun (paper 22 in `docs/research/arxiv/README.md`: auto-balanced levels were not always rated better by people). The playtest log (`playtest.jsonl`, `tools/playtest_report.py`) already gives D1 and D7 return, campaign reach and quit points. Add:

| Measure | How | Target for testers |
|---|---|---|
| D1 / D7 return | already built | 40% / 20% or more |
| **One more rate** | a new match started within 2 minutes of a match ending | 50% or more |
| Matches per session | session start and end are logged; count matches between | 2 or more |
| First fight time in the first session | log the first combat event | under 3 minutes from first launch |
| Quit and abandon points | already built | no single objective holds over 20% of quits |
| **One-tap rating** | dev builds only, optional, after a match: "How was that? 1 to 5", skippable, never shown twice in a row | median 4 or more |

Each step below names the measures it should move. A step that doesn't move them gets cut or reworked, not kept for its own sake.

## 3. The plan, ranked

Impact is the expected lift to the scorecard and to what a player feels. Effort is S (a day or two), M (about a week), L (several weeks), XL (a season). Items are in the order I'd build them.

| # | Item | Impact | Effort | Mainly moves |
|---|---|---|---|---|
| 0 | First human playtest on the iPhone, with the scorecard | very high (it decides everything below) | S | all of 2b |
| 1 | A fight in the first five minutes of the game | very high | S | first fight time, D1 |
| 2 | An opponent that pushes: less idling, earlier pokes, light raids on Normal | very high | S-M | idle army, first attack, lead changes |
| 3 | Juice: hit feedback, power impact, kill confirms, tuned stings | high | M | one-tap rating, one more rate |
| 4 | Rival commanders on the menu, with habits shown and barks in play | high | M | one more rate, matches per session |
| 5 | Seam Surge as a skirmish switch, then on in Quick match | high | S | comebacks, lead changes |
| 6 | The match story: a lead graph, fight of the match and an MVP on the end screen | high | S-M | one more rate |
| 7 | Quick match: an 8 to 10 minute phone format | high | M | matches per session, D1 |
| 8 | Gauntlet with build-defining boons and synergies | very high for replay | M-L | D7, runs per week |
| 9 | Choices you can feel: bigger, rule-changing doctrines and keystones | medium-high | M | pick diversity, one-tap rating |
| 10 | Mission stars and challenges for every campaign mission | medium | S-M | campaign replays, D7 |
| 11 | Suggested difficulty from the skill estimate, said out loud | medium | S | upsets, quit points |
| 12 | 2v2 against the computer with a computer ally (from chapter 4's ally code) | medium-high | M | matches per session |
| 13 | Fill out chapters 2 and 3 (one shell mission each today) | medium | L | campaign reach |
| 14 | The next units per faction: long-range and a signature specialist | medium | L | pick diversity, D7 |
| 15 | Daily seeded Gauntlet and opt-in weekly leaderboards | medium | M-L | D7 |
| 16 | Chapters 5 to 8 | medium | XL | campaign reach |
| 17 | Co-op with a friend over the network | high, but costly | XL | D7, word of mouth |

### 0. First human playtest (S, do first)

The iPhone build is close. Before any change below lands, run one round with 5 to 8 testers on the current build: Landfall to Hold the Line first (so the first-fight time measures the campaign opening, in this round and the next), then one skirmish at Normal, one weekly mutation and one Gauntlet run. Collect `playtest.jsonl` and five minutes of conversation each ("when were you bored, when did you grin, what did you not understand"). After the set tasks, leave each tester 20 minutes of free play with no instructions, and count the one more rate only from that point on: each tester's choice after the last set match counts once (a new match within 2 minutes, or none), and each match ended during free play counts again, so a match started because the script said so isn't counted as a replay and a tester who stops still counts. A match that ends near the end of free play still gets its full 2 minutes before the session closes. Add the one-more-rate, one-tap rating and first-fight events to `PlaytestLog` first (small); the first-fight event records the time from first launch to the player's first combat, so item 1 has a baseline. The first-fight time is only comparable for first-time players, so both rounds use first-time testers, and anyone who has played before is reported separately. This is the baseline every later item is judged against, and it will probably reorder items 3 to 9.

### 1. A fight in the first five minutes (S)

Landfall has no enemy. Add a **cold open** before it: 60 to 90 seconds where the player has Commander Varga and a squad at Gate 7 at night, the Seamkin come out of the Seam, and the player wins a small scripted fight with one ability and one Barrage. Then cut to morning and Landfall as it is. It shows what the game becomes, and sets up chapter 1's clue (the Seamkin hit the gate, not the colony). Also add one small Seamkin probe late in Landfall (two units at the beacon after the Muster Yard is up) so the three Pickets get to fight. **Measure:** first fight time under 3 minutes in the first session; Landfall quit rate; D1.

### 2. An opponent that pushes (S-M)

The data says the computer idles and attacks late. All the knobs already exist in `AIProfile` and are searchable (`docs/ai/rivals.md`). For player-facing difficulties (not the balance baselines):

- Lower the first attack lock (`firstAttackTime`: 360 s Easy, 300 s Hard, 260 s Normal in `AIProfile.cs`) to about 150 to 180 s. `AIPlans.TryLaunch` refuses every launch before it, so no other knob can bring the first attack earlier.
- Lower the idle move-out to 45 to 60 s on Normal and Hard, and let Easy poke with 2 to 3 units at about 3:00, then retreat.
- Turn on small raids for Normal (`harass` with a later `harassTime` and a smaller `raidSize` than Hard). Raids are the most "something happened" moment in an RTS, and today Normal never raids.
- Turn on the strategy layer's Raid and Build-up stances where they reduce idling.
- Use the existing `homeGuardShare` so the AI can attack and still defend, instead of sitting home.

Run a 360-match round, check balance stays in the band, then tune against the fun targets. Today `tools/tune/metrics.py` scores the share of sides idle for more than half a match and doesn't look at first attack time, so either add average idle seconds and median first attack to it (small), or tune these by hand from the self-play report, one 360-match round per change. **Measure:** idle army under 90 s, first attack 150 to 200 s, sides never attacking at 0, army lead changes up.

### 3. Juice (M)

The cheapest way to make every minute feel better on a phone:

- **Hits and deaths:** a 2 to 3 frame flash on a hit unit, a short pop and debris on a death scaled by cost, a slightly bigger explosion for heavies and structures.
- **Faction powers:** Barrage, Scuttle Charge and Hush are the big moments, so they get a visible telegraph (already 1.5 s for Barrage), a small screen shake on impact, a 50 ms hit pause and a sound with weight. Cap shake in settings ("Screen shake: on / reduced / off").
- **Kill confirms:** "+6 Mandate", "+salvage" and "+Resonance" ticks float from the event, so each faction's earning is visible where it happens. This also teaches the faction.
- **Abilities:** every unit and support ability gets a distinct sound and a one-second ground marker.
- **Haptics on iPhone:** a light tap on a power landing, a unit finishing and a structure lost.
- **Listen to and tune the alert stings** (a known open item).

Keep every effect behind the Low graphics tier rules. **Measure:** one-tap rating and quotes in the playtest; stress-test frame times stay where they are.

### 4. Rival commanders on the menu (M)

`Rivals.cs` already gives the computer three readable personalities (The Unsung rushes, Chancellor Dane turtles, Captain Rhee raids). Players can't pick them. Add:

- A rival pick on the skirmish setup, shown as a card: portrait, one-line habit, one-line "how to beat them" (the table in `rivals.md` already has the text).
- **Barks:** short text lines (no voice yet) at moments the AI already logs as decisions: launching an attack, retreating, a mood swing to desperate or cocky (`moodSwing` is already logged for "taunts later"). Three to five lines per moment per rival.
- **Rival record:** wins and losses against each rival on this device, and a line on the end screen ("Dane 3, you 2").
- Save the rival in the save (listed as not done in `rivals.md`).

Learning and beating a named opponent's habit is the core of the replay loop in single-player RTS. **Measure:** one more rate after a rival match versus a classic match; matches per session.

### 5. Seam Surge as a switch (S)

The node meets its targets in Normal and Hard mirrors (run 3: holder wins 55 to 59%, comebacks up). Before it's on anywhere: one run without perturbations to check Compact doesn't sit at 61%. Then:

- Add a **Seam Surge: on / off** switch to skirmish setup (off by default), with a one-line explanation.
- Turn it **on by default in Quick match** (item 7), where its comeback effect matters most.
- Fix the Easy AI's move-out while the node is up (the open item in `seam-surge.md`) before Easy players see it.

**Measure:** the existing Seam Surge section of the report, plus army comebacks and lead changes with the switch on.

### 6. The match story on the end screen (S-M)

The game already records what makes a match memorable. Show it:

- **Lead graph:** the FunMeter lead, sampled every 10 s, as a line across the match, with markers for fights, powers and lost bases. Players love seeing "I was down to here and came back".
- **Fight of the match:** the biggest fight from `FightLog`, with both sides' power going in, who won and what was left ("Your 9 beat their 14 at the ridge, 4 left standing").
- **MVP:** the unit type that did the most damage for its cost, and the best-value power cast.
- Keep "Next up" (already built) right below, with one button.

**Measure:** one more rate; time spent on the end screen (log it).

### 7. Quick match (M)

A skirmish format built for a phone session: an 80 to 96 cell map from the existing generator (`MapVariation`), 18-a-side army, commanders and squads, Seam Surge on, the opening milestones and a slightly faster economy, and the decisive-moment offer at the end. Target length 5 to 8 minutes, first fight by 2:30. One button on the main menu, above Skirmish, using the last faction and a random rival. **Measure:** length median, matches per session, D1.

### 8. A deeper Gauntlet (M-L)

The Gauntlet is the mode most like the roguelites that people replay for hundreds of hours, but its boons are flat edges (10% more gathering, health or training speed). Roguelites are replayed for **builds**: boons that change rules and combine. The faction charter already allows Gauntlet boons to go further than main-game perks.

- **Rule-changing boons**, 4 to 6 per faction plus shared ones, for example: Pickets that Overclock on a kill; a Mooring that fires while adrift; Sounding Posts that pulse a short Hush when destroyed; Barrage hits twice at half damage; support units that also shield; the commander's mend splashes.
- **Synergy tags** (Fortress, Raider, Salvage, Field, Power) and a small bonus for holding two of a tag, shown on the boon card so players can plan a build.
- **Wider maps:** 8 steps, three lanes, an event node (a choice with a cost, for example "trade a boon for a heavier elite and a better reward"), and a shop node for salvage earned in the run.
- **Rival elites:** the final fight is one of the three rivals at a higher difficulty, with their barks.
- **Run history:** the last 10 runs with path, boons and where they ended. Unlock **Heat** levels (a harder elite, a mutator on every fight) after the first win, as an optional climb.

Boons stay inside the run, so nothing spills into balance of the main game. **Measure:** runs started per week per tester, share of runs that reach step 4, boon pick spread (no boon over 30%), D7.

### 9. Choices you can feel (M)

Keep the charter's "small, readable edges" rule for numbers, but let a pick change a **behaviour** a player can see, instead of a 10% stat:

- Doctrines become plays, not percentages. For example Dug In: the first turret builds in half the time. Outriders: start with a fast scout that reveals the enemy's base once. Steady Hands: the 8-worker milestone pays twice.
- Keystones keep their template slot (Fortress, Logistics, Arsenal, Mobility) but each gets a visible tell: Earthworks shows the longer range ring when placing a Redoubt, Relay Mast leaves speed trails.
- Ship and crew perks stay small (they stack across the campaign), but each says plainly what it did in the debrief ("Med bay: your starting units took 64 more damage").

Any change that moves a number past 10% gets a self-play balance round first, as the charter asks. **Measure:** pick spread (no doctrine or keystone under 15% or over 50% in the playtest), one-tap rating.

### 10. Mission stars and challenges (S-M)

Each campaign mission already has a bonus objective on some missions and a best time. Make it a consistent three-star set per mission: win, the bonus objective, and a par time. Add one **challenge** per mission after it's won (for example Hold the Line without a Redoubt, First Light on Hard, Cold Salvage with only Divers and Scrapjacks), each with a keepsake for the ship. **Measure:** missions replayed after their first win, D7.

### 11. Suggested difficulty, said out loud (S)

`SkillEstimate` exists and isn't wired in. Use it for a **suggestion**, never a hidden change: the setup screen shows "Recommended: Normal" with a short reason, and after two losses in a row on a mission, the debrief offers to try it a step easier. Then switch on `DifficultyFeel` for players after the T4 tuning round (`rivals.md`), so Easy is a person who makes mistakes, not a slower clock. No rubber-banding inside a match. **Measure:** quit points, the share of matches won in the 40 to 70% band per player.

### 12. 2v2 against the computer (M)

Chapter 4 already runs a computer ally on the player's team (`allyFaction`, `moreAIs`). Offer it in skirmish: you and a computer ally against two computer players, on a four-start map. An ally that attacks with you and calls for help ("Rhee: they're on my Mooring!") is a strong and cheap form of company. **Measure:** matches per session, one-tap rating.

### 13 to 17. The longer road

- **13. Chapters 2 and 3** have one shell mission each. Bring each to three missions, following the live-ops rule that each new unit is taught in one mission and used in the next. Use the support units here, since they have no teaching mission yet.
- **14. More units:** the long-range unit and the signature specialist per faction from `live-ops.md` section 6 (eight types a faction). New silhouettes and new counters are what keep a skirmish fresh after 20 matches.
- **15. Daily seeded Gauntlet and leaderboards:** one Gauntlet seed per day for everyone, with a local best and later the opt-in friends leaderboard already designed in `live-ops.md` section 4. Missing a day costs nothing.
- **16. Chapters 5 to 8** in monthly drops, per the drop pipeline.
- **17. Co-op with a friend:** the most effective long-term retention feature in the genre, and the most expensive (netcode, lockstep determinism, matchmaking or invites). The fixed-step deterministic self-play is a good start for lockstep. Decide after the 2v2 with a computer ally shows whether people want company.

## 4. Order of work

| When | What | Gate to go on |
|---|---|---|
| Week 1 | 0 (playtest baseline and events), 1 (cold open and Landfall probe), 5 (Surge switch, no-perturbation check) | Baseline recorded |
| Weeks 2 to 3 | 2 (AI pressure, a 360-match round and a tune), 3 (juice) | Idle army under 120 s, balance in band |
| Weeks 3 to 5 | 4 (rivals on the menu), 6 (match story), 7 (Quick match) | Second playtest: one more rate up from baseline |
| Weeks 5 to 9 | 8 (Gauntlet depth), 9 (feelable choices), 10 (stars), 11 (suggested difficulty) | D7 up from baseline |
| After | 12 to 17, ordered by the second and third playtests | |

Each step is a small PR with its own self-play round where it touches the match, following the existing rules: opt-in or off by default until a round says otherwise, no gameplay merge on a tuning night, independent review.

## 5. What each measure needs built

| Need | Where | Size |
|---|---|---|
| Fights per match, casts per minute, time to first fight | `SelfPlay/FunMeter.cs`, `tools/selfplay_report.py` | S |
| One more rate, end screen time, one-tap rating, time from first launch to the first fight | `PlaytestLog`, `tools/playtest_report.py` | S |
| Pick spread for doctrines, keystones and boons | playtest log events plus the report | S |
| Gauntlet run events (start, step reached, boons, end) | `GameManager.Gauntlet.cs`, `PlaytestLog` | S |

## 6. Decisions (approved by Trevor, 10 December 2026)

Trevor approved all five, as recommended:

1. **Gauntlet boons that change rules** (item 8): yes. The charter already lets Gauntlet boons go past 10%; this takes them from bigger numbers to new behaviours.
2. **Doctrines as behaviours instead of percentages** (item 9): yes, with a balance round for each.
3. **Seam Surge on by default in Quick match** (items 5 and 7): yes, after the no-perturbation run. It stays off by default in skirmish.
4. **Rival names and habits** (item 4): yes, as proposed in `docs/ai/rivals.md` (The Unsung, Chancellor Aurel Dane, Captain Rhee Aldana).
5. **A cold open before Landfall** (item 1): yes. It adds a short story scene before the chapter 1 briefing.

## 7. What we won't build

Fair design is part of the brief, and it fits what's already decided (everything is in the subscription; Lantern Tides cost nothing to miss):

- **No loot boxes, gacha or random paid rewards.** Every reward comes from playing and is shown before it's earned.
- **No energy or stamina timers,** and no waiting to play.
- **No streaks that punish missing a day.** Daily and weekly content can be missed with no loss, like the Lantern Tides.
- **No limited-time power.** Anything that affects play comes back or stays. Limited cosmetics, if ever, return on a schedule.
- **No hidden rubber-banding.** Difficulty help is offered and named (item 11); the Seam Surge rule is visible on the map and in setup.
- **No pay-to-win and no item sales,** per the subscription decision.
- **No push notifications that nag.** At most one opt-in notice for a new monthly drop.
- **No dark patterns at quit:** leaving is one tap, and the game never guilts the player for stopping.

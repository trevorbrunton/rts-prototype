# RTS Prototype

An original real-time strategy game in Unity 6 (6000.6). The game builds itself in code, so it needs no scene setup.

- **Phase 1** made it playable: two scenarios, two factions (three since story step 3b), economy, combat, fog of war and controls for desktop and phones.
- **Slice 2, "Look and sound"**, added free (CC0) low-poly models, particle effects, sound effects, music, and menus and HUD rebuilt in Unity UI.
- **Slice 3, "On your phone"** (in progress), makes it phone-ready: performance work, touch and layout polish for phone screens, graphics tiers, and phone player settings. The on-device build is still to come.

![Battle](docs/screenshots/3-battle.png)

## What's in it

- **Two scenarios**
  - **Skirmish: Ridgeline.** 1v1 against a computer opponent on a mirrored 120×120 map with a central ridge, six expansions and two contested rich bases. Win by destroying every enemy structure. Difficulty: Easy, Normal or Hard (see [Computer opponent](#computer-opponent)).
  - **Holdout: Last Light.** Defend a walled compound with three gates against 10 growing raider waves. Win by surviving them all.
- **Campaign: Season One** from the [story outline](docs/story/outline.md). Each chapter is played by one faction, with a briefing before each mission and a debrief after. The Campaign screen lists the chapters, who you play in each, and which missions are open.
  - **Chapter 1, "First Light"** (the Compact, Ashfall, Gate 7). Three missions that teach the game. Commander Ilse Varga and Gatewright Oren Mbeki relight Gate 7, and the Seamkin attack it, never the colony. The attackers are one switch, `CampaignDefs.ChapterOneAttacker` (`SeamkinId`, or `DriftId` to put back the Drift who stood in before the Seamkin existed); the briefings follow it.
    - **Landfall:** select, move, gather ore and flux, build a Bunkhouse and a Muster Yard, train Pickets. One objective at a time, each with a hint worded for mouse or touch.
    - **Hold the Line:** a control group, a Redoubt by the gate, a linked pair of Gate Anchors and a soldier sent through them, three attacks on the gate, then attack-move on their camp.
    - **First Light:** take the gate core and hold it while the lattice charges. The attackers' camp guards the core and raids it, but never attacks the colony. Bonus for relighting the gate within 16 minutes.
  - **Chapter 2, "Salt and Ledger"** (the Drift, the Graveyard Belt, Gate 12). One shell mission, **Cold Salvage:** Captain Rhee Aldana's Long Tally raids a Compact salvage camp. Cast off the Mooring and moor it by the wrecks (Moorings), strip 40 ore of salvage, then clear the camp. Pike Sorensen finds a sealed gate log: the failures started at the Spindle.
  - **Chapter 3, "Nine Silences"** (the Seamkin, the Seam beneath Gate 3). One shell mission, **Under Gate 3:** raise a Sounding Post near the gate core (resonance fields), phase a Purl (Phasing), then hold the core while the Cantor of Nine Silences sings the gate closed. Vey hears the song of Quiet Hour.
  - Chapters 4 to 8 are story only for now.

  Winning a mission unlocks the next, across chapters. Progress and best times are kept between sessions; progress from before chapters 2 and 3 loads as it was, with them locked until the mission before is won.
- **Army size (the phone army cap):** a menu choice, **Army: 18 a side** or **Army: full size**. At 18, each side may field and queue at most 18 combat units (workers don't count); the top bar shows ARMY n/18 and training is refused at the cap with a reason. The computer obeys the same cap and attacks once it is full. Scripted spawns, raid waves and mission reinforcements aren't limited. Phones start on 18, desktops on full size. Saved with the match; older saves load at full size. The rules are in `ArmyRules.cs`.
- **Trial and full game (entitlement gate, a stub for now):** the trial is chapter 1 of the campaign plus skirmish and holdout. Chapters 2 and on need the full game, and the Campaign screen marks them "Full game". There is one entitlement for everything (the subscription), with no item sales. No payment exists yet: the Campaign screen's **Trial: unlock full game (test stub, no payment)** button flips the stub, and the same button goes back to the trial. The state is kept in PlayerPrefs. Starting or loading a mission past the trial is refused with a reason. The rules are in `Entitlements.cs`. A store's receipt check replaces `StubEntitlements` later through `IEntitlementSource`. Automated checks use an in-memory full entitlement and never touch yours.
- **Pause and slow motion (orders allowed):** at every difficulty, P (or the Pause button under Menu) holds time without leaving the battlefield: look around, select, give orders and queue builds, then press P or Go and they start. Abilities used while time is held (instant or targeted) are checked at once and then wait, and pay their cost, until time resumes. A later order to the same unit replaces a held ability (Stop cancels one), and the game can't be saved while one is waiting. Keypad - and + work too. `-` and `=` (or the Speed button, which cycles) run the battle at 1/2 or 1/4 speed. The Esc pause menu still works on top and returns to the same speed. Every match starts at full speed. The rules are in `GameSpeed.cs`.
- **Worker automation:** your workers never stand around. One idle for 3 seconds goes back to mining near a working main base, spread over the crystals (two to a crystal before doubling up), with up to one in three on flux once you have a finished barracks (at most three to a vent). New workers from a structure without a rally point use the same choice. A worker you moved or stopped yourself waits 30 seconds instead, so a scout or a worker sent away from a raid isn't pulled straight back. Workers keep to their own base while it has a free crystal or vent. Hold keeps a worker where it is. It is off in Landfall, which teaches gathering by hand. The rules are in `WorkerAutomation.cs`.
- **Retry from a checkpoint:** in a campaign mission, finishing each primary objective takes a checkpoint, and in the holdout each new wave does ("Checkpoint: ..." on screen). After a defeat, **From checkpoint** (the debrief's first button, or the holdout's end screen) plays on from the last one instead of the start; **Retry mission** and **Play again** still start over. Checkpoints are kept in memory for the match you're in. The rules are in `Checkpoints.cs`.
- **Commanders and squads (18-a-side skirmish and holdout):** each side starts with its commander beside its main base: Commander Ilse Varga (the Compact), Captain Rhee Aldana (the Drift) or the Cantor of Nine Silences (the Seamkin). Commanders aren't trained, cost nothing and don't count toward the cap. Their ability (J) mends 120 health over 6 s on a friendly unit or structure. Your combat units follow your commander in rows behind it and fight whatever comes near, so moving the commander moves the army. New units join the squad unless their structure has a rally point. Giving a unit its own order (move, hold, an attack-move elsewhere, transit) takes it out of the squad, and **Follow** (U) brings it back. A fallen commander returns at the main base 45 s later. The computer's commander fights with its army. Campaign missions keep their own casts for now. The rules are in `Commanders.cs`.
- **Weekly mutations:** the main menu's middle button plays this week's mutation. Each is a 10 to 15 minute Last Light holdout at Normal with set factions and two mutators: Thin Air (30% less sight), Glass Hulls (30% less health on both sides), Rich Seams (workers bring back 50% more), Swarm Tide (waves 40% bigger) and Short Fuse (waves 20% sooner). The week is the ISO week in UTC, so everyone gets the same one at the same time, and five rotate. The end screen gives a score (a win beats any loss, then a faster win or a longer stand; kills only break ties) and keeps your best for the week on this device. Play again replays the mutation. Leaderboards are design only for now (see docs). The rotation is in `Mutations.cs`.
- **Generous first minutes (skirmish and holdout):** in your first 15 minutes, six milestones each pay a little ore once a match: your first supply structure (+30), first barracks (+50), first soldier (+25), eight workers (+40), first research finished (+50) and a second base (+100). Only structures you build count. A loaded save or checkpoint never pays a milestone again, and campaign missions and weekly mutations keep their own economies. Combat has no dice, so the odds you see are the odds you get.
- **Decisive moments (skirmish):** once the enemy has no main base and its army is a fifth of yours or less (and you have one) for 10 seconds, a card offers **Claim victory** (the match ends as a win) or **Final twist** (a relief column of four heavy and four light enemy units marches on your base from their structure farthest from it, and the match goes on as normal). The game never ends the match without asking, and the offer comes once. It is withdrawn if they rebuild a base or an army before you answer. The rules are in `OpeningAndEnding.cs`.
- **Horizon tray:** a strip under the objective panel always shows the next three things about to finish, soonest first, each with a progress bar: units in production, structures going up, research, the next raid wave, a fallen commander's return. The one about to land pulses gold. The rules are in `Horizon.cs`.
- **Next up after a match:** the debrief and the end screen name what comes next. After a win that's the next mission, after a defeat the same one again, and when everything open is won it's the weekly mutation. Under that they show progress on the chapter (missions won of its total) and on this week's mutation (your best, or not played yet). The rules are in `Campaign/NextUp.cs`.
- **Opening doctrine:** a new match opens on a pick of three cards, held until you choose. Steady Hands: workers bring back 10% more. Outriders: every unit sees 10% further. Dug In: structures have 10% more health. Each is right in some matches and wrong in others, and No doctrine skips it. It's offered in skirmish, holdout, campaign missions after Landfall, and weekly mutations. It's never offered on a load or a checkpoint retry, which keep the pick they were saved with, or in self-play. The rules are in `Doctrine.cs`.
- **Faction powers:** each faction earns a second currency its own way, shown on the power button beside Pause as have/next cost.
  - The Compact earn **Mandate** by defending: 6 for a kill near their own structures, 2 elsewhere. They spend it on **Barrage**, 70 damage within 4.5 after a 1.5 s warning.
  - The Drift earn **Plunder** from salvage: 1 per kill plus 60% of the salvage it brings. They spend it on **Scuttle Charge**, 45 damage and half speed for 5 s within 4.
  - The Seamkin earn **Resonance** from their fields: 0.5 a second per field structure standing. They spend it on **Hush**, which stuns enemy units within 4 for 3.5 s.
  - Press the button, then tap or click the target. A power costs 100, then half as much again each use in a match (150, 225), up to the cap of 300, so it's a choice, not a once-a-match button. The cap is 300.
  - The computer uses its power on the densest group of four or more enemy units it can see. Saved with the match.
  - The rules are in `FactionPowers.cs`.
- **Keystones (one choice at each tier):** at tier 2 (the barracks) and tier 3 (the heavy production structure), dedicate one of two faction keystones from that structure's card (K or I). Dedicating takes 30 or 40 seconds and is paid up front. The other keystone at that tier closes for the match. A structure lost while dedicating refunds the cost and reopens the tier (unlike research, because a keystone can't be stopped once started).
  - The Compact: Earthworks (Redoubts reach 1.5 further) or Freight Hoist (workers bring back 10% more), then Proving Ground (units' normal damage is 8% higher, bonus damage unchanged) or Relay Mast (units move 8% faster).
  - The Drift: Gun Deck or Haul Yard, then Ram Forge or Sail Loft, with the same four effects.
  - The Seamkin: Still Point or Spinning Hall, then Hollow Bell or Swift Thread, with the same four effects.
  - The computer picks by its own random numbers, so self-play samples both. The AI test's result line names each side's keystones.
  - Saved with the match. A keystone still being dedicated is refunded in the save. The rules are in `Keystones.cs`.
- **Medal drills:** the main menu's **Medal drills** button opens three short challenges on the skirmish map with the opponent switched off. Each is timed for gold, silver and bronze. The objective panel shows progress and the clock against the next medal. Your best medal is kept per drill and faction, and drills always run at full army size with fog on so times compare.
- **The Gauntlet:** the main menu's **Gauntlet** button opens a run of six short fights on a branching map: pick one of two nodes each step (skirmish, short holdout, or a rest), and the last is an elite fight. Some fights carry a twist (a weekly mutator, on both sides). Each win offers three boons; you hold three at most, and a fourth replaces one. Boons are small edges: 10% more gathering, health or training speed, 15% more sight, 150 more ore, or 3 extra soldiers. Fights use small armies and can't be saved; the run is saved between fights (`gauntlet.json`). One loss ends the run, and leaving a fight before it ends counts as a loss. Your best run is kept.
  - **Twelve Hands:** have 12 workers (gold 1:50, silver 2:20, bronze 3:00).
  - **First Squad:** have 6 soldiers (2:30, 3:00, 4:00).
  - **Clear the Camp:** destroy a camp of a barracks, two turrets and six soldiers with the squad you're given (1:30, 2:15, 3:30).
  - Past bronze the drill ends. Drills aren't saved, and Play again restarts the drill.
  - Opening milestones and the decisive-moment offer stay out of drills.
  - The rules are in `Drills.cs`.
- **Saving:** Save game on the pause screen, Continue saved game on the main menu. Works in every scenario and mission. One save slot.
- **Three factions from the [story outline](docs/story/outline.md)** (names and clash checks: [docs/story/names.md](docs/story/names.md))
  - **The Compact:** engineers and militia rebuilding the gate ring. Slow, sturdy and pricey, with more armour and tougher structures. Redoubts (turrets) reach 2 further. **Gate Anchors** (the signature): a player may build two (150 ore, 75 flux, needs a Muster Yard). Once both are finished they link: units sent into one (right-click or tap it, or Transit, N) walk to it, step in and come out of the other 2 seconds later, out of reach on the way. Each unit that steps in recharges that anchor for 1.5 s per supply (a Gantry 4.5 s), so an army crosses a few units at a time. Destroying either anchor breaks the link; a unit already on its way comes back out where it went in. Pressing Transit again does nothing to units already inside or on their way. The worker card's build menu has a second page for it (More, B).
  - **The Drift:** nomad fleets in scrap-built craft. Fast, cheap and fragile raiders whose structures go up quicker. Salvage: destroying an enemy unit or structure returns 10% of its cost as ore. Only units that were trained and structures that were built count; starting units, scripted spawns and raid waves cost nothing and give nothing. **Moorings** (the signature): the finished Mooring, the Drift main base, can cast off (L); no other Drift structure can. It frees its ground and becomes a slow hulk (drifting at 1.6) that floats straight over anything when right-clicked or tapped, like a unit. Adrift it trains nothing (its queue and research pause, nothing is lost), gives no supply, takes no cargo (workers carrying some wait for it) and its gun holds fire, but it can still be seen and shot. It only ever stops where ground troops can get under it: sent over rock or to the map edge, it stops at the nearest open ground joined to the rest of the map. Moor (M) picks open ground the same way as placing a structure; ground taken on the way is refused and the hulk stays adrift. Moored, it settles for 5 s (still no training, supply, cargo or fire), then picks up where it stopped.
  - **The Seamkin:** a quiet non-human species living inside the Seam, the folded space the gates pass through. They want gate travel stopped and play as territory control. **Resonance fields:** the Quietfold (radius 11) and each Sounding Post (radius 8) project a field once complete; Seamkin units inside one of their own fields deal 25% more damage and mend 1.5% of their health a second. Outside a field they get nothing, and their units are a little frailer than the others'. Carders mine like any worker (since balance round 5, Sounding Posts no longer turn debris into ore; the rule stays for missions and tuning files). **Phasing** (the Purl's ability, F): the Purl slips into the Seam for 2.5 seconds. While phased it can't be targeted, seen by enemies, hurt (shots already on their way, splash and stomps included), slowed or stunned, and it can't attack or take new orders (orders given meanwhile start when it comes out). It drifts at 1.5x speed, through rocks and structures, toward the chosen point (up to 9 away), then re-emerges there. If that point is blocked, or is a pocket walled in by rock or structures (including a structure placed there mid-phase), it comes out at the first open cell on the line back toward where it went in, so never more than 9 away. 14 s recharge. The computer phases hurt Purls out of fights toward home, and phases healthy ones onto ranged enemies 3 to 9 away.

  Each has a worker, a light ranged unit, a fast raider, a heavy unit, a main base, a supply structure, two production structures and a defensive turret.

  | | Worker | Light | Raider | Heavy | Main base | Supply | Barracks | Heavy production | Turret |
  | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
  | The Compact | Rigger | Picket | Rimrider | Gantry | Gatehouse | Bunkhouse | Muster Yard | Machine Works | Redoubt |
  | The Drift | Diver | Deckhand | Scrapjack | Rambarge | Mooring | Berth | Slipway | Wreckyard | Gun Mast |
  | The Seamkin | Carder | Thrum | Purl | Bourdon | Quietfold | Sounding Post (also a field) | Tenter | Belfry | Knell |

  In a skirmish or the holdout you pick your faction and the opponent's (any two, mirrors included). Each faction has its outline signature: Gate Anchors (the Compact), Moorings (the Drift) and Phasing (the Seamkin).
- **Abilities:** every unit type has one, with a recharge and sometimes a flux or health cost.

  | Unit | Ability | Key | What it does |
  | --- | --- | --- | --- |
  | Rigger | Field Repair | D | Restores 60 health to a friendly unit or structure. 25 flux, 20 s. |
  | Picket | Overclock | D | Fires twice as fast for 6 s. Costs 8 health, 18 s. |
  | Rimrider | Surge Dash | F | Bursts up to 7 toward a point. 12 s. |
  | Gantry | Brace | G | Toggle: can't move and stays on Hold (an order to chase something out of range is dropped), +3.5 range, shots splash 35% of their damage within 1.8. 1.2 s to deploy, 3 s. |
  | Diver | Patch Up | D | Welds 80 health back over 6 s on a friendly unit or structure. 25 flux, 18 s. |
  | Deckhand | Harpoon | D | One harpoon for 22 damage that halves the target's speed for 4 s. Range 7, 25 flux, 15 s. |
  | Scrapjack | Ram | F | Rams an enemy up to 6 away for 15 extra damage. 12 s. |
  | Rambarge | Hull Slam | G | 20 damage and a 1.5 s stun to enemies within 3.5. 50 flux, 20 s. One Rambarge slams per press. |

  Targeted abilities work like attack-move: press the button or key, then click or tap the target. A unit out of range walks in first.
- **Upgrades:** the Machine Works (Compact) and Wreckyard (Drift) research two levels of weapons (Z) and armour (X), one research at a time per structure, in a slot separate from the unit queue. Level 1 costs 100 ore and 100 flux (40 s), level 2 costs 175 and 175 (55 s). Weapons add 1 damage per level (3 for Gantries and Rambarges); armour adds 1 per level. They apply to all combat units, existing and new. V stops a research with a full refund. All the numbers are in `Defs.cs`.
- **Economy:** ore crystals and flux vents, worker trips, drop-off at the main base, supply cap (100 for now) and production queues of up to 5.
- **Combat:** armor, bonus damage against light or armored targets, attack-move, hold position, auto-targeting, nearby allies joining a fight, and turrets.
- **Map systems:** grid pathfinding (A* with path smoothing), unit crowding, fog of war, and a minimap with fog and camera frame.
- **Controls:**
  - Full mouse and keyboard scheme.
  - A touch scheme for phones: tap, long-press, drag to pan, pinch to zoom. Thumb-first extras: hold a finger still for 0.3 s and then drag to draw a selection box (no Box press needed; an empty one leaves the selection as it was), a long press acts when the finger lifts, and a row of type buttons along the bottom edge, above the selection panel, (one per combat unit type you have, with a count) selects every unit of that type, wherever it is; press twice to jump to them. They work with the mouse too. The rules are in `ThumbControls.cs`.
  - Control groups, an army button and an idle-worker button.
- **UI:** menu, top resource bar, selection panel, command card with costs and hotkeys, alerts, pause and end-of-match stats. It is built with Unity UI (uGUI), scales with the screen, stays inside phone safe areas, and keeps buttons at least about 44 pt when touch controls are on.
- **Look:** low-poly models with team colours. The Compact is clean machinery: rovers, astronauts, a speeder, a mech, hangars and turrets. The Drift fly scrap-built craft from the same Space Kit (a mining skiff, a racer, a speeder and a cargo hauler) and moor to a hangar, open frames, a round hangar, a barrel yard and a single-gun turret, all weathered to rust so they read apart from the Compact's white metal; their captain is still a stand-in (see [docs/story/names.md](docs/story/names.md)). The Seamkin borrow models from both, shaded pale lilac. Units have walk, idle and attack animations, turrets track their targets, and there are muzzle flashes, sparks, explosions, construction dust and mining sparkles. If a model is missing, the old shapes are used instead.
- **Sound:** weapons, impacts, explosions, mining and building, UI clicks, voice-free alert stings (under attack, structure complete, unit ready, wave incoming, not enough resources, victory and defeat), and menu and in-game music.

## Open and play

1. Install Unity Hub and Unity 6.6 (the project is on 6000.6.11f1), adding iOS and Android Build Support if you'll build for phones.
2. In Unity Hub choose **Add > Add project from disk** and pick this `RTSPrototype` folder. Open it with Unity 6.
3. The first time it opens, Unity may say it changed **Active Input Handling** to "Both". If so, close and reopen Unity.
4. Run **RTS > Set up project** from the menu bar. This creates `Assets/Game/Main.unity`, adds it to the build and includes the shaders phone builds need.
5. Open `Assets/Game/Main.unity` and press **Play**. Pick a scenario, faction and difficulty, then press Start.

**Monthly drops:** `Campaign/ContentDrops.cs` holds the drop manifest. Each drop is 2 to 3 missions or one commander, out at 00:00 UTC on the 1st of its month. A drop's missions are `MissionDef`s with a `drop` id, appended after everything released before them, and hidden until the date. `ContentDropTests` validates the manifest in CI: unique ids, dates, sizes, missions that exist with a briefing, debrief, defeat line and primary objective, and play order. The list is empty until the first drop. The process is in [docs/design/live-ops.md](docs/design/live-ops.md).

**Teaching in the game:** after a match's first 20 seconds, the first time something goes wrong, the game shows one plain-language tip, and each tip shows once ever. The moments are: running out of supply, an idle barracks while you have the ore, supply and army room, a full army at the cap, and the first unit lost (pause with P). Every defeat adds one tip to the end screen or debrief, naming the biggest problem: too few workers at your peak (fewer than 16, and only where workers can be trained), unspent ore, time spent out of supply, or else use the pause. The rules are in `Teaching.cs`.

**Playtest tracking (D1 and D7 return):** development builds append one JSON line per event to `playtest.jsonl` in the save folder. The events are session start and end, and match start, end and quit, with the mission, objective, difficulty, army size and time. Nothing is sent anywhere. Collect testers' files into a folder and run `tools/playtest_report.py FOLDER`. It reports D1 return (played again the next day), D7 return (played 6 to 8 days later), both on the tester's own calendar days. It also reports the furthest mission won (in campaign order) and where missions were quit, lost or abandoned (the app closed mid-match). Automated runs never write the log unless given `-rts-playtestlog FILE`.

**Live game plan:** [docs/design/live-ops.md](docs/design/live-ops.md) covers the subscription rules, weekly mutations, the monthly drop pipeline, opt-in leaderboards (design only), playtest D1 and D7 tracking, and growing each faction to 6 to 10 unit types.

**Between missions: the home ship, the Lamplighter.** After a campaign win, Continue goes home before the next briefing. The homecoming tally comes in a line at a time: salvage, then each item found (lamp glass, anchor bolts, signal coils, lattice shards, gate log pages), then one crew line. A defeat still brings something home, once per attempt (a checkpoint retry doesn't pay again): a little salvage and one item, listed on the debrief and added to the hold. Winning a mission again pays half the salvage and only its keepsake. A win whose progress couldn't be saved pays nothing until it is won again and saved. Salvage from kills stops counting after 70. The hold shows salvage, missions flown and every item kept. Everything is kept in `ship.json` beside the campaign progress. If that file can't be read, a copy is kept beside it and it is never written over that session, and the ship screen says so. The ship log is written after campaign progress, so a crash between the two can lose one tally, never progress. Timers count missions played, not hours, and nothing decays while you're away. The rules are in `Campaign/ShipLog.cs`. Each month has a Lantern Tide on the real calendar: Quiet Hour Vigil, Swap Meet, Chorus Night and Spindle Run take turns, so each comes back every four months and in the same month each year. The ring map names this month's tide, and a gift to its crew member earns one more bond point (Spindle Run: any crew member). The gift cap is unchanged, missions are unchanged, and nothing is lost by missing one. The rules are in `Campaign/LanternTides.cs`.

The ship screen also holds three more pieces. Their perks are all small and apply only to you in campaign missions (self-play never sees them). Each is 10% or less, except the hangar's one soldier, and a saved mission keeps the perks it started with:
- **Bays.** The Med bay (120 salvage) gives your starting units 8% more health. The Hangar (160) puts one extra soldier at your base when a mission starts.
- **Relight manifest for Gate 7.** It needs 2 lamp glass, 2 anchor bolts, 1 signal coil and 1 lattice shard, all found in chapter 1's missions. Handing them in relights the gate's relay, and workers bring back 5% more in campaign missions. The **Authority contract** buys the relay outright for 300 salvage but adds one **Seam Damage**, which the ship and the ring map keep showing.
- **The ring: chapter 1's sectors** (a one-chapter prototype of the sector map). Each mission is a sector you claim by winning it, with a lasting bonus: 10% more starting ore, then 5% further sight for starting units, then 10% more starting flux. The map shows which sectors are claimed, open or held by the enemy, and whether Gate 7 is lit. The ship's Continue reads "Attack: <sector>". The rules are in `Campaign/ShipRules.cs`.
- **Crew bonds (lite).** Three crew live aboard: Oren Mbeki (Gatewright), Pike Sorensen (salvager) and the Ledger (archivist).
  - Keepsakes come home from mission wins: an old photo, a tally stick, a music box, a Drift charm and a Seam bell.
  - Pick one in the Crew section and give it. Each crew member takes two gifts in any stretch of three missions flown. A loved keepsake counts 3, a liked one 2, anything else 1. Likes are learned by trying.
  - Three bond levels, each with a short scene. Level 2 gives a small perk in campaign missions: Mbeki 5% tougher structures, Pike 10% more homecoming salvage, the Ledger 5% more starting flux.
  - Level 3 marks the crew member's loyalty mission as earned. Those missions come with later chapters.
  - Bonds are platonic, with no romance. The rules are in `Campaign/Crew.cs`.

**Saves:** the campaign progress (`campaign.json`) and the save slot (`savegame.json`) are JSON files in Unity's `Application.persistentDataPath` (on a Mac, `~/Library/Application Support/<company>/<product>/`). The save stores players' resources and stats, every unit (type, owner, position, health, simple order), every structure (cell, health, construction progress, production queue, rally point), resource nodes, the explored map, raid waves and mission objectives. Units come back idle, moving, attack-moving, holding, gathering or building; a direct attack becomes an attack-move. Researched upgrade levels are saved. Research in progress isn't: its cost is refunded in the save. Ability recharges, a unit's time in the Seam (Phasing) and Brace state are saved. Structures adrift (Moorings) are saved where they hover, with where they are heading and the ground they will moor on; settling time, whether a structure has moored somewhere new (Cold Salvage's objective), Gate Anchor recharges, units inside a gate and units walking to one are saved too. A skirmish played with the Seam Surge node (an opt-in rule, see [docs/selfplay/seam-surge.md](docs/selfplay/seam-surge.md)) saves the node, its state and its rule numbers, with no format change: a save without it loads without it. Whether a unit or structure was paid for (trained, or started by a worker) is saved too, because only those give salvage. Missions, objectives and orders are stored by name, so an objective or order this build doesn't know is skipped (an unknown order loads as idle). The skirmish's computer opponent restarts its plan on top of its restored base. Saves carry a format version (currently 6: a campaign save records the factions its mission was built with, so a chapter 1 save rebuilds against the attackers it was saved with; 5 added Moorings and Gate Anchor state; 4 added the opponent's faction, per-unit phase and recharge state and the debris piles). Version 2 to 5 saves are migrated on load, in turn (a version 4 save loads with everything moored and nobody in a gate; a version 5 or older campaign save was the Compact against the Drift): a version 2 save's old unit and structure ids are mapped to the new ones, and a version 2 or 3 save gets the other of the first two factions as its opponent (`SaveMigration` in `SaveFormat.cs`). A save of any other version or a damaged file is refused with a message instead of being loaded. Files are written to a temporary file and swapped in, so a crash mid-save keeps the old save. If the progress file can't be read, it is copied to `campaign.bad.json` before fresh progress replaces it, and the Campaign screen says so. Winning a mission deletes a save of that mission; any other save stays.

**Difficulty in Holdout and the campaign:** raid waves are 65% size on Easy and 125% on Hard.

**Graphics:** the menu and pause screen have a Graphics setting: Auto, High or Low. Low turns off shadows, uses simpler meshes sooner and shows fewer particles. On phones it also renders the 3D view at 70% resolution, while the HUD stays at full resolution. Auto picks Low on phones with about 3 GB of memory or less.

**Fold-away HUD (touch):** Hide HUD (top right) folds the selection panel, command card and quick buttons into one slim bar: Army, Idle and Show HUD. Selecting something opens the controls until the selection is empty again. Pressing Hide HUD during that keeps them closed for that selection. The choice is remembered between sessions.

**Performance readout:** F8 shows FPS and frame times. In development builds and the editor, F9 drops a 100-a-side battle near the middle of the map.

**Audio settings:** Master, Music and Effects volume sliders are on the main menu and the pause screen. They are saved between sessions.

To try the phone controls on your Mac, turn **Touch controls** on in the menu. The mouse then behaves like a finger, and the scroll wheel stands in for pinch.

## Computer opponent

The skirmish AI (`AIController.cs`, with its rules in `AI/`) plays any faction from either slot, so two of them can play each other.

- **Scouts** early with a worker, then checks base sites now and then with the cheapest of its fastest units. A scout killed on the way counts as a failed look for two minutes, so the army goes on what it knows rather than feed the enemy another lone scout. It knows only what its own units and structures have seen: structures stay in its memory until it sees them gone, units fade after two minutes. Normal and Hard won't attack on stale news: they send a unit to look at the enemy base first.
- **Adapts:** picks units against the army it has seen. Against armour it builds more heavy units and a second foundry; against light units its raider gets the nod.
- **Expands** when its workers are saturated and nothing hostile is near the site, and spreads miners across its bases.
- **Defends** any structure under attack, calling the attack force home if the base can't hold.
- **Attacks** when it has enough units and a clear edge over the enemy army it knows about, and **retreats** to regroup when the fight in front of it turns (local strength compared with what it sees).
- **Raids** enemy miners with fast units (Hard).
- **Moves out** instead of idling: an army idle at home for 60-90 s (by difficulty) or big enough attacks anyway unless hopelessly outmatched, and Normal and Hard counter-attack right after beating off an attack.
- **Researches** weapons 1, armour 1, then the level 2s when the bank covers the cost plus a reserve. Hard builds its research structure early and puts research first; Easy researches level 1s only, late.
- **Uses abilities:** Overclock in a fight, Brace while holding ground, Harpoon and Ram on the best (Hard) or nearest target, Surge Dash to close on prey, Hull Slam into crowds, Patch Up and Field Repair after fights. Hard decides every second, Normal often, Easy rarely.
- **Rebuilds:** keeps a new main base's price in the bank while its only base is overrun, and sends a worker away to start one elsewhere.

| | Easy | Normal | Hard |
| --- | --- | --- | --- |
| Thinks every | 2.5 s | 1.2 s | 0.5 s |
| Workers, bases | 14, 1 (2nd late) | 30, 2 | 44, 3 |
| First attack | 6 min | 4:20 | 5 min, and bigger |
| Retreats when below | 40% of the enemy's local strength | 70% | 80% |
| Counter-picks units | no | yes | yes, more consistently |
| Raids, focus fire, pulls back hurt units | no | no | yes |
| Mining rate | 80% | 100% | 100% |

Hard gets no resource or vision bonus; it wins on build order, macro (more bases, workers trained ahead of a new base) and micro. In the Holdout scenario Hard plays like Normal.

Every player's units see by the same rules: a computer player's units only target what its own side can see (each player has its own vision map, built with the same circles as the fog of war).

## Controls

| Action | Mouse and keyboard | Touch |
| --- | --- | --- |
| Select | Left-click, drag a box, Shift to add | Tap, or Box button then drag |
| All of a type on screen | Double-click or Ctrl-click | Double-tap or long-press a unit |
| Move, attack, gather, build, rally | Right-click | Tap with units selected |
| Attack-move | A then left-click | Long-press the ground, or Attack button then tap |
| Stop / Hold | S / H | Command card |
| Unit ability | D (light units and workers), F (raiders), G (heavies), then click a target if it needs one | Command card, then tap a target |
| Research weapons / armour / stop | Z / X / V on the Machine Works or Wreckyard | Command card |
| Build or train | Q W E R T (shown on buttons); Y for the Gate Anchor, on the second page (More, B) | Command card |
| Cast off / moor (the Drift's Mooring) | L / M, then click open ground; right-click moves a hulk | Command card, then tap; tap the ground to move it |
| Transit (Gate Anchors) | N, or right-click a linked anchor | Command card, or tap a linked anchor |
| Control groups | Ctrl+1–5 set, 1–5 select, twice to jump | Set then a number; a number to select |
| Army / idle worker | F2 / F1 | Army / Idle buttons |
| Camera | Arrows, screen edge, middle-drag, wheel | Drag, pinch; tap the minimap |
| Jump to alert / home | Space / Backspace | Base button |
| Pause | Esc | Menu button |

## Code map (`Assets/Game/Scripts`)

| File | What it does |
| --- | --- |
| `GameManager.cs` | Boots the game in any scene, starts scenarios, checks win and loss |
| `Defs.cs` | Unit, building and faction data. **Balance lives here.** |
| `Scenarios.cs` | Builds the two maps, bases and starting forces |
| `World.cs` | Lists of everything in a match, queries, supply, unit crowding |
| `MapGrid.cs` | Walkable grid, A* pathfinding, path smoothing |
| `Unit.cs` | Orders, movement, combat, gathering, building |
| `UnitAbilities.cs` | Unit abilities, stun, slow, dash and pounce |
| `Abilities.cs` | Pure ability and research rules, and group ability orders |
| `BuildingResearch.cs` | The research slot on the Machine Works and Wreckyard |
| `Building.cs` | Construction, production queues, rally points, turrets |
| `Building.Mooring.cs` | Moorings: casting off, drifting, mooring and settling (the Drift) |
| `Building.Gate.cs`, `Unit.Gate.cs` | Gate Anchors: the link, the recharge and units travelling through (the Compact) |
| `ResourceNode.cs` | Ore crystals and flux vents |
| `AIController.cs` | Computer opponent for the skirmish |
| `Campaign/CampaignDefs.cs` | Chapters, mission briefings, factions, objectives and hints; the chapter 1 attacker switch |
| `Campaign/Objectives.cs` | Objective state machine (one primary at a time, timed bonuses) |
| `Campaign/CampaignProgress.cs` | Unlocks, best times and bonuses |
| `Campaign/SaveFormat.cs` | Versioned save format, fog encoding and the save files |
| `Campaign/MatchSnapshot.cs` | Captures the running match into a save and restores it |
| `Campaign/MissionDirector.cs` | Runs a mission: objective conditions, the gate core charge, victory and defeat |
| `Campaign/Scenarios.Missions.cs` | The mission maps and the gate prop |
| `UI/HUD.Campaign.cs` | Campaign select, briefing, debrief, mission hint, Save and Continue |
| `AI/` | The AI's testable rules: difficulty profiles, strength and counter-picking, retreat, expansion, micro, enemy memory, army plans |
| `WaveDirector.cs` | Raider waves for the holdout and the campaign |
| `InputController.cs` | Mouse, keyboard and touch input, selection and orders |
| `CommandCard.cs` | Which buttons the current selection offers |
| `UI/HUD.cs` | All on-screen UI (uGUI built in code), minimap and health bars |
| `UI/UIKit.cs` | Panels, buttons, sliders and the safe-area fitter used by the HUD |
| `UI/Portraits.cs` | Unit and structure icons rendered from the models |
| `Art.cs` | Loads models from Resources, fits them to footprints, applies team colour |
| `ModelMotion.cs` | Walk bob, recoil, turret heads, idle/walk/attack clips |
| `Fx.cs` | Pooled particle effects |
| `Audio.cs` | Sound effects, alert stings, music and volume settings |
| `DevHooks.cs` | Command-line hooks for automated smoke tests and screenshots |
| `SelfPlay/` | Self-play perturbations (`MatchVariation`, `MapVariation`, opponent noise, build orders, personality, stat jitter, events) and run-time tuning overrides (`TuningOverrides`) |
| `PerfMonitor.cs` | F8 frame-time readout and the stress-test recorder |
| `QualityTier.cs` | High and Low graphics tiers, Auto detection on phones |
| `FogOfWar.cs` | Fog of war for the player |
| `CameraRig.cs` | Pan, zoom and jump camera |
| `Visuals.cs` | Fallback shapes, materials, tracers and markers |
| `Editor/EditorSetup.cs` | One-click project setup |
| `Editor/ThirdPartyImport.cs` | Import rules for the CC0 models |
| `Editor/BuildTools.cs`, `Editor/ArtReport.cs` | Batch-mode builds (macOS, Linux) and a report of every model |

## Art and sound credits

All third-party art, sound, music and fonts are CC0, from Kenney, Quaternius and OpenGameArt (yd). [`Assets/ThirdParty/CREDITS.md`](Assets/ThirdParty/CREDITS.md) lists each pack, its author, source and licence.

## Screenshots

| Menu | Early skirmish |
| --- | --- |
| ![Menu](docs/screenshots/1-menu.png) | ![Skirmish](docs/screenshots/2-skirmish-early.png) |
| **Battle** | **Holdout (the Drift)** |
| ![Battle](docs/screenshots/3-battle.png) | ![Holdout](docs/screenshots/4-holdout.png) |
| **Campaign** | **Briefing** |
| ![Campaign](docs/screenshots/7-campaign.png) | ![Briefing](docs/screenshots/8-briefing.png) |
| **Mission hint** | **Debrief** |
| ![Mission hint](docs/screenshots/9-mission-hint.png) | ![Debrief](docs/screenshots/10-debrief.png) |

## Automated checks

`DevHooks` lets a built player run without anyone at the keyboard:

- `-rts-start skirmish|holdout` starts a match and stages a small battle.
- `-rts-fast N` speeds up the game.
- `-rts-quit-after S` logs match stats and quits after S seconds.
- `-rts-shots DIR` saves the screenshots above.
- `-rts-stress N` is a big-battle benchmark: N units per side fight in the open with the frame rate uncapped. It records 12 seconds and logs frame times and engine counters. The capture is taken mid-recording, so it adds one long frame.
- `-rts-quality high|low` forces a graphics tier.
- `-rts-start missionN` starts campaign mission N (1 to 5, in play order).
- `-rts-campaigntest` plays each mission to victory by script and checks the unlocks, each mission's factions and objectives, defeat in the chapter 2 and 3 shells, and the progress file. It logs `RTS campaign test: PASS` or FAIL lines.
- `-rts-savetest` saves, clears, loads and compares a skirmish, the holdout and four missions (one from each new chapter) (counts, game time, resources, queues, waves, objectives, explored map, and each unit, structure and node by type, owner, position and health), then loads a version 5 Hold the Line save played against the Drift without the Gate Anchor objectives, and checks that a save of another version and a damaged save are refused. It logs `RTS save test: PASS` or FAIL lines.
- `-rts-campaignshots DIR` saves screenshots of the campaign screens.

The campaign hooks use a temporary save folder, never your own saves. `tools/verify.sh` runs both checks, a smoke test of mission 3, and the EditMode tests (`Assets/Game/Tests/EditMode`).

- `-rts-aitest SECONDS` plays AI-vs-AI skirmishes with no one at the keyboard, up to SECONDS of game time each, and logs one `RTS aitest result:` line per match (winner, time, and per side supply, workers, bases, attacks, retreats, expansions, raids, scouting, idle-army and supply-blocked seconds, rebuilds, research levels, move-outs, pushes and ability uses by kind). Options: `-rts-ai-p0` and `-rts-ai-p1` set each slot's difficulty (`easy|normal|hard`), `-rts-faction 0|1|2` and `-rts-faction1 0|1|2` pick slot 0's and slot 1's factions (0 Compact, 1 Drift, 2 Seamkin; slot 1 defaults to the Drift against the Compact, else the Compact), `-rts-seed N`, `-rts-matches N` (seed+i, sides swap every other match), `-rts-step S` (game seconds per frame, default 1/30), `-rts-trace S` (a short state line every S game seconds) and `-rts-mirror-starts` (slot 0 starts in the far corner and slot 1 in the near one; factions and slots stay put, to tell a map bias from a slot bias; `MIRROR_STARTS=1 tools/selfplay.sh ...` passes it). For example: `-rts-aitest 1500 -rts-ai-p0 hard -rts-ai-p1 normal -rts-matches 4`. Matches are repeatable: the game runs on a fixed step as fast as the machine allows (about 40x on this Mac), gameplay randomness comes from the seed, and the same seed gives the same result line whether it runs alone or in a sequence. Development builds only.
  - `-rts-perturb off|eval|train|LIST` randomises each match from its seed (extra mirrored rocks, swapped corners, starting and site ore, human-like slips, an opening from a pool, personality dials, ±5% stat jitter, mid-match events); `-rts-events KIND@S,...` forces events as mutators; `-rts-personality0|1 A,R,P` sets a side's aggression, risk and patience; `-rts-tuning FILE` applies balance and AI overrides for the run; `-rts-tuning-catalog FILE` writes every tunable key. With perturbations off a match is the same as before. The LLM tuning loop (`tools/tune.sh`) is built on these: see [docs/selfplay/tuning/README.md](docs/selfplay/tuning/README.md).
  - `-rts-rival0|1 ID` plays a rival commander in that slot (`unsung` rusher, `dane` fortress, `rhee` raider; `classic` is the default AI); `RIVAL0=... RIVAL1=... tools/selfplay.sh ...` passes them. Each match also logs an `RTS aitest fun:` line (lead changes, close match, comeback, first loss) that the report turns into a Fun proxies section: see [docs/ai/rivals.md](docs/ai/rivals.md).
- `-rts-touch on` turns on touch controls.
- `-rts-abilitytest` uses every unit ability and researches both upgrade lines for every faction at 10x speed (a Compact-Drift skirmish, then a Seamkin-Compact one) (or `-rts-fast N`), with the computer opponent switched off. It logs `RTS ability test: passed; ...` or an error for each failed check, then quits. `tools/verify.sh` runs it.
- `-rts-dpi N` and `-rts-safe L,R,T,B` preview a phone's UI scale and notch insets in a desktop window.

### Phone previews (desktop window, touch on, phone DPI and safe area emulated)

| iPhone 15 (notch insets) | iPhone SE (small screen) |
| --- | --- |
| ![iPhone 15](docs/screenshots/phone-iphone15-skirmish.png) | ![iPhone SE](docs/screenshots/phone-iphoneSE-battle.png) |
| **Pixel 8 menu (scrolls on short screens)** | **300-unit stress test, Low tier** |
| ![Pixel 8](docs/screenshots/phone-pixel8-menu.png) | ![Stress](docs/screenshots/phone-stress-300-units.png) |
| **Folded HUD, iPhone SE** | **Folded HUD, Pixel 8** |
| ![Folded SE](docs/screenshots/phone-iphoneSE-folded.png) | ![Folded Pixel](docs/screenshots/phone-pixel8-folded.png) |

### Big-battle numbers (150 a side, this Mac: M5 Pro, 1920x1080, uncapped)

| | Avg frame | 99th percentile | Triangles drawn | Crowding cost |
| --- | --- | --- | --- | --- |
| Before slice 3 | 4.00 ms | 7.17 ms | 5.39 M | 1.81 ms |
| After, High | 2.97 ms | 4.40 ms | 2.69 M | 0.38 ms |
| After, Low | 2.35 ms | 3.70 ms | 0.56 M | 0.39 ms |

A phone CPU is several times slower than this Mac, so these numbers show the relative gain, not phone frame rates. On desktop, Low doesn't include the 70% render scale, which only applies on phones.

Build a development player with `-executeMethod RTS.EditorTools.BuildTools.BuildMac -rts-out <path>`.

## Linux build

The game builds for Linux (x86_64, Mono). It has no platform-specific code, so the Linux player plays the same as the Mac one; saves go to `~/.config/unity3d/<company>/<product>/`.

- **On your Mac or a Linux machine:** add **Linux Build Support (Mono)** to Unity 6000.6.11f1 in Unity Hub (Installs > ⋯ > Add modules), close the project in Unity, then run `tools/build-linux.sh`. It writes the player to `Builds/Linux/` and packs `Builds/ShatteredMeridian-linux-x86_64.tar.gz`. `tools/build-linux.sh --dev` makes a development player, which the `-rts-*` test flags need. Set `UNITY` if the editor isn't in the usual Hub location.
- **On GitHub:** the **CI** workflow (`.github/workflows/ci.yml`, GameCI) runs the EditMode tests on every pull request and push to `main`, then builds the same player and attaches the `.tar.gz` to the run. Start it by hand from Actions > CI > Run workflow, or push a `v*` tag. It needs the repository secrets `UNITY_LICENSE` (the contents of a Unity `.ulf` license file), `UNITY_EMAIL` and `UNITY_PASSWORD`; [GameCI's activation guide](https://game.ci/docs/github/activation) shows how to get the license file.
- **Playing it:** `tar -xzf ShatteredMeridian-linux-x86_64.tar.gz && ./Linux/ShatteredMeridian.x86_64`. Needs a 64-bit distro with Vulkan or OpenGL 3.2+ drivers. Keep the `ShatteredMeridian_Data` folder next to the executable.
- In batch mode: `-buildTarget Linux64 -executeMethod RTS.EditorTools.BuildTools.BuildLinux [-rts-out <path>] [-rts-dev]`.
- **The full check on Linux:** `tools/verify.sh` runs on Linux as well as macOS. There it builds a development Linux player into `Builds/verify/Linux/` and runs the same smoke, phone-layout, stress, campaign and save checks. The windowed runs need a display; on a machine without one, install `xvfb` and the script uses `xvfb-run` by itself.

## iPhone build

The first phone build targets the iPhone. It needs the Mac: Xcode, and **iOS Build Support** added to Unity 6000.6.11f1 in Unity Hub (Installs > ⋯ > Add modules).

- **Xcode project only:** close the project in Unity and run `tools/build-ios.sh`. It writes `Builds/iOS/Unity-iPhone.xcodeproj`; open it in Xcode, pick your team under Signing & Capabilities, choose your iPhone and press Run.
- **Build and install from the terminal:** `TEAM=<team id> DEVICE=<phone id> tools/build-ios.sh --dev`. The team id is in Xcode > Settings > Accounts; the phone id is its UDID, shown in Xcode > Window > Devices and Simulators or by `xcrun xctrace list devices` once the phone is plugged in, unlocked, trusted and in Developer Mode (Settings > Privacy & Security). A free Apple account works for your own phone, but the app expires after 7 days and the placeholder bundle id (`EditorSetup.cs`) may need to be made unique first.
- **What to check on the phone:** one skirmish to the end, one campaign mission, save and load mid-match, the rotation lock, going to the home screen and back, then frame time in a big fight on the Low and Auto tiers, battery over 20 minutes and heat.
- In batch mode: `-buildTarget iOS -executeMethod RTS.EditorTools.BuildTools.BuildIOS [-rts-out <dir>] [-rts-dev] [-rts-team <team id>]`.

## Known limits

- The models are stand-ins from free packs, not final art. The Compact's Picket and Gantry are cartoon animal pilots, and most Drift units and structures are organic stand-ins left over from the Thornwild.
- The alert stings were picked by name and haven't been listened to and tuned yet.
- Unit models are 5,000 to 8,500 triangles at full detail. Unity's Mesh LOD (generated on import) draws simpler versions when units are small on screen.
- Phone UI has only been checked in desktop windows that emulate phone sizes, DPI and notches. It hasn't run on a real device yet.
- Faction balance in AI-vs-AI mirror-difficulty matches, after balance round 5 ([docs/selfplay/round-5.md](docs/selfplay/round-5.md), 360 matches): Compact 48%, Drift 50%, Seamkin 52%. At 40 matches a row every faction is within noise of 50% at each difficulty on those fixed seeds; with randomised matches (`PERTURB=eval`) the Compact won 62% ([docs/selfplay/seam-surge.md](docs/selfplay/seam-surge.md), the "Off" column). The one to watch is the Normal Seamkin at 42%. The round 5 balance search ([docs/selfplay/tuning/balance-round5.md](docs/selfplay/tuning/balance-round5.md)) kept these values. On its fresh-seed check every cell's interval overlapped the 40-60% band, and only Drift vs Seamkin on Normal (67.5% to the Drift) had a measured rate outside it. The far start corner (slot 1) on Ridgeline won 56% of decided mirror-difficulty matches in round 5, after 49% in round 4 and about 57% in rounds 2 and 3.
- One special ability per unit type.
- No accounts, cloud saves or subscriptions yet; one local save slot.

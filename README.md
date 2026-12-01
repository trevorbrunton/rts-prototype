# RTS Prototype

An original real-time strategy game in Unity 6 (6000.6). The game builds itself in code, so it needs no scene setup.

- **Phase 1** made it playable: two scenarios, two factions, economy, combat, fog of war and controls for desktop and phones.
- **Slice 2, "Look and sound"**, added free (CC0) low-poly models, particle effects, sound effects, music, and menus and HUD rebuilt in Unity UI.
- **Slice 3, "On your phone"** (in progress), makes it phone-ready: performance work, touch and layout polish for phone screens, graphics tiers, and phone player settings. The on-device build is still to come.

![Battle](docs/screenshots/3-battle.png)

## What's in it

- **Two scenarios**
  - **Skirmish: Ridgeline.** 1v1 against a computer opponent on a mirrored 120×120 map with a central ridge, six expansions and two contested rich bases. Win by destroying every enemy structure. Difficulty: Easy, Normal or Hard (see [Computer opponent](#computer-opponent)).
  - **Holdout: Last Light.** Defend a walled compound with three gates against 10 growing raider waves. Win by surviving them all.
- **Two placeholder factions**
  - **Directorate:** tough machines. Turrets reach 2 further.
  - **Thornwild:** a living swarm. Units and structures regenerate when out of combat.

  Each has a worker, a light ranged unit, a fast raider, a heavy unit, a main base, a supply structure, two production structures and a defensive turret.
- **Economy:** ore crystals and flux vents, worker trips, drop-off at the main base, supply cap (100 for now) and production queues of up to 5.
- **Combat:** armor, bonus damage against light or armored targets, attack-move, hold position, auto-targeting, nearby allies joining a fight, and turrets.
- **Map systems:** grid pathfinding (A* with path smoothing), unit crowding, fog of war, and a minimap with fog and camera frame.
- **Controls:**
  - Full mouse and keyboard scheme.
  - A touch scheme for phones: tap, long-press, drag to pan, pinch to zoom.
  - Control groups, an army button and an idle-worker button.
- **UI:** menu, top resource bar, selection panel, command card with costs and hotkeys, alerts, pause and end-of-match stats. It is built with Unity UI (uGUI), scales with the screen, stays inside phone safe areas, and keeps buttons at least about 44 pt when touch controls are on.
- **Look:** low-poly models with team colours. The Directorate is mechanical: rovers, astronauts, a mech, hangars and turrets. The Thornwild is organic: blobs, a cactus creature, a dino, mushrooms, stumps and a cactus spire. Units have walk, idle and attack animations, turrets track their targets, and there are muzzle flashes, sparks, explosions, construction dust and mining sparkles. If a model is missing, the old shapes are used instead.
- **Sound:** weapons, impacts, explosions, mining and building, UI clicks, voice-free alert stings (under attack, structure complete, unit ready, wave incoming, not enough resources, victory and defeat), and menu and in-game music.

## Open and play

1. Install Unity Hub and Unity 6.6 (the project is on 6000.6.11f1), adding iOS and Android Build Support if you'll build for phones.
2. In Unity Hub choose **Add > Add project from disk** and pick this `RTSPrototype` folder. Open it with Unity 6.
3. The first time it opens, Unity may say it changed **Active Input Handling** to "Both". If so, close and reopen Unity.
4. Run **RTS > Set up project** from the menu bar. This creates `Assets/Game/Main.unity`, adds it to the build and includes the shaders phone builds need.
5. Open `Assets/Game/Main.unity` and press **Play**. Pick a scenario, faction and difficulty, then press Start.

**Graphics:** the menu and pause screen have a Graphics setting: Auto, High or Low. Low turns off shadows, uses simpler meshes sooner, shows fewer particles and, on phones, renders at 70% resolution. Auto picks Low on phones with under about 4 GB of memory.

**Fold-away HUD (touch):** Hide HUD (top right) folds the selection panel, command card and quick buttons into one slim bar: Army, Idle and Show HUD. Selecting something opens the controls until the selection is empty again. Pressing Hide HUD during that keeps them closed for that selection. The choice is remembered between sessions.

**Performance readout:** F8 shows FPS and frame times. In development builds and the editor, F9 drops a 100-a-side battle near the middle of the map.

**Audio settings:** Master, Music and Effects volume sliders are on the main menu and the pause screen. They are saved between sessions.

To try the phone controls on your Mac, turn **Touch controls** on in the menu. The mouse then behaves like a finger, and the scroll wheel stands in for pinch.

## Computer opponent

The skirmish AI (`AIController.cs`, with its rules in `AI/`) plays either faction from either slot, so two of them can play each other.

- **Scouts** early with a worker, then checks base sites now and then with a cheap unit. It knows only what its own units and structures have seen: structures stay in its memory until it sees them gone, units fade after two minutes. Normal and Hard won't attack on stale news: they send a unit to look at the enemy base first.
- **Adapts:** picks units against the army it has seen. Against armour it builds more heavy units and a second foundry; against light units its raider gets the nod.
- **Expands** when its workers are saturated and nothing hostile is near the site, and spreads miners across its bases.
- **Defends** any structure under attack, calling the attack force home if the base can't hold.
- **Attacks** when it has enough units and a clear edge over the enemy army it knows about, and **retreats** to regroup when the fight in front of it turns (local strength compared with what it sees).
- **Raids** enemy miners with fast units (Hard).

| | Easy | Normal | Hard |
| --- | --- | --- | --- |
| Thinks every | 2.5 s | 1.2 s | 0.5 s |
| Workers, bases | 14, 1 (2nd late) | 30, 2 | 44, 3 |
| First attack | 7 min | 5 min | 6 min, and bigger |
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
| Build or train | Q W E R T (shown on buttons) | Command card |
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
| `Building.cs` | Construction, production queues, rally points, turrets |
| `ResourceNode.cs` | Ore crystals and flux vents |
| `AIController.cs` | Computer opponent for the skirmish |
| `AI/` | The AI's testable rules: difficulty profiles, strength and counter-picking, retreat, expansion, micro, enemy memory |
| `WaveDirector.cs` | Raider waves for the holdout |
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
| `PerfMonitor.cs` | F8 frame-time readout and the stress-test recorder |
| `QualityTier.cs` | High and Low graphics tiers, Auto detection on phones |
| `FogOfWar.cs` | Fog of war for the player |
| `CameraRig.cs` | Pan, zoom and jump camera |
| `Visuals.cs` | Fallback shapes, materials, tracers and markers |
| `Editor/EditorSetup.cs` | One-click project setup |
| `Editor/ThirdPartyImport.cs` | Import rules for the CC0 models |
| `Editor/BuildTools.cs`, `Editor/ArtReport.cs` | Batch-mode build and a report of every model |

## Art and sound credits

All third-party art, sound, music and fonts are CC0, from Kenney, Quaternius and OpenGameArt (yd). [`Assets/ThirdParty/CREDITS.md`](Assets/ThirdParty/CREDITS.md) lists each pack, its author, source and licence.

## Screenshots

| Menu | Early skirmish |
| --- | --- |
| ![Menu](docs/screenshots/1-menu.png) | ![Skirmish](docs/screenshots/2-skirmish-early.png) |
| **Battle** | **Holdout (Thornwild)** |
| ![Battle](docs/screenshots/3-battle.png) | ![Holdout](docs/screenshots/4-holdout.png) |

## Automated checks

`DevHooks` lets a built player run without anyone at the keyboard:

- `-rts-start skirmish|holdout` starts a match and stages a small battle.
- `-rts-fast N` speeds up the game.
- `-rts-quit-after S` logs match stats and quits after S seconds.
- `-rts-shots DIR` saves the screenshots above.
- `-rts-stress N` is a big-battle benchmark: N units per side fight in the open with the frame rate uncapped. It records 12 seconds and logs frame times and engine counters. The capture is taken mid-recording, so it adds one long frame.
- `-rts-quality high|low` forces a graphics tier.
- `-rts-aitest SECONDS` plays AI-vs-AI skirmishes with no one at the keyboard, up to SECONDS of game time each, and logs one `RTS aitest result:` line per match (winner, time, and per side supply, workers, bases, attacks, retreats, expansions, raids, scouting, idle-army and supply-blocked seconds). Options: `-rts-ai-p0` and `-rts-ai-p1` set each slot's difficulty (`easy|normal|hard`), `-rts-faction 0|1` picks slot 0's faction, `-rts-seed N`, `-rts-matches N` (seed+i, factions swap every other match), `-rts-step S` (game seconds per frame, default 1/30) and `-rts-trace S` (a short state line every S game seconds). For example: `-rts-aitest 1500 -rts-ai-p0 hard -rts-ai-p1 normal -rts-matches 4`. Matches are repeatable: the game runs on a fixed step as fast as the machine allows (about 40x on this Mac), gameplay randomness comes from the seed, and the same seed gives the same result line whether it runs alone or in a sequence. Development builds only.
- `-rts-touch on` turns on touch controls.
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

A phone CPU is several times slower than this Mac, so these numbers show the relative gain, not phone frame rates.

Build a development player with `-executeMethod RTS.EditorTools.BuildTools.BuildMac -rts-out <path>`.

## Known limits

- The models are stand-ins from free packs, not final art. The Directorate's trooper and mech are cartoon animal pilots.
- The alert stings were picked by name and haven't been listened to and tuned yet.
- Unit models are 5,000 to 8,500 triangles at full detail. Unity's Mesh LOD (generated on import) draws simpler versions when units are small on screen.
- Phone UI has only been checked in desktop windows that emulate phone sizes, DPI and notches. It hasn't run on a real device yet.
- In AI-vs-AI play the Thornwild tends to win mirror-difficulty matches; Hard still beats Normal in most seeds as either faction.
- Only one ability per unit type (its attack). Upgrades and special abilities come later.
- No saving, accounts or subscriptions yet.

# RTS Prototype

An original real-time strategy game in Unity 6 (6000.6). The game builds itself in code, so it needs no scene setup.

- **Phase 1** made it playable: two scenarios, two factions, economy, combat, fog of war and controls for desktop and phones.
- **Slice 2, "Look and sound"**, added free (CC0) low-poly models, particle effects, sound effects, music, and menus and HUD rebuilt in Unity UI.

![Battle](docs/screenshots/3-battle.png)

## What's in it

- **Two scenarios**
  - **Skirmish: Ridgeline.** 1v1 against a computer opponent on a mirrored 120×120 map with a central ridge, six expansions and two contested rich bases. Win by destroying every enemy structure.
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

**Audio settings:** Master, Music and Effects volume sliders are on the main menu and the pause screen. They are saved between sessions.

To try the phone controls on your Mac, turn **Touch controls** on in the menu. The mouse then behaves like a finger, and the scroll wheel stands in for pinch.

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

Build a development player with `-executeMethod RTS.EditorTools.BuildTools.BuildMac -rts-out <path>`.

## Known limits

- The models are stand-ins from free packs, not final art. The Directorate's trooper and mech are cartoon animal pilots.
- The alert stings were picked by name and haven't been listened to and tuned yet.
- Unit models use about 5,000 to 8,500 triangles each. That's fine on desktop; large armies on phones may need simpler models.
- The computer opponent follows a script. It doesn't scout or adapt.
- Only one ability per unit type (its attack). Upgrades and special abilities come later.
- No saving, accounts or subscriptions yet.

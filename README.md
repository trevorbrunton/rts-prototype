# RTS Prototype: phase 1

The first playable framework for an original real-time strategy game, built in Unity 6. Everything is created in code from simple shapes, so it runs with no art assets and no scene setup.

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
- **UI:** menu, top resource bar, selection panel, command card with costs and hotkeys, alerts, pause and end-of-match stats.

## Open and play

1. Install Unity Hub and Unity 6 LTS, adding iOS and Android Build Support if you'll build for phones.
2. In Unity Hub choose **Add > Add project from disk** and pick this `RTSPrototype` folder. Open it with Unity 6.
3. The first time it opens, Unity may say it changed **Active Input Handling** to "Both". If so, close and reopen Unity.
4. Run **RTS > Set up project** from the menu bar. This creates `Assets/Game/Main.unity`, adds it to the build and includes the shaders phone builds need.
5. Open `Assets/Game/Main.unity` and press **Play**. Pick a scenario, faction and difficulty, then press Start.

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
| `HUD.cs` | All on-screen UI, minimap and health bars |
| `FogOfWar.cs` | Fog of war for the player |
| `CameraRig.cs` | Pan, zoom and jump camera |
| `Visuals.cs` | Placeholder shapes, materials and effects |
| `Editor/EditorSetup.cs` | One-click project setup |

## Known limits (by design for phase 1)

- Placeholder shapes instead of models, and no sound.
- The UI uses Unity's simple immediate-mode GUI. It should move to Unity UI or UI Toolkit before release.
- The computer opponent follows a script. It doesn't scout or adapt.
- Only one ability per unit type (its attack). Upgrades and special abilities come later.
- No saving, accounts or subscriptions yet.

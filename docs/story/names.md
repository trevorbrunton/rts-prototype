# Names: the Compact and the Drift (story step 3a)

Step 3a turned the two placeholder factions into the outline's factions: the Directorate became **the Compact** and the Thornwild became **the Drift**. The Seamkin come later.

**How names were checked.** Each new name was checked against well-known strategy and sci-fi games: StarCraft, Warcraft, Command & Conquer, Age of Empires, Halo (including Halo Wars), Warhammer 40k, Supreme Commander, Homeworld, Stellaris, Mass Effect, Gears of War, Destiny and Overwatch. The checks combined web searches (Dec 2026) with general knowledge. A web search can miss a name, so "no clash found" means none was found, not that none exists. Plain English words (Rigger, Picket, Berth) are fine to share with other games; the aim is to avoid a name that a player would recognise as another game's unit or faction.

## Factions

| Old | New | Id | Clash check |
|---|---|---|---|
| Directorate | **The Compact** | `compact` | From the outline. No game faction of that name found. |
| Thornwild | **The Drift** | `drift` | From the outline. "The Drift" is a mind-link in Pacific Rim (a film) and "the Drifter" is a Destiny character; no game faction found. |

## The Compact (engineers and militia: slow, sturdy, fortified)

| Role | Old | New | Id | Clash check |
|---|---|---|---|---|
| Worker | Rigger | Rigger (kept) | `rigger` | Generic word. A Shadowrun character class (tabletop and RPG), not an RTS unit. |
| Light | Trooper | **Picket** | `picket` | No unit found in the games above. |
| Raider | Lancer | **Ringrunner** | `ringrunner` | "Lancer" is the Gears of War rifle and a tabletop mech game, so it was dropped. Nothing found for Ringrunner. |
| Heavy | Bastion | **Gantry** | `gantry` | "Bastion" is an Overwatch hero and a game title. Nothing found for a Gantry unit. |
| Main base | Command Hub | **Gatehouse** | `gatehouse` | Generic word, no unit or structure found. |
| Supply | Habitat | **Bunkhouse** | `bunkhouse` | Generic word, none found. |
| Barracks | Barracks | **Muster Yard** | `muster_yard` | None found. |
| Heavy production, research | Foundry | **Machine Works** | `machine_works` | None found. |
| Turret | Sentry Turret | **Redoubt** | `redoubt` | "Sentry" is a Team Fortress 2 and Halo name. Redoubt: only lore and tabletop terrain hits. |
| Worker ability | Field Repair | Field Repair (kept) | | Generic. |
| Light ability | Overclock | Overclock (kept) | | Generic term, used loosely in many games (e.g. Deep Rock Galactic upgrades); not a recognisable unit or signature ability. |
| Raider ability | Surge Dash | Surge Dash (kept) | | None found. |
| Heavy ability | Anchor | **Brace** | | "Anchor" was renamed so it doesn't clash with the Compact's own signature, Gate Anchors. Brace is generic. ("Lockdown" and "Siege Mode" were avoided: StarCraft.) |
| Weapons research | Kinetic Rounds | Kinetic Rounds (kept) | | Generic. |
| Armour research | Composite Plating | Composite Plating (kept) | | Generic. |

## The Drift (nomad fleets, salvage, scrap-built craft: fast, fragile raiders)

| Role | Old | New | Id | Clash check |
|---|---|---|---|---|
| Worker | Tender | **Diver** | `diver` | Fits Pike Sorensen, the outline's salvage diver. None found. |
| Light | Spiner | **Deckhand** | `deckhand` | None found. |
| Raider | Ravager | **Scrapjack** | `scrapjack` | "Ravager" is a StarCraft II Zerg unit, so it was dropped. "Skiff" was the first idea but Halo Infinite has the Banished war-skiff, and "Corsair" is a StarCraft Protoss unit. Nothing found for Scrapjack. |
| Heavy | Behemoth | **Rambarge** | `rambarge` | "Barge" alone is too close to Warhammer 40k's Battle Barge and a StarCraft lore ship; "Wrecker" is a Warmachine model. Nothing found for Rambarge. |
| Main base | Heartmound | **Mooring** | `mooring` | None found. It shares a word with the Drift's future signature, Moorings (the base lifts off), on purpose: see below. "Mothership" was avoided (Homeworld). |
| Supply | Spore Sac | **Berth** | `berth` | Generic word, none found. |
| Barracks | Brood Pit | **Slipway** | `slipway` | None found. |
| Heavy production, research | Sinew Den | **Wreckyard** | `wreckyard` | None found. ("Shipbreaker" was avoided: Hardspace: Shipbreaker.) |
| Turret | Thornspire | **Gun Mast** | `gun_mast` | None found. |
| Worker ability | Mend | **Patch Up** | | Generic. |
| Light ability | Barbed Volley | **Harpoon** | | Generic weapon name. |
| Raider ability | Pounce | **Ram** | | Generic. |
| Heavy ability | Quake Stomp | **Hull Slam** | | None found. |
| Weapons research | Honed Thorns | **Bored Barrels** | | None found. |
| Armour research | Thick Hide | **Welded Plate** | | None found. |

## Traits

| Faction | Trait | Data |
|---|---|---|
| The Compact | Redoubts (turrets) reach 2 further (kept from the Directorate). | `turretRangeBonus = 2` |
| The Drift | **Salvage**: destroying an enemy unit or structure returns 15% of its cost as ore. Replaces the Thornwild's regeneration, which suited an organic swarm, not a fleet. A half-built structure gives a share of what went into it. | `salvageShare = 0.15`, rule in `SalvageRules` (`Entity.cs`) |

## Models (no new art in this step)

The project keeps only the CC0 models it uses, so there was little to reassign. The Quaternius `Dino` (the Ravager's model) is unused on this branch but kept: story-3b gives it to the Seamkin Purl.

| Unit or structure | Model | Note |
|---|---|---|
| Compact Rigger, Picket, Gantry | Quaternius rover, astronaut, mech | Unchanged. |
| Compact Ringrunner | Kenney `craft_speederA` | Its old model (it was the Lancer's). For a while it shared the Rigger's rover, so the raider and the worker looked the same; the review sent it back to the speeder. |
| Compact structures | Kenney Space Kit hangars, generator, turret | Unchanged. |
| Drift Scrapjack | Kenney `craft_speederA` | The one spare craft in the project, shared with the Ringrunner; the owner's colour trims each. **Gap**: give one of them its own craft when more are imported. |
| Drift Diver, Deckhand, Rambarge | Quaternius monsters (blob, cactus, spiky blob) | **Gap**: stand-ins until scrap-built craft are imported. |
| Drift structures | Kenney Nature Kit mushrooms, stumps, cactus | **Gap**: stand-ins. |

The model folders are still named `Models/Directorate` and `Models/Thornwild`. Renaming them means moving asset folders and their `.meta` files, which can wait for the art pass.

**To close the gap without downloading anything:** `~/Downloads/kenney_space-kit.zip` (the full Kenney Space Kit, CC0, already credited) holds suitable models: `craft_miner` (Diver), `craft_speederB/C/D` or `craft_racer` (Deckhand, Scrapjack), `craft_cargoA/B` (Rambarge), `rover` (a second Compact vehicle, freeing the Rigger's model), and `structure`, `structure_detailed`, `hangar_largeB`, `hangar_roundB`, `machine_barrel`, `barrels`, `turret_single`, `satelliteDish` for Drift structures. Importing them was out of scope for this step.

## For Trevor to decide

- **Mooring as the Drift main base.** It ties in with the signature "Moorings" (the base lifts off and resettles). If the signature should be its own word, rename the base to something like "Holdfast".
- **Rigger, Overclock, Field Repair, Surge Dash, Kinetic Rounds, Composite Plating** were kept. Generic but not distinctive.
- **The campaign enemy.** The outline's chapter 1 attackers are the Seamkin. Until they exist, the missions use the Drift as raiders who go for the gate's lattice and never the colony, which keeps the clue.

### Flagged clashes (review of story 3a, not renamed)

Two names came up in review. Nothing was renamed; pick one of the alternatives or keep the name. The alternatives were checked with web searches (Dec 2026) the same way as the tables above.

- **Ringrunner** (Compact raider) is close to **Ring Runner: Flight of the Sages** (Triple-B-Titles, PC space shooter, 2013-14 on GOG and Steam). It is a small game, but the name is nearly identical. Alternatives:
  - **Ringhound**: nothing found.
  - **Lapwing** (a bird, fast and low over the ground): no game unit or ship found.
  - **Rimrider**: nothing found under that name, but it is close to *Rimrunner*, a 1988 Commodore 64 game, so it is the weakest of the three.
  - (Checked and dropped: **ArcRunner**, a 2023 roguelite shooter.)
- **The Halcyon Reach** (the setting, [outline.md](outline.md)) echoes The Outer Worlds' Halcyon colony and Halo: Reach. Alternatives (the dim star is still the Lantern):
  - **The Lantern Shoals**: no game or book found. A coming Steam game uses "the Lantern Route", which is near but different.
  - **The Emberfold**: nothing found.
  - **The Dimwater**: nothing found.
  - (Checked and dropped: **Lanternfall**, too close to the board game *Lanternfell*.)

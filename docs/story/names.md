# Names: the Compact, the Drift (story step 3a) and the Seamkin (step 3b)

Step 3a turned the two placeholder factions into the outline's factions: the Directorate became **the Compact** and the Thornwild became **the Drift**. Step 3b added **the Seamkin** as a third faction (see the Seamkin section below).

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
| Raider | Lancer | **Rimrider** (was Ringrunner) | `ringrunner` | "Lancer" is the Gears of War rifle and a tabletop mech game, so it was dropped. "Ringrunner" was then renamed Rimrider for a clash (see "Decided" below). The id stays `ringrunner` so saves, self-play logs and tuning data still match. |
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
| The Drift | **Salvage**: destroying an enemy unit or structure returns 10% of its cost as ore. Replaces the Thornwild's regeneration, which suited an organic swarm, not a fleet. A half-built structure gives a share of what went into it. | `salvageShare = 0.10` (0.15 until balance round 3), rule in `SalvageRules` (`Entity.cs`) |

## Models

The project keeps only the CC0 models it uses, so there was little to reassign. The Quaternius `Dino` (the Ravager's model) is unused on this branch but kept: story-3b gives it to the Seamkin Purl.

| Unit or structure | Model | Note |
|---|---|---|
| Compact Rigger, Picket, Gantry | Quaternius rover, astronaut, mech | Unchanged. |
| Compact Rimrider | Kenney `craft_speederA` | Its old model (it was the Lancer's). For a while it shared the Rigger's rover, so the raider and the worker looked the same; the review sent it back to the speeder. |
| Compact structures | Kenney Space Kit hangars, generator, turret | Unchanged. |
| Drift Diver | Kenney `craft_miner` | Imported from the Space Kit (3 Dec 2026), like every Drift model below. All are shaded rust (`Factions.DriftShade`) with the owner colour on the trim, so they read apart from the Compact's white metal. |
| Drift Deckhand | Kenney `craft_racer` | |
| Drift Scrapjack | Kenney `craft_speederD` | Its own craft now; the Rimrider keeps `craft_speederA`. |
| Drift Rambarge | Kenney `craft_cargoA` | The biggest hull, for the heavy. |
| Drift Mooring | Kenney `hangar_largeB` | The same hangar family as the Compact Gatehouse (`hangar_largeA`), told apart by its dark band and the rust. Kept over `structure_detailed`, an open frame that looked too much like the Berth and too thin at phone size. |
| Drift Berth | Kenney `structure` | Open frame: crew bunks. |
| Drift Slipway | Kenney `hangar_roundB` | |
| Drift Wreckyard | Kenney `barrels` | A yard of salvage drums. Picked over `machine_barrel`, which is one tall drum and too narrow for a 3x3 footprint. |
| Drift Gun Mast | Kenney `turret_single` | The Compact Redoubt has `turret_double`. |
| Drift Captain Aldana | Quaternius Cactoro | **Gap**: still a stand-in. |

How they look: [models-compact-vs-drift.png](../screenshots/models-compact-vs-drift.png) (Compact above, Drift below), and in a phone-layout skirmish as the Drift, [phone-drift-folded.png](../screenshots/phone-drift-folded.png) and [phone-drift-mooring.png](../screenshots/phone-drift-mooring.png).

The model folders are still named `Models/Directorate` and `Models/Thornwild`. Renaming them means moving asset folders and their `.meta` files, which can wait for the art pass.

The Nature Kit mushrooms, stumps and cactus the Drift used before are removed; nothing else used them. The Quaternius monsters stay: the Seamkin and Captain Aldana use them. More of the Space Kit (`~/Downloads/kenney_space-kit.zip`, CC0) is still unused, for example `craft_cargoB`, `craft_speederB/C`, `rover` and `satelliteDish`.

## Decided (Trevor, 2 Dec 2026)

- **Mooring** stays the Drift main base's name. It ties in with the signature "Moorings", and since only the Mooring casts off now, the two names describe the same thing.
- **Rigger, Overclock, Field Repair, Surge Dash, Kinetic Rounds, Composite Plating** are kept. Ability names this common are unlikely to clash.
- **The campaign enemy:** see "Campaign chapters (step 3d)" below.
- **Ringrunner is renamed Rimrider** (display name only; the id stays `ringrunner`). **The Halcyon Reach is renamed the Lantern Shoals** ("the Shoals" for short). `FactionTests` now rejects "Ringrunner" and "Halcyon" in game text.
- **Before launch:** a proper trademark search on every key name, together with "Shattered Meridian" itself. The checks below are web searches and general knowledge only. Rimrider is the alternative that came closest to an existing title (*Rimrunner*, below), so it is on that list too.

### Flagged clashes (review of story 3a)

Two names came up in review. Both were renamed on 2 Dec 2026, to the alternatives marked below. The alternatives were checked with web searches (Dec 2026) the same way as the tables above.

- **Ringrunner** (Compact raider) is close to **Ring Runner: Flight of the Sages** (Triple-B-Titles, PC space shooter, 2013-14 on GOG and Steam). It is a small game, but the name is nearly identical. Alternatives:
  - **Ringhound**: nothing found.
  - **Lapwing** (a bird, fast and low over the ground): no game unit or ship found.
  - **Rimrider** (chosen): nothing found under that name, but it is close to *Rimrunner*, a 1988 Commodore 64 game, so it is the weakest of the three.
  - (Checked and dropped: **ArcRunner**, a 2023 roguelite shooter.)
- **The Halcyon Reach** (the setting, [outline.md](outline.md)) echoes The Outer Worlds' Halcyon colony and Halo: Reach. Alternatives (the dim star is still the Lantern):
  - **The Lantern Shoals** (chosen): no game or book found. A coming Steam game uses "the Lantern Route", which is near but different.
  - **The Emberfold**: nothing found.
  - **The Dimwater**: nothing found.
  - (Checked and dropped: **Lanternfall**, too close to the board game *Lanternfell*.)

## The Seamkin (step 3b: a quiet species inside the Seam; resonance fields; Phasing)

Vocabulary: music (notes, bells, chords) and cloth (carding, tenter frames, purl stitches, darning, weave), to suit "the Seam", "Cantor", "Nine Silences" and "Unsung". The originality rule from the outline holds: no hive mind, no swarm, no psionics, and none of the well-known terms (creep, warp, blink, psi, brood, hive, overmind, nexus, pylon). `SeamkinTests.SeamkinNamesAvoidBorrowedTerms` checks every Seamkin name and description against that list. Same checking method as above (web searches, Dec 2026, plus general knowledge).

| Role | Name | Id | Meaning | Clash check |
|---|---|---|---|---|
| Faction | **The Seamkin** | `seamkin` | From the outline | No game or faction of that name found (a search found only an unreleased indie game called *Seam Walker*). |
| Worker | **Carder** | `carder` | One who combs fibre | None found. ("Bobbin" was avoided: Bobbin Threadbare is the hero of LucasArts' *Loom*, a musical-weaving game.) |
| Light | **Thrum** | `thrum` | A low hum; also loose warp ends | None found. |
| Raider, Phases | **Purl** | `purl` | A knitting stitch; the murmur of water | None found. ("Shuttle" was avoided: StarCraft Protoss transport.) |
| Heavy | **Bourdon** | `bourdon` | A drone bass note; a great bell | None found. ("Drone" was avoided: StarCraft Zerg worker.) |
| Main base | **Quietfold** | `quietfold` | A fold held open; echoes the Quiet Hour | None found. ("Spindle" is the outline's finale location; "Chantry" is Dragon Age's church.) |
| Supply and field | **Sounding Post** | `sounding_post` | The post inside a violin that carries the vibration | None found as a game structure (only unrelated "Listening Post" terrain kits). |
| Barracks | **Tenter** | `tenter` | The frame cloth is stretched on | None found. |
| Heavy production, research | **Belfry** | `belfry` | A bell tower | Generic word (also a medieval siege tower); no game unit or structure found. |
| Turret | **Knell** | `knell` | A tolled bell | Generic word; none found. |
| Worker ability | **Darning** | | Mending cloth | None found. |
| Light ability | **Dissonance** | | | Generic word. |
| Raider ability | **Phase** (the signature, Phasing) | | | Generic verb, from the outline. Dota 2 has "Phase Shift" and "Phase Boots"; neither is called just Phase. StarCraft II's Warp Prism has a "Phasing Mode" and Magic: The Gathering has a "phasing" keyword (see below). |
| Heavy ability | **Toll** | | | Generic. |
| Weapons research | **Keener Pitch** | | | None found. |
| Armour research | **Close Weave** | | | None found. Hollow Knight: Silksong uses silk and weaving words, but no ability of this name. |

**Trait (resonance fields):** the Quietfold (radius 11) and every Sounding Post (radius 8) project a field once complete. Seamkin units inside one of their own fields deal 25% more damage and mend 1.5% of their maximum health a second, in combat or out. Outside, they get nothing, and their units are a little frailer than their counterparts. Sounding Posts used to turn lattice debris into a trickle of ore (0.2 a second from a 300 pile); balance round 5 set this to 0 in the shipped game, but the rule remains for missions and tuning files. Data: `FactionDef.fieldDamageBonus`, `fieldRegenPercent`, `BuildingDef.fieldRadius`, `resonanceOre`, `debrisPool`; rules in `FieldRules` (`Entity.cs`).

**Phasing:** see the README.

**Models (no new art):** every Seamkin model is one already in the project, shaded pale lilac (`modelTint`) and sized differently: Carder (Quaternius GreenBlob, small), Thrum (Cactoro), Purl (Dino, the one model nothing used), Bourdon (GreenSpikyBlob), Quietfold (Kenney meteor_half), Sounding Post (rock_tallB), Tenter (hangar_roundGlass), Belfry (rock_tallA), Knell (turret_double). **Gap:** they share shapes with the Drift and the Compact and need art of their own.

**Decided (Trevor, 2 Dec 2026):**
- **Phasing.** Kept: it is the signature mechanic from the story outline. Review of story 3b flagged two uses of the word: StarCraft II's Warp Prism has a "Phasing Mode" (it turns into a stationary power field), and Magic: The Gathering has a "phasing" keyword (a permanent briefly drops out of existence). Both are generic uses of a common word, and neither is a faction's signature, so the risk is low.
- **Sounding Post is both the supply structure and the field.** The worker command card has room for five structures, so a separate field structure would have pushed one off the card. Supply growth now spreads the fields. A separate cheap field post would need a bigger card or a sub-menu, so there is **one Sounding Post**.
- **Chapter 1's attackers** are the Seamkin since step 3d, behind one switch: see "Campaign chapters (step 3d)" below.

## Signatures: Gate Anchors and Moorings (step 3c)

Same checking method as above (general knowledge of the games listed at the top, Dec 2026; no new web search was run for this step, so treat "none found" as "none known").

| Faction | Name | Id | What it is | Clash check |
|---|---|---|---|---|
| The Compact | **Gate Anchor** | `gate_anchor` | A structure; two linked anchors move units between bases | From the outline. No game unit or structure of that name known. "Anchor" alone was retired from the Gantry's ability (now Brace) for this reason; `FactionTests.RetiredNamesAreGone` still bans "Anchor" anywhere except inside "Gate Anchor". ("Gateway" was avoided: StarCraft Protoss structure. "Warp Gate", "Nydus" and "Recall" also avoided: StarCraft.) |
| The Compact | **Transit** (command) | | Sends the selection through the nearest linked anchor | Generic word. |
| The Drift | **Moorings** (signature) | | The Drift's Mooring (main base) casts off, drifts and moors elsewhere | From the outline. |
| The Drift | **Cast Off** (command) | | Lifts a structure off | Nautical term. StarCraft's Terran buildings do something similar with "Lift Off" and "Land"; those words were avoided. |
| The Drift | **Moor** (command) | | Chooses open ground to settle on | Nautical term; ties in with the Mooring main base. |

**Gate Anchor model (no new art):** Kenney `machine_generatorLarge` (the Machine Works' model), shaded pale blue (`modelTint`) and smaller. **Gap:** it needs its own model.

**Decided (Trevor, 2 Dec 2026):**
- **Only the Mooring casts off.** Every Drift structure could until then. One lifting structure is simpler to control on a phone and easier to balance. Older saves with another Drift structure adrift still load: it moors on the nearest open ground to where it hovered (`MatchSnapshot`). Cold Salvage now has you move the Mooring itself to the wrecks.
- **The mechanic is close to StarCraft's floating Terran buildings.** Acceptable: mechanics can't be owned, only names and art, and the names and look differ. What sets it apart: only the main base does it, queues pause rather than cancel, and a moored structure settles for 5 s before it works.
- **Gate Anchors stay at two per player** (one link). More anchors would need a way to pick the exit.
- **Linked, enterable gates resemble StarCraft's Nydus Network** (Zerg: units walk into one Nydus structure and come out of another). Acceptable, for the same reason. The name "Nydus" and its tunnel-worm look are avoided, and the Gate Anchor is a pair only, with a 2 s trip out of reach and a per-unit recharge.
- **Timings stay as first set** (5 s settle, 2 s transit, 1.5 s per supply anchor recharge). Training round 2 tunes them.

## Campaign chapters (step 3d)

Chapter titles, characters and places are the outline's. The new mission titles were checked the same way as above (general knowledge, Dec 2026; no new web search, so "none known" means none known).

| Chapter | Mission | Id | Plays | Clash check |
|---|---|---|---|---|
| 2, Salt and Ledger | **Cold Salvage** | `cold_salvage` | The Drift | Plain words. No game or mission of that name known. |
| 3, Nine Silences | **Under Gate 3** | `under_gate_3` | The Seamkin | Descriptive; uses the outline's Gate 3. None known. |

**Chapter 1's attackers.** The outline says the Seamkin attack Gate 7. Before they existed, the Drift stood in. Step 3d makes the Seamkin the attackers by default, behind one field: `CampaignDefs.ChapterOneAttacker` (`SeamkinId` or `DriftId`). The briefings, hints and debriefs follow it (`ByAttacker` and `Foe` in `CampaignDefs.cs`), and `CampaignDefsTests.ChapterOneAttackerIsOneSwitch` checks that chapter 1 never names the other faction. Saves record the factions they were built with (save format 6), so a save made under either setting loads the same way.

**Decided (Trevor, 2 Dec 2026):**
- **The Seamkin attack in chapter 1.** The Drift are too strong for a first chapter. `ChapterOneAttacker` stays `SeamkinId`.
- **The song of Quiet Hour** (chapter 3 debrief) keeps "the Seam was hurt from one point, in the middle of the ring". It is a fair early hint at the Spindle.
- **Chapters 4 to 8** stay a "story only for now" line on the Campaign screen, without their summaries (chapter 7's would give away Dane). Teasers can come later.
- **Old progress that finished chapter 1 opens chapter 2** straight away (already the rule; `CampaignProgressTests.OldProgressWithChapterOneDoneOpensOnlyChapterTwo`).

## Home ship and Lantern Tides

Trevor chose these on 2 December 2026 (the Stardew report's recommendations).

| Thing | Name | Id | What it is | Clash check |
|---|---|---|---|---|
| Home ship | **the Lamplighter** | | Varga's gate-tender ship between missions | Plain English word (a person who lights lamps), which fits a crew that relights gates. No ship, unit or hero of that name known in the checked games. |
| Lantern Tide | **Quiet Hour Vigil** | `vigil` | Remembrance of Quiet Hour; Mbeki's gifts count one more | Plain words, and the outline's Quiet Hour. |
| Lantern Tide | **Swap Meet** | `swap_meet` | Drift boats trade salvage; Pike's gifts count one more | Plain words. |
| Lantern Tide | **Chorus Night** | `chorus_night` | The Seam hums through the hull; the Ledger's gifts count one more | Plain words. |
| Lantern Tide | **Spindle Run** | `spindle_run` | A race to the Spindle and back; every crew member's gifts count one more | Plain words, and the outline's Spindle. |

## Support units (Dec 2026)

The first of the "next three" units per faction (docs/design/live-ops.md): one unarmed support unit each, trained at the barracks once the foundry stands. Checked the same way (web searches, 10 Dec 2026, plus general knowledge).

| Faction | Unit | Id | Ability | Clash check |
|---|---|---|---|---|
| Compact | **Fettler** (a railway and foundry maintenance worker) | `fettler` | Overhaul | No game unit found. "Field engineer" was the first idea, but it repeats the Rigger's Field Repair. |
| Drift | **Bosun** (the deck crew's foreman) | `bosun` | All Hands | Generic naval rank; no RTS unit found. "Tally drone" was dropped because it echoes Rhee's fleet, the Long Tally. |
| Seamkin | **Chorister** | `chorister` | Swell | Music vocabulary, like the rest of the Seamkin. Not on the banned list in SeamkinTests; no game unit found. |

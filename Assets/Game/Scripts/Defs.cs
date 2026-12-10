using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    public enum ArmorType { Light, Armored, Structure }
    public enum ResourceType { Ore, Flux }
    public enum UnitRole { Worker, Light, Raider, Heavy, Support }
    public enum Shape { Cube, Sphere, Capsule, Cylinder }

    /// <summary>Kinds of ability. New kinds go at the end: self-play reports count uses by kind.</summary>
    public enum AbilityKind { Overclock, Dash, Anchor, Volley, Pounce, Stomp, Repair, Mend, Phase, Overhaul, Rally, Swell }
    /// <summary>
    /// A support unit's always-on effect on friendly units near it (AuraRules). Mend: health back per second;
    /// Haste: move speed up by a share; Tempo: fire rate up by a share. Several of the same kind don't add up: the best one counts.
    /// </summary>
    public enum AuraKind { None, Mend, Haste, Tempo }
    /// <summary>Instant: acts on the user. Toggle: switches a mode. Point: needs a ground target. Enemy/Friendly: needs a unit or structure.</summary>
    public enum AbilityTargeting { Instant, Toggle, Point, Enemy, Friendly }
    public enum UpgradeType { Weapons = 0, Armor = 1 }

    /// <summary>
    /// One special ability. The meaning of the numbers depends on the kind:
    /// range = cast range, dash distance or (Anchor) extra attack range; amount = damage or healing
    /// (Anchor: splash fraction); duration = effect time (Anchor: deploy time; Dash/Pounce: travel time; Phase: time in the Seam);
    /// multiplier = fire-interval factor (Overclock, Anchor) or speed factor (Volley slow; Phase: speed while phased);
    /// radius = area of effect. Phase: range = farthest point it can be sent to.
    /// </summary>
    public class AbilityDef
    {
        public AbilityKind kind;
        public string name, description, hotkey = "D";
        public AbilityTargeting targeting;
        public float cooldown = 10f, range, duration, amount, radius, hpCost, multiplier = 1f;
        public int flux;
        /// <summary>Pressing the button with several of these selected uses only one of them (big area effects).</summary>
        public bool oneCasterPerUse;
        public bool NeedsTarget => targeting == AbilityTargeting.Point || targeting == AbilityTargeting.Enemy || targeting == AbilityTargeting.Friendly;
    }

    /// <summary>Shared tuning for ability movement and research controls.</summary>
    public static class AbilityTuning
    {
        /// <summary>Seconds between path re-plans while chasing a target (attacks and targeted abilities).</summary>
        public const float RepathInterval = 0.8f;
        /// <summary>A Pounce strikes on landing only if the target's edge is at most this far from the pouncer's edge.</summary>
        public const float PounceContact = 0.75f;
        /// <summary>A dash shorter than this is refused as "No room to dash".</summary>
        public const float MinDashDistance = 0.5f;
        public const string StopResearchHotkey = "V";
        /// <summary>A phased unit only re-emerges in a cell that opens onto at least this many free cells (not a walled-in pocket).</summary>
        public const int PhaseExitRoom = 30;
    }

    /// <summary>Moorings: a cast-off structure moors again, then settles for a while before it works.</summary>
    public static class MooringTuning
    {
        public const float SettleTime = 5f;
        /// <summary>How high the model floats while adrift (looks only).</summary>
        public const float LiftHeight = 1.4f;
        public const string CastOffHotkey = "L", MoorHotkey = "M";
        /// <summary>The computer moves an overrun base at most this often.</summary>
        public const float RelocateGap = 60f;
    }

    /// <summary>Gate Anchors: the trip takes TransitDelay; each unit that steps in recharges the anchor by its supply times CooldownPerSupply.</summary>
    public static class GateTuning
    {
        public const float TransitDelay = 2f;
        public const float CooldownPerSupply = 1.5f;
        /// <summary>A unit steps in once its edge is this close to the anchor's.</summary>
        public const float EntryReach = 1.2f;
        public const string TransitHotkey = "N";
    }

    /// <summary>A two-level research line. Index 0 of each array is level 1.</summary>
    public class UpgradeDef
    {
        public UpgradeType type;
        public string name, hotkey, description;
        public int[] ore, flux;
        public float[] time;
        /// <summary>Armour per level (weapon damage per level is per unit: UnitDef.weaponBonus).</summary>
        public float perLevel = 1f;
        public int MaxLevel => ore.Length;
    }

    /// <summary>Stats for one unit type. Kept as plain data so balance can change without touching logic.</summary>
    public class UnitDef
    {
        public string id, name, hotkey = "Q", description = "";
        public UnitRole role;
        public int ore, flux, supply = 1;
        public float buildTime = 12f;
        public float hp = 50f, armor = 0f;
        public ArmorType armorType = ArmorType.Light;
        public float speed = 3.5f, radius = 0.4f, vision = 8f;
        public float damage = 5f, range = 5f, cooldown = 1f;
        public bool hasBonus;
        public float bonusDamage;
        public ArmorType bonusVs = ArmorType.Armored;
        public Shape shape = Shape.Capsule;
        public Vector3 scale = Vector3.one;
        /// <summary>Optional model under a Resources folder, e.g. "Models/Directorate/trooper". Primitives are used when missing.</summary>
        public string model;
        public float modelYaw;
        /// <summary>Optional colour the whole model is shaded with (the Seamkin reuse other factions' models).</summary>
        public Color? modelTint;
        public AbilityDef ability;
        /// <summary>A structure its owner must have finished before this can be trained (support units).</summary>
        public string requires;
        /// <summary>Always-on effect on friendly units within auraRadius (support units; AuraRules). Tempo/fieldOnly: only while it stands in a field.</summary>
        public AuraKind aura;
        public float auraRadius, auraAmount;
        public bool auraFieldOnly;
        /// <summary>For a unit with no weapon: the damage per second its help is worth in CombatMath.Power, so the AI counts it.</summary>
        public float supportValue;
        /// <summary>Has a weapon: picks fights. A support unit has none and keeps out of them.</summary>
        public bool CanFight => damage > 0f;
        public bool IsSupport => role == UnitRole.Support;
        /// <summary>Extra damage per weapons research level (0 for workers).</summary>
        public float weaponBonus;
        public bool IsWorker => role == UnitRole.Worker;
        /// <summary>A side's commander (squad games): never trained, costs nothing, comes back after it falls.</summary>
        public bool isCommander;
        /// <summary>Height of the placeholder shape; models are fitted to it.</summary>
        public float Height => shape == Shape.Capsule || shape == Shape.Cylinder ? scale.y * 2f : scale.y;
    }

    /// <summary>Stats for one structure type.</summary>
    public class BuildingDef
    {
        public string id, name, hotkey = "Q", description = "";
        public int ore, flux;
        public float buildTime = 30f, hp = 500f, armor = 1f;
        public int size = 3;
        public int supplyProvided;
        public bool dropOff;
        public List<string> trains = new List<string>();
        public string requires;
        public float vision = 9f;
        public float damage, range, cooldown = 1f;
        public float height = 2f;
        public Shape shape = Shape.Cube;
        /// <summary>Optional model under a Resources folder. Primitives are used when missing.</summary>
        public string model;
        public float modelYaw;
        public Color? modelTint;
        /// <summary>Radius of the resonance field this projects once complete (0: none). Rules in FieldRules.</summary>
        public float fieldRadius;
        /// <summary>Ore per second this turns out of lattice debris once complete (the Seamkin's Sounding Posts).</summary>
        public float resonanceOre;
        /// <summary>Moorings (the Drift): speed while cast off and drifting; 0 means it can't cast off. Only the Mooring has one. Rules in Building.Mooring.cs.</summary>
        public float liftSpeed;
        /// <summary>Gate Anchor (the Compact): links with its owner's other finished anchor. Rules in Building.Gate.cs.</summary>
        public bool gateLink;
        /// <summary>The most of these one player may have, finished or not (0: no limit).</summary>
        public int maxCount;
        /// <summary>Total ore of debris one structure can turn out before its pile is used up (0: none).</summary>
        public float debrisPool;
        public bool IsTurret => damage > 0f;
    }

    /// <summary>Optional art for the map itself. Every entry falls back to plain shapes when missing.</summary>
    public static class Theme
    {
        public static string OreModel = "Models/Kenney/rock_crystalsLargeA";
        public static string FluxModel = "Models/Kenney/crater";
        public static string[] RockModels = { "Models/Kenney/rock_largeA", "Models/Kenney/rock_largeB", "Models/Kenney/rock_largeC", "Models/Kenney/rock_largeD", "Models/Kenney/rock_tallA", "Models/Kenney/rock_tallB" };
        public static string[] Decor = { "Models/Kenney/rocks_smallA", "Models/Kenney/rocks_smallB", "Models/Kenney/meteor_half", "Models/Kenney/rock_smallA", "Models/Kenney/grass", "Models/Kenney/plant_bushSmall" };
    }

    public class FactionDef
    {
        public string id, name, tagline, traitText;
        public Color color;
        public bool regenerates;          // trait: everything slowly heals out of combat (unused since the Thornwild became the Drift)
        public float regenDelay = 8f;     // seconds without taking damage before regeneration starts
        public float regenPercent = 0.01f; // share of maximum health restored per second
        public float regenFlat;           // health restored per second on top of the share
        public float turretRangeBonus;    // trait: longer turret range
        /// <summary>Trait: destroying an enemy unit or structure returns this share of its cost as ore (SalvageRules).</summary>
        public float salvageShare;
        /// <summary>Trait: inside one of their own resonance fields units deal this much more damage (0.25 = +25%)...</summary>
        public float fieldDamageBonus;
        /// <summary>...and mend this share of their maximum health per second, in or out of combat (FieldRules).</summary>
        public float fieldRegenPercent;
        public string worker, hq, supply, barracks, foundry, turret;
        /// <summary>The Gate Anchor's id for the Compact; null for factions without one.</summary>
        public string gate;
        public Dictionary<string, UnitDef> units = new Dictionary<string, UnitDef>();
        /// <summary>Leads this side in squad games (CommanderRules). Kept out of 'units': it is never trained.</summary>
        public UnitDef commander;
        /// <summary>Tier 2 then tier 3, two choices each (Keystones).</summary>
        public KeystoneDef[] keystones = new KeystoneDef[0];
        /// <summary>The unit type with this id, the commander included, or null.</summary>
        public UnitDef FindUnit(string id) => id != null && units.TryGetValue(id, out var u) ? u : commander != null && commander.id == id ? commander : null;
        public Dictionary<string, BuildingDef> buildings = new Dictionary<string, BuildingDef>();
        public List<string> buildMenu = new List<string>();
        /// <summary>Structure that researches weapons and armour.</summary>
        public string researchAt;
        public UpgradeDef weapons, armor;
        public UpgradeDef Upgrade(UpgradeType t) => t == UpgradeType.Weapons ? weapons : armor;

        public UnitDef Unit(string id) => units[id];
        public BuildingDef Building(string id) => buildings[id];
        public UnitDef WorkerDef => units[worker];
    }

    /// <summary>
    /// The three playable factions from the story outline (docs/story/outline.md): the Compact (slow, sturdy engineers
    /// and militia), the Drift (fast, fragile nomad raiders) and the Seamkin (who live in the Seam, hold ground with
    /// resonance fields and slip into the Seam to move).
    /// Index order (Compact 0, Drift 1, Seamkin 2) is the menu and save order: saves store the faction by index.
    /// </summary>
    public static class Factions
    {
        static FactionDef compact, drift, seamkin;

        public static FactionDef Compact => compact ??= BuildCompact();
        public static FactionDef Drift => drift ??= BuildDrift();
        public static FactionDef Seamkin => seamkin ??= BuildSeamkin();
        public static FactionDef[] All => new[] { Compact, Drift, Seamkin };

        /// <summary>The faction with this id, or null.</summary>
        public static FactionDef ById(string id)
        {
            foreach (var f in All) if (f.id == id) return f;
            return null;
        }

        static void Add(FactionDef f, UnitDef u) => f.units[u.id] = u;
        static void Add(FactionDef f, BuildingDef b) => f.buildings[b.id] = b;

        /// <summary>A support unit: trained at the barracks once the faction's foundry stands, listed after the fighters.</summary>
        static void AddSupport(FactionDef f, UnitDef u)
        {
            u.role = UnitRole.Support;
            u.damage = 0f; u.range = 0f;
            u.requires = f.foundry;
            u.hotkey = "E";
            Add(f, u);
            f.Building(f.barracks).trains.Add(u.id);
        }

        static FactionDef BuildCompact()
        {
            var f = new FactionDef
            {
                id = "compact", name = "The Compact", color = new Color(0.25f, 0.55f, 1f),
                tagline = "Engineers and militia rebuilding the gate ring. Slow, sturdy and well dug in.",
                traitText = "Redoubts reach 2 further.",
                turretRangeBonus = 2f,
                worker = "rigger", hq = "gatehouse", supply = "bunkhouse", barracks = "muster_yard", foundry = "machine_works", turret = "redoubt",
            };
            Add(f, new UnitDef { id = "rigger", model = "Models/Directorate/Rover_Round", name = "Rigger", role = UnitRole.Worker, ore = 50, buildTime = 10, hp = 45, speed = 3.4f, damage = 4, range = 1.2f, cooldown = 1.2f, shape = Shape.Capsule, scale = new Vector3(0.6f, 0.45f, 0.6f), hotkey = "Q", description = "Engineer rover. Mines ore and flux, builds structures." });
            // Picket 50 -> 45 ore (balance round 4, docs/selfplay/round-4.md): the Normal Compact lost the first open-field
            // fight to the Drift about 9 times in 10 at 50 ore; 40 ore and 14 s overshot to 80% the other way.
            Add(f, new UnitDef { id = "picket", model = "Models/Directorate/Astronaut_FinnTheFrog", name = "Picket", role = UnitRole.Light, ore = 45, buildTime = 15, hp = 58, armor = 1, speed = 3.0f, damage = 6, range = 5.5f, cooldown = 0.8f, vision = 9, shape = Shape.Capsule, scale = new Vector3(0.7f, 0.55f, 0.7f), hotkey = "Q", description = "Armoured militia rifle. Slow, but holds a line." });
            Add(f, new UnitDef { id = "ringrunner", model = "Models/Kenney/craft_speederA", name = "Rimrider", role = UnitRole.Raider, ore = 80, buildTime = 17, hp = 78, armor = 1, speed = 4.4f, damage = 7, range = 3f, cooldown = 0.9f, hasBonus = true, bonusDamage = 6, bonusVs = ArmorType.Light, radius = 0.5f, vision = 10, shape = Shape.Cube, scale = new Vector3(1.0f, 0.6f, 1.1f), hotkey = "W", description = "Armoured patrol rover. Bonus damage against light targets." });
            Add(f, new UnitDef { id = "gantry", model = "Models/Directorate/Mech_FinnTheFrog", name = "Gantry", role = UnitRole.Heavy, ore = 150, flux = 75, supply = 3, buildTime = 28, hp = 260, armor = 3, armorType = ArmorType.Armored, speed = 2.2f, damage = 18, range = 6.5f, cooldown = 1.8f, hasBonus = true, bonusDamage = 12, bonusVs = ArmorType.Armored, radius = 0.8f, vision = 10, shape = Shape.Cube, scale = new Vector3(1.5f, 1.1f, 1.5f), hotkey = "Q", description = "Heavy engineering walker. Bonus damage against armored targets." });

            Add(f, new BuildingDef { id = "gatehouse", model = "Models/Kenney/hangar_largeA", name = "Gatehouse", ore = 400, buildTime = 60, hp = 1700, armor = 2, size = 4, supplyProvided = 12, dropOff = true, trains = { "rigger" }, height = 2.4f, hotkey = "Q", description = "Main base and refinery. Trains Riggers and receives resources." });
            Add(f, new BuildingDef { id = "bunkhouse", model = "Models/Kenney/hangar_roundGlass", name = "Bunkhouse", ore = 100, buildTime = 20, hp = 460, armor = 2, size = 2, supplyProvided = 8, height = 1.2f, hotkey = "W", description = "Crew quarters. Adds 8 supply." });
            Add(f, new BuildingDef { id = "muster_yard", model = "Models/Kenney/hangar_smallA", name = "Muster Yard", ore = 150, buildTime = 40, hp = 1150, armor = 2, size = 3, trains = { "picket", "ringrunner" }, height = 1.8f, hotkey = "E", description = "Trains Pickets and Rimriders." });
            Add(f, new BuildingDef { id = "machine_works", model = "Models/Kenney/machine_generatorLarge", name = "Machine Works", ore = 150, flux = 100, buildTime = 45, hp = 1250, armor = 2, size = 3, trains = { "gantry" }, requires = "muster_yard", height = 2.2f, hotkey = "R", description = "Builds Gantries and researches upgrades. Needs a Muster Yard." });
            // Turrets 10 -> 15 damage for every faction (balance round 4): a defender's advantage, so the side that loses the first
            // big fight can hold its base and rebuild (Normal army comebacks 12% -> 22% in self-play, docs/selfplay/round-4.md) instead of losing the match on it.
            Add(f, new BuildingDef { id = "redoubt", model = "Models/Kenney/turret_double", name = "Redoubt", ore = 100, buildTime = 25, hp = 420, armor = 2, size = 2, damage = 15, range = 7f, cooldown = 0.9f, height = 2f, shape = Shape.Cylinder, hotkey = "T", description = "Fortified gun emplacement." });
            // the signature (story step 3c): a pair of mini-gates; the worker card pages its build menu to fit it
            Add(f, new BuildingDef { id = "gate_anchor", model = "Models/Kenney/machine_generatorLarge", modelTint = new Color(0.72f, 0.9f, 1f), name = "Gate Anchor", ore = 150, flux = 75, buildTime = 35, hp = 650, armor = 2, size = 2, height = 2.2f, shape = Shape.Cylinder, gateLink = true, maxCount = 2, requires = "muster_yard", hotkey = "Y", description = "A mini-gate. Build two: units sent into one come out of the other " + GateTuning.TransitDelay + " seconds later. Needs a Muster Yard." });
            f.gate = "gate_anchor";
            f.buildMenu.AddRange(new[] { "gatehouse", "bunkhouse", "muster_yard", "machine_works", "redoubt", "gate_anchor" });

            // abilities: D light, F raider, G heavy (D for the worker, which never shares the card with them)
            f.Unit("rigger").ability = new AbilityDef { kind = AbilityKind.Repair, name = "Field Repair", hotkey = "D", targeting = AbilityTargeting.Friendly, cooldown = 20f, flux = 25, range = 3f, amount = 60f, description = "Instantly restores 60 health to a friendly unit or structure." };
            f.Unit("picket").ability = new AbilityDef { kind = AbilityKind.Overclock, name = "Overclock", hotkey = "D", targeting = AbilityTargeting.Instant, cooldown = 18f, hpCost = 8f, duration = 6f, multiplier = 0.5f, description = "Fires twice as fast for 6 seconds. Costs 8 health." };
            f.Unit("ringrunner").ability = new AbilityDef { kind = AbilityKind.Dash, name = "Surge Dash", hotkey = "F", targeting = AbilityTargeting.Point, cooldown = 12f, range = 7f, duration = 0.25f, description = "Bursts up to 7 forward toward the chosen point." };
            f.Unit("gantry").ability = new AbilityDef { kind = AbilityKind.Anchor, name = "Brace", hotkey = "G", targeting = AbilityTargeting.Toggle, cooldown = 3f, range = 3.5f, radius = 1.8f, amount = 0.35f, duration = 1.2f, multiplier = 1.25f, description = "Plants its legs: cannot move, +3.5 range and shots splash a third of their damage nearby. Toggle." };
            foreach (var id in new[] { "picket", "ringrunner" }) f.Unit(id).weaponBonus = 1f;
            f.commander = new UnitDef { id = "varga", isCommander = true, model = "Models/Directorate/Astronaut_FinnTheFrog", name = "Commander Ilse Varga", role = UnitRole.Heavy, supply = 0, hp = 460, armor = 2, armorType = ArmorType.Armored, speed = 3.0f, damage = 11, range = 6f, cooldown = 1f, radius = 0.6f, vision = 11, shape = Shape.Capsule, scale = new Vector3(0.95f, 0.75f, 0.95f), description = "Leads the squad. Your army follows; the commander comes back to the Gatehouse after falling.",
                ability = new AbilityDef { kind = AbilityKind.Mend, name = "Steady On", hotkey = CommanderRules.AbilityHotkey, targeting = AbilityTargeting.Friendly, cooldown = 24f, range = 6f, amount = 120f, duration = 6f, description = "Talks a friendly unit or structure through it: 120 health back over 6 seconds." } };
            f.Unit("gantry").weaponBonus = 3f;
            f.researchAt = "machine_works";
            f.weapons = new UpgradeDef { type = UpgradeType.Weapons, name = "Kinetic Rounds", hotkey = "Z", ore = new[] { 100, 175 }, flux = new[] { 100, 175 }, time = new[] { 40f, 55f }, description = "+1 damage per level (+3 for Gantries) for all combat units." };
            f.armor = new UpgradeDef { type = UpgradeType.Armor, name = "Composite Plating", hotkey = "X", ore = new[] { 100, 175 }, flux = new[] { 100, 175 }, time = new[] { 40f, 55f }, perLevel = 1f, description = "+1 armour per level for all combat units." };
            f.keystones = Keystones.For("compact", new[] {
                ("bastion", "Earthworks", "Fortress: your Redoubts reach 1.5 further."),   // the id stays: saves store it; the name was an Overwatch hero
                ("supply_depot", "Freight Hoist", "Logistics: workers bring back 10% more."),   // the id stays: saves store it; the name was a StarCraft building
                ("proving_ground", "Proving Ground", "Arsenal: your units deal 8% more damage."),
                ("relay_mast", "Relay Mast", "Mobility: your units move 8% faster.") });
            // support (plans for support units, Dec 2026): no weapon; mends friendly units near it. Ability key O for every support unit.
            AddSupport(f, new UnitDef { id = "fettler", model = "Models/Kenney/craft_miner", modelTint = new Color(0.95f, 0.8f, 0.35f), name = "Fettler", ore = 75, flux = 50, supply = 2, buildTime = 20, hp = 80, armor = 1, speed = 3.0f, radius = 0.5f, vision = 9, shape = Shape.Capsule, scale = new Vector3(0.7f, 0.5f, 0.7f),
                aura = AuraKind.Mend, auraRadius = 4.5f, auraAmount = 2f, supportValue = 5f, description = "Field mechanic crew. No weapon. Mends friendly units near it, 2 health a second. Needs a Machine Works." });
            f.Unit("fettler").ability = new AbilityDef { kind = AbilityKind.Overhaul, name = "Overhaul", oneCasterPerUse = true, hotkey = "O", targeting = AbilityTargeting.Instant, cooldown = 30f, radius = 5f, amount = 50f, duration = 8f, description = "Every friendly unit within 5 gets 50 health back over 8 seconds." };
            return f;
        }

        // Models: scrap-built Kenney Space Kit craft and structures in a rust shade (DriftShade), trimmed in the owner's
        // colour; the Scrapjack has its own speeder, apart from the Compact Rimrider's (docs/story/names.md).
        static FactionDef BuildDrift()
        {
            var f = new FactionDef
            {
                id = "drift", name = "The Drift", color = new Color(0.95f, 0.55f, 0.2f),
                tagline = "Nomad fleets in scrap-built craft. Fast, fragile raiders who live on salvage.",
                traitText = "Salvage: destroying an enemy unit or structure returns 10% of its cost as ore.",
                salvageShare = 0.10f,   // 0.15 until balance round 3 (docs/selfplay/round-3.md)
                worker = "diver", hq = "mooring", supply = "berth", barracks = "slipway", foundry = "wreckyard", turret = "gun_mast",
            };
            // Scrap-built Space Kit craft and structures (Trevor, 2 Dec 2026), weathered to rust so they read apart from the Compact's
            // clean white metal of the same kit. The owner colour still trims each one. See docs/story/names.md.
            Add(f, new UnitDef { id = "diver", model = "Models/Kenney/craft_miner", modelTint = DriftShade, name = "Diver", role = UnitRole.Worker, ore = 50, buildTime = 9, hp = 36, speed = 4.0f, damage = 4, range = 1.2f, cooldown = 1.2f, shape = Shape.Sphere, scale = new Vector3(0.6f, 0.5f, 0.6f), hotkey = "Q", description = "Salvage diver. Gathers ore and flux, puts up structures." });
            // Deckhand build time 13 -> 15 s (balance round 3), then 14 s (round 3c: 15 s overshot on Hard). Its hit points, damage and cost stay: BalanceTests' light-unit trade
            // test already sits at 19% of its 20% limit, so any cut there fails it. See docs/selfplay/round-3.md.
            Add(f, new UnitDef { id = "deckhand", model = "Models/Kenney/craft_racer", modelTint = DriftShade, name = "Deckhand", role = UnitRole.Light, ore = 40, buildTime = 14, hp = 32, speed = 3.9f, damage = 7, range = 5.5f, cooldown = 0.85f, vision = 9, shape = Shape.Sphere, scale = new Vector3(0.65f, 0.65f, 0.65f), hotkey = "Q", description = "Cheap crew gunner. Quick on its feet, light on armour." });
            Add(f, new UnitDef { id = "scrapjack", model = "Models/Kenney/craft_speederD", modelTint = DriftShade, name = "Scrapjack", role = UnitRole.Raider, ore = 65, buildTime = 12, hp = 46, speed = 5.8f, damage = 8, range = 1.3f, cooldown = 0.8f, hasBonus = true, bonusDamage = 3, bonusVs = ArmorType.Light, radius = 0.5f, vision = 10, shape = Shape.Cube, scale = new Vector3(0.9f, 0.45f, 1.2f), hotkey = "W", description = "Fast scrap skiff with a ram prow. Bonus damage against light targets." });
            Add(f, new UnitDef { id = "rambarge", model = "Models/Kenney/craft_cargoA", modelTint = DriftShade, name = "Rambarge", role = UnitRole.Heavy, ore = 140, flux = 70, supply = 3, buildTime = 24, hp = 250, armor = 1, armorType = ArmorType.Armored, speed = 3.1f, damage = 24, range = 1.8f, cooldown = 1.4f, hasBonus = true, bonusDamage = 10, bonusVs = ArmorType.Armored, radius = 0.9f, vision = 9, shape = Shape.Sphere, scale = new Vector3(1.8f, 1.3f, 1.8f), hotkey = "Q", description = "Heavy hulk welded from wrecks. Bonus damage against armored targets." });

            Add(f, new BuildingDef { id = "mooring", model = "Models/Kenney/hangar_largeB", modelTint = DriftShade, name = "Mooring", ore = 400, buildTime = 48, hp = 1300, size = 4, supplyProvided = 12, dropOff = true, trains = { "diver" }, height = 2.2f, shape = Shape.Sphere, hotkey = "Q", description = "Main base: the hulk the fleet moors to. Trains Divers and receives resources." });
            Add(f, new BuildingDef { id = "berth", model = "Models/Kenney/structure", modelTint = DriftShade, name = "Berth", ore = 100, buildTime = 16, hp = 330, size = 2, supplyProvided = 8, height = 1.4f, shape = Shape.Sphere, hotkey = "W", description = "Crew bunks. Adds 8 supply." });
            Add(f, new BuildingDef { id = "slipway", model = "Models/Kenney/hangar_roundB", modelTint = DriftShade, name = "Slipway", ore = 150, buildTime = 32, hp = 880, size = 3, trains = { "deckhand", "scrapjack" }, height = 1.5f, shape = Shape.Cylinder, hotkey = "E", description = "Turns out Deckhands and Scrapjacks." });
            Add(f, new BuildingDef { id = "wreckyard", model = "Models/Kenney/barrels", modelTint = DriftShade, name = "Wreckyard", ore = 150, flux = 100, buildTime = 36, hp = 950, size = 3, trains = { "rambarge" }, requires = "slipway", height = 2f, shape = Shape.Cylinder, hotkey = "R", description = "Welds Rambarges and researches upgrades. Needs a Slipway." });
            Add(f, new BuildingDef { id = "gun_mast", model = "Models/Kenney/turret_single", modelTint = DriftShade, name = "Gun Mast", ore = 100, buildTime = 20, hp = 330, size = 2, damage = 15, range = 6.5f, cooldown = 0.9f, height = 2.4f, shape = Shape.Cylinder, hotkey = "T", description = "A salvaged gun on a mast." });
            f.buildMenu.AddRange(new[] { "mooring", "berth", "slipway", "wreckyard", "gun_mast" });
            // the signature (story step 3c), Moorings: the finished Mooring (the main base) can cast off and moor elsewhere.
            // Only the Mooring (Trevor, 2 Dec 2026): simpler on a phone and easier to balance than every structure lifting.
            f.Building("mooring").liftSpeed = 1.6f;
            f.Building("mooring").description += " It can cast off (" + MooringTuning.CastOffHotkey + ") and moor elsewhere (" + MooringTuning.MoorHotkey + "); no other Drift structure can.";

            f.Unit("diver").ability = new AbilityDef { kind = AbilityKind.Mend, name = "Patch Up", hotkey = "D", targeting = AbilityTargeting.Friendly, cooldown = 18f, flux = 25, range = 4f, amount = 80f, duration = 6f, description = "Welds 80 health back onto a friendly unit or structure over 6 seconds." };
            f.commander = new UnitDef { id = "aldana", isCommander = true, model = "Models/Thornwild/Cactoro", name = "Captain Rhee Aldana", role = UnitRole.Heavy, supply = 0, hp = 400, armor = 1, armorType = ArmorType.Armored, speed = 3.6f, damage = 12, range = 5.5f, cooldown = 0.9f, radius = 0.6f, vision = 11, shape = Shape.Capsule, scale = new Vector3(0.95f, 0.75f, 0.95f), description = "Leads the squad. Your army follows; the captain comes back to the Mooring after falling.",
                ability = new AbilityDef { kind = AbilityKind.Mend, name = "Hold Fast", hotkey = CommanderRules.AbilityHotkey, targeting = AbilityTargeting.Friendly, cooldown = 24f, range = 6f, amount = 120f, duration = 6f, description = "Calls the crew to a hull: 120 health back over 6 seconds to a friendly unit or structure." } };
            f.Unit("deckhand").ability = new AbilityDef { kind = AbilityKind.Volley, name = "Harpoon", hotkey = "D", targeting = AbilityTargeting.Enemy, cooldown = 15f, flux = 25, range = 7f, amount = 22f, duration = 4f, multiplier = 0.5f, description = "A harpoon for 22 damage that halves the target's speed for 4 seconds." };
            f.Unit("scrapjack").ability = new AbilityDef { kind = AbilityKind.Pounce, name = "Ram", hotkey = "F", targeting = AbilityTargeting.Enemy, cooldown = 12f, range = 6f, amount = 15f, duration = 0.35f, description = "Rams an enemy up to 6 away for 15 extra damage." };
            f.Unit("rambarge").ability = new AbilityDef { kind = AbilityKind.Stomp, name = "Hull Slam", hotkey = "G", targeting = AbilityTargeting.Instant, cooldown = 20f, flux = 50, oneCasterPerUse = true, radius = 3.5f, amount = 20f, duration = 1.5f, description = "Slams its hull down: 20 damage to nearby enemies and stuns units for 1.5 seconds." };
            foreach (var id in new[] { "deckhand", "scrapjack" }) f.Unit(id).weaponBonus = 1f;
            f.Unit("rambarge").weaponBonus = 3f;
            f.researchAt = "wreckyard";
            f.weapons = new UpgradeDef { type = UpgradeType.Weapons, name = "Bored Barrels", hotkey = "Z", ore = new[] { 100, 175 }, flux = new[] { 100, 175 }, time = new[] { 40f, 55f }, description = "+1 damage per level (+3 for Rambarges) for all combat craft and crew." };
            f.armor = new UpgradeDef { type = UpgradeType.Armor, name = "Welded Plate", hotkey = "X", ore = new[] { 100, 175 }, flux = new[] { 100, 175 }, time = new[] { 40f, 55f }, perLevel = 1f, description = "+1 armour per level for all combat craft and crew." };
            f.keystones = Keystones.For("drift", new[] {
                ("gun_deck", "Gun Deck", "Fortress: your Gun Masts reach 1.5 further."),
                ("haul_yard", "Haul Yard", "Logistics: workers bring back 10% more."),
                ("ram_forge", "Ram Forge", "Arsenal: your craft deal 8% more damage."),
                ("sail_loft", "Sail Loft", "Mobility: your craft move 8% faster.") });
            // support: no weapon; friendly craft near it move faster
            AddSupport(f, new UnitDef { id = "bosun", model = "Models/Kenney/craft_speederA", modelTint = DriftShade, name = "Bosun", ore = 60, flux = 25, supply = 1, buildTime = 14, hp = 50, speed = 4.2f, radius = 0.45f, vision = 10, shape = Shape.Sphere, scale = new Vector3(0.7f, 0.45f, 0.8f),
                aura = AuraKind.Haste, auraRadius = 5f, auraAmount = 0.1f, supportValue = 4f, description = "Keeps the crew moving. No weapon. Friendly craft near it move 10% faster. Needs a Wreckyard." });
            f.Unit("bosun").ability = new AbilityDef { kind = AbilityKind.Rally, name = "All Hands", oneCasterPerUse = true, hotkey = "O", targeting = AbilityTargeting.Instant, cooldown = 25f, radius = 6f, multiplier = 1.3f, duration = 5f, description = "Every friendly unit within 6 moves 30% faster for 5 seconds." };
            return f;
        }

        /// <summary>Weathered rust over every Drift model, so Space Kit craft and structures read apart from the Compact's.</summary>
        public static readonly Color DriftShade = new Color(0.68f, 0.47f, 0.34f);

        /// <summary>Pale lilac the Seamkin shade every model with, so borrowed models read as theirs.</summary>
        public static readonly Color SeamkinShade = new Color(0.78f, 0.7f, 1f);

        // Models: the Seamkin have no art of their own yet. They borrow models already in the project, shaded lilac
        // (modelTint) and sized differently; the Purl takes the one unused model (Dino). See docs/story/names.md.
        static FactionDef BuildSeamkin()
        {
            var f = new FactionDef
            {
                id = "seamkin", name = "The Seamkin", color = new Color(0.7f, 0.55f, 0.95f),
                tagline = "They live in the Seam, the fold the gates pass through, and want the gates quiet.",
                traitText = "Inside their resonance fields they deal 25% more damage and slowly recover; outside, they are frail.",
                fieldDamageBonus = 0.25f, fieldRegenPercent = 0.015f,
                worker = "carder", hq = "quietfold", supply = "sounding_post", barracks = "tenter", foundry = "belfry", turret = "knell",
            };
            var shade = SeamkinShade;
            Add(f, new UnitDef { id = "carder", model = "Models/Thornwild/GreenBlob", modelTint = shade, name = "Carder", role = UnitRole.Worker, ore = 50, buildTime = 10, hp = 40, speed = 3.5f, damage = 4, range = 1.2f, cooldown = 1.2f, shape = Shape.Sphere, scale = new Vector3(0.55f, 0.55f, 0.55f), hotkey = "Q", description = "Combs lattice debris out of the ground and carries it home. Raises structures." });
            Add(f, new UnitDef { id = "thrum", model = "Models/Thornwild/Cactoro", modelTint = shade, name = "Thrum", role = UnitRole.Light, ore = 50, buildTime = 14, hp = 50, speed = 3.5f, damage = 6, range = 5.5f, cooldown = 0.85f, vision = 9, shape = Shape.Capsule, scale = new Vector3(0.6f, 0.6f, 0.6f), hotkey = "Q", description = "Plucks a note that cuts. Fragile outside a field." });
            Add(f, new UnitDef { id = "purl", model = "Models/Thornwild/Dino", modelTint = shade, name = "Purl", role = UnitRole.Raider, ore = 70, buildTime = 15, hp = 75, speed = 4.6f, damage = 9, range = 1.3f, cooldown = 0.9f, hasBonus = true, bonusDamage = 4, bonusVs = ArmorType.Light, radius = 0.5f, vision = 10, shape = Shape.Capsule, scale = new Vector3(0.75f, 0.6f, 0.75f), hotkey = "W", description = "Close-quarters striker that can slip into the Seam. Bonus damage against light targets." });
            Add(f, new UnitDef { id = "bourdon", model = "Models/Thornwild/GreenSpikyBlob", modelTint = shade, name = "Bourdon", role = UnitRole.Heavy, ore = 150, flux = 75, supply = 3, buildTime = 26, hp = 245, armor = 2, armorType = ArmorType.Armored, speed = 2.6f, damage = 16, range = 5.5f, cooldown = 1.5f, hasBonus = true, bonusDamage = 10, bonusVs = ArmorType.Armored, radius = 0.85f, vision = 10, shape = Shape.Sphere, scale = new Vector3(1.6f, 1.2f, 1.6f), hotkey = "Q", description = "A great low voice given a body. Bonus damage against armored targets." });

            Add(f, new BuildingDef { id = "quietfold", model = "Models/Kenney/meteor_half", modelTint = shade, name = "Quietfold", ore = 400, buildTime = 55, hp = 1500, armor = 1, size = 4, supplyProvided = 12, dropOff = true, trains = { "carder" }, height = 2.2f, shape = Shape.Sphere, fieldRadius = 11f, hotkey = "Q", description = "Main base: a fold held open in the Seam. Trains Carders, receives resources and projects a resonance field." });
            // Sounding Posts no longer turn debris into ore (was 0.2 a second from a 300 pile; balance round 5,
            // docs/selfplay/round-5.md): the extra ore gave the Easy Seamkin a bigger army at the first clash. The rule is
            // still there (resonanceOre, debrisPool) for missions and tuning files.
            Add(f, new BuildingDef { id = "sounding_post", model = "Models/Kenney/rock_tallB", modelTint = shade, name = "Sounding Post", ore = 100, buildTime = 18, hp = 380, armor = 1, size = 2, supplyProvided = 8, height = 1.8f, shape = Shape.Cylinder, fieldRadius = 8f, hotkey = "W", description = "Adds 8 supply and projects a resonance field." });
            Add(f, new BuildingDef { id = "tenter", model = "Models/Kenney/hangar_roundGlass", modelTint = shade, name = "Tenter", ore = 150, buildTime = 36, hp = 1000, armor = 1, size = 3, trains = { "thrum", "purl" }, height = 1.5f, hotkey = "E", description = "Draws Thrums and Purls out of the Seam." });
            Add(f, new BuildingDef { id = "belfry", model = "Models/Kenney/rock_tallA", modelTint = shade, name = "Belfry", ore = 150, flux = 100, buildTime = 42, hp = 1100, armor = 1, size = 3, trains = { "bourdon" }, requires = "tenter", height = 2.6f, shape = Shape.Cylinder, hotkey = "R", description = "Calls Bourdons and researches upgrades. Needs a Tenter." });
            Add(f, new BuildingDef { id = "knell", model = "Models/Kenney/turret_double", modelTint = shade, name = "Knell", ore = 100, buildTime = 22, hp = 380, armor = 1, size = 2, damage = 15, range = 6.5f, cooldown = 0.9f, height = 2f, shape = Shape.Cylinder, hotkey = "T", description = "A struck note that carries. Defends what the fields hold." });
            f.buildMenu.AddRange(new[] { "quietfold", "sounding_post", "tenter", "belfry", "knell" });

            f.Unit("carder").ability = new AbilityDef { kind = AbilityKind.Mend, name = "Darning", hotkey = "D", targeting = AbilityTargeting.Friendly, cooldown = 18f, flux = 25, range = 4f, amount = 60f, duration = 6f, description = "Darns 60 health back into a friendly unit or structure over 6 seconds." };
            f.commander = new UnitDef { id = "cantor", isCommander = true, model = "Models/Thornwild/Cactoro", modelTint = SeamkinShade, name = "The Cantor of Nine Silences", role = UnitRole.Heavy, supply = 0, hp = 380, armor = 1, armorType = ArmorType.Armored, speed = 3.2f, damage = 11, range = 6f, cooldown = 1f, radius = 0.6f, vision = 12, shape = Shape.Capsule, scale = new Vector3(0.95f, 0.75f, 0.95f), description = "Leads the squad. Your army follows the Cantor, who comes back to the Quietfold after falling.",
                ability = new AbilityDef { kind = AbilityKind.Mend, name = "Undertone", hotkey = CommanderRules.AbilityHotkey, targeting = AbilityTargeting.Friendly, cooldown = 24f, range = 6f, amount = 120f, duration = 6f, description = "Sings a friendly unit or structure whole: 120 health back over 6 seconds." } };
            // Dissonance slows (was 18 damage; balance round 5; like any hit it still deals the 0.5 minimum): a free opening volley from 7 range, past the 5.5 rifles,
            // won the Easy Seamkin the first clash. With no damage and no debris ore the Easy mirrors go from 18-2 to about even.
            f.Unit("thrum").ability = new AbilityDef { kind = AbilityKind.Volley, name = "Dissonance", hotkey = "D", targeting = AbilityTargeting.Enemy, cooldown = 14f, flux = 25, range = 7f, amount = 0f, duration = 3f, multiplier = 0.6f, description = "A sour chord that slows the target to 60% speed for 3 seconds." };
            f.Unit("purl").ability = new AbilityDef { kind = AbilityKind.Phase, name = "Phase", hotkey = "F", targeting = AbilityTargeting.Point, cooldown = 14f, range = 9f, duration = 2.5f, multiplier = 1.5f, description = "Slips into the Seam for 2.5 seconds: can't be targeted and can't attack, moves half as fast again toward the chosen point (up to 9 away), then re-emerges." };
            f.Unit("bourdon").ability = new AbilityDef { kind = AbilityKind.Stomp, name = "Toll", hotkey = "G", targeting = AbilityTargeting.Instant, cooldown = 20f, flux = 50, oneCasterPerUse = true, radius = 3.5f, amount = 18f, duration = 1.2f, description = "Tolls one deep note: 18 damage to nearby enemies and stuns units for 1.2 seconds." };
            foreach (var id in new[] { "thrum", "purl" }) f.Unit(id).weaponBonus = 1f;
            f.Unit("bourdon").weaponBonus = 3f;
            f.researchAt = "belfry";
            f.weapons = new UpgradeDef { type = UpgradeType.Weapons, name = "Keener Pitch", hotkey = "Z", ore = new[] { 100, 175 }, flux = new[] { 100, 175 }, time = new[] { 40f, 55f }, description = "+1 damage per level (+3 for Bourdons) for all combat units." };
            f.armor = new UpgradeDef { type = UpgradeType.Armor, name = "Close Weave", hotkey = "X", ore = new[] { 100, 175 }, flux = new[] { 100, 175 }, time = new[] { 40f, 55f }, perLevel = 1f, description = "+1 armour per level for all combat units." };
            f.keystones = Keystones.For("seamkin", new[] {
                ("still_point", "Still Point", "Fortress: your Knells reach 1.5 further."),
                ("spinning_hall", "Spinning Hall", "Logistics: Carders bring back 10% more."),
                ("hollow_bell", "Hollow Bell", "Arsenal: your units deal 8% more damage."),
                ("swift_thread", "Swift Thread", "Mobility: your units move 8% faster.") });
            // support: no weapon; inside a field, friendly units near it fire faster
            AddSupport(f, new UnitDef { id = "chorister", model = "Models/Directorate/Astronaut_FinnTheFrog", modelTint = shade, name = "Chorister", ore = 70, flux = 50, supply = 2, buildTime = 18, hp = 70, speed = 3.4f, radius = 0.45f, vision = 9, shape = Shape.Capsule, scale = new Vector3(0.6f, 0.6f, 0.6f),
                aura = AuraKind.Tempo, auraRadius = 5f, auraAmount = 0.12f, auraFieldOnly = true, supportValue = 5f, description = "Holds the note the others play to. No weapon. Inside a field, friendly units near it fire 12% faster. Needs a Belfry." });
            f.Unit("chorister").ability = new AbilityDef { kind = AbilityKind.Swell, name = "Swell", oneCasterPerUse = true, hotkey = "O", targeting = AbilityTargeting.Instant, cooldown = 28f, radius = 6f, multiplier = 0.75f, duration = 6f, description = "Inside a field: every friendly unit within 6 fires a third faster for 6 seconds." };
            return f;
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    public enum ArmorType { Light, Armored, Structure }
    public enum ResourceType { Ore, Flux }
    public enum UnitRole { Worker, Light, Raider, Heavy }
    public enum Shape { Cube, Sphere, Capsule, Cylinder }

    public enum AbilityKind { Overclock, Dash, Anchor, Volley, Pounce, Stomp, Repair, Mend }
    /// <summary>Instant: acts on the user. Toggle: switches a mode. Point: needs a ground target. Enemy/Friendly: needs a unit or structure.</summary>
    public enum AbilityTargeting { Instant, Toggle, Point, Enemy, Friendly }
    public enum UpgradeType { Weapons = 0, Armor = 1 }

    /// <summary>
    /// One special ability. The meaning of the numbers depends on the kind:
    /// range = cast range, dash distance or (Anchor) extra attack range; amount = damage or healing
    /// (Anchor: splash fraction); duration = effect time (Anchor: deploy time; Dash/Pounce: travel time);
    /// multiplier = fire-interval factor (Overclock, Anchor) or speed factor (Volley slow); radius = area of effect.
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
        public AbilityDef ability;
        /// <summary>Extra damage per weapons research level (0 for workers).</summary>
        public float weaponBonus;
        public bool IsWorker => role == UnitRole.Worker;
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
        public bool regenerates;          // trait: everything slowly heals out of combat
        public float regenDelay = 8f;     // seconds without taking damage before regeneration starts
        public float regenPercent = 0.01f; // share of maximum health restored per second
        public float regenFlat;           // health restored per second on top of the share
        public float turretRangeBonus;    // trait: longer turret range
        public string worker, hq, supply, barracks, foundry, turret;
        public Dictionary<string, UnitDef> units = new Dictionary<string, UnitDef>();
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

    /// <summary>The two original placeholder factions for phase 1. Names and stats are first drafts.</summary>
    public static class Factions
    {
        static FactionDef directorate, thornwild;

        public static FactionDef Directorate => directorate ??= BuildDirectorate();
        public static FactionDef Thornwild => thornwild ??= BuildThornwild();
        public static FactionDef[] All => new[] { Directorate, Thornwild };

        static void Add(FactionDef f, UnitDef u) => f.units[u.id] = u;
        static void Add(FactionDef f, BuildingDef b) => f.buildings[b.id] = b;

        static FactionDef BuildDirectorate()
        {
            var f = new FactionDef
            {
                id = "directorate", name = "Directorate", color = new Color(0.25f, 0.55f, 1f),
                tagline = "Disciplined colonists with tough machines.",
                traitText = "Turrets reach 2 further.",
                turretRangeBonus = 2f,
                worker = "rigger", hq = "command_hub", supply = "habitat", barracks = "barracks", foundry = "foundry", turret = "sentry",
            };
            Add(f, new UnitDef { id = "rigger", model = "Models/Directorate/Rover_Round", name = "Rigger", role = UnitRole.Worker, ore = 50, buildTime = 10, hp = 40, speed = 3.6f, damage = 4, range = 1.2f, cooldown = 1.2f, shape = Shape.Capsule, scale = new Vector3(0.6f, 0.45f, 0.6f), hotkey = "Q", description = "Gathers ore and flux, builds structures." });
            Add(f, new UnitDef { id = "trooper", model = "Models/Directorate/Astronaut_FinnTheFrog", name = "Trooper", role = UnitRole.Light, ore = 50, buildTime = 14, hp = 50, speed = 3.4f, damage = 6, range = 5.5f, cooldown = 0.8f, vision = 9, shape = Shape.Capsule, scale = new Vector3(0.7f, 0.55f, 0.7f), hotkey = "Q", description = "Cheap ranged infantry." });
            Add(f, new UnitDef { id = "lancer", model = "Models/Kenney/craft_speederA", name = "Lancer", role = UnitRole.Raider, ore = 75, buildTime = 16, hp = 60, speed = 5.2f, damage = 7, range = 3f, cooldown = 0.9f, hasBonus = true, bonusDamage = 6, bonusVs = ArmorType.Light, radius = 0.5f, vision = 10, shape = Shape.Cube, scale = new Vector3(0.9f, 0.45f, 1.2f), hotkey = "W", description = "Fast raider. Bonus damage against light targets." });
            Add(f, new UnitDef { id = "bastion", model = "Models/Directorate/Mech_FinnTheFrog", name = "Bastion", role = UnitRole.Heavy, ore = 140, flux = 60, supply = 3, buildTime = 26, hp = 220, armor = 2, armorType = ArmorType.Armored, speed = 2.6f, damage = 18, range = 6.5f, cooldown = 1.8f, hasBonus = true, bonusDamage = 12, bonusVs = ArmorType.Armored, radius = 0.8f, vision = 10, shape = Shape.Cube, scale = new Vector3(1.5f, 1.1f, 1.5f), hotkey = "Q", description = "Heavy walker. Bonus damage against armored targets." });

            Add(f, new BuildingDef { id = "command_hub", model = "Models/Kenney/hangar_largeA", name = "Command Hub", ore = 400, buildTime = 60, hp = 1500, size = 4, supplyProvided = 12, dropOff = true, trains = { "rigger" }, height = 2.4f, hotkey = "Q", description = "Main base. Trains Riggers and receives resources." });
            Add(f, new BuildingDef { id = "habitat", model = "Models/Kenney/hangar_roundGlass", name = "Habitat", ore = 100, buildTime = 20, hp = 400, size = 2, supplyProvided = 8, height = 1.2f, hotkey = "W", description = "Adds 8 supply." });
            Add(f, new BuildingDef { id = "barracks", model = "Models/Kenney/hangar_smallA", name = "Barracks", ore = 150, buildTime = 40, hp = 1000, size = 3, trains = { "trooper", "lancer" }, height = 1.8f, hotkey = "E", description = "Trains Troopers and Lancers." });
            Add(f, new BuildingDef { id = "foundry", model = "Models/Kenney/machine_generatorLarge", name = "Foundry", ore = 150, flux = 100, buildTime = 45, hp = 1100, size = 3, trains = { "bastion" }, requires = "barracks", height = 2.2f, hotkey = "R", description = "Trains Bastions. Needs a Barracks." });
            Add(f, new BuildingDef { id = "sentry", model = "Models/Kenney/turret_double", name = "Sentry Turret", ore = 100, buildTime = 25, hp = 350, size = 2, damage = 10, range = 7f, cooldown = 0.9f, height = 2f, shape = Shape.Cylinder, hotkey = "T", description = "Defensive turret." });
            f.buildMenu.AddRange(new[] { "command_hub", "habitat", "barracks", "foundry", "sentry" });

            // abilities: D light, F raider, G heavy (D for the worker, which never shares the card with them)
            f.Unit("rigger").ability = new AbilityDef { kind = AbilityKind.Repair, name = "Field Repair", hotkey = "D", targeting = AbilityTargeting.Friendly, cooldown = 20f, flux = 25, range = 3f, amount = 60f, description = "Instantly restores 60 health to a friendly unit or structure." };
            f.Unit("trooper").ability = new AbilityDef { kind = AbilityKind.Overclock, name = "Overclock", hotkey = "D", targeting = AbilityTargeting.Instant, cooldown = 18f, hpCost = 8f, duration = 6f, multiplier = 0.5f, description = "Fires twice as fast for 6 seconds. Costs 8 health." };
            f.Unit("lancer").ability = new AbilityDef { kind = AbilityKind.Dash, name = "Surge Dash", hotkey = "F", targeting = AbilityTargeting.Point, cooldown = 12f, range = 7f, duration = 0.25f, description = "Bursts up to 7 forward toward the chosen point." };
            f.Unit("bastion").ability = new AbilityDef { kind = AbilityKind.Anchor, name = "Anchor", hotkey = "G", targeting = AbilityTargeting.Toggle, cooldown = 3f, range = 3.5f, radius = 1.8f, amount = 0.35f, duration = 1.2f, multiplier = 1.25f, description = "Locks down: cannot move, +3.5 range and shots splash a third of their damage nearby. Toggle." };
            foreach (var id in new[] { "trooper", "lancer" }) f.Unit(id).weaponBonus = 1f;
            f.Unit("bastion").weaponBonus = 3f;
            f.researchAt = "foundry";
            f.weapons = new UpgradeDef { type = UpgradeType.Weapons, name = "Kinetic Rounds", hotkey = "Z", ore = new[] { 100, 175 }, flux = new[] { 100, 175 }, time = new[] { 40f, 55f }, description = "+1 damage per level (+3 for Bastions) for all combat units." };
            f.armor = new UpgradeDef { type = UpgradeType.Armor, name = "Composite Plating", hotkey = "X", ore = new[] { 100, 175 }, flux = new[] { 100, 175 }, time = new[] { 40f, 55f }, perLevel = 1f, description = "+1 armour per level for all combat units." };
            return f;
        }

        static FactionDef BuildThornwild()
        {
            var f = new FactionDef
            {
                id = "thornwild", name = "Thornwild", color = new Color(0.95f, 0.35f, 0.25f),
                tagline = "A living swarm that heals itself.",
                traitText = "Units and structures regenerate out of combat.",
                regenerates = true, regenDelay = 8f, regenPercent = 0.01f, regenFlat = 0f,
                worker = "tender", hq = "heartmound", supply = "spore_sac", barracks = "brood_pit", foundry = "sinew_den", turret = "thornspire",
            };
            Add(f, new UnitDef { id = "tender", model = "Models/Thornwild/GreenBlob", name = "Tender", role = UnitRole.Worker, ore = 50, buildTime = 10, hp = 40, speed = 3.7f, damage = 4, range = 1.2f, cooldown = 1.2f, shape = Shape.Sphere, scale = new Vector3(0.6f, 0.5f, 0.6f), hotkey = "Q", description = "Gathers ore and flux, grows structures." });
            Add(f, new UnitDef { id = "spiner", model = "Models/Thornwild/Cactoro", name = "Spiner", role = UnitRole.Light, ore = 40, buildTime = 14, hp = 32, speed = 3.6f, damage = 5, range = 5.5f, cooldown = 0.8f, vision = 9, shape = Shape.Sphere, scale = new Vector3(0.65f, 0.65f, 0.65f), hotkey = "Q", description = "Cheap ranged creature." });
            Add(f, new UnitDef { id = "ravager", model = "Models/Thornwild/Dino", name = "Ravager", role = UnitRole.Raider, ore = 70, buildTime = 14, hp = 62, armor = 1, speed = 4.8f, damage = 8, range = 1.3f, cooldown = 0.8f, hasBonus = true, bonusDamage = 3, bonusVs = ArmorType.Light, radius = 0.5f, vision = 9, shape = Shape.Capsule, scale = new Vector3(0.9f, 0.5f, 0.9f), hotkey = "W", description = "Fast melee hunter. Bonus damage against light targets." });
            Add(f, new UnitDef { id = "behemoth", model = "Models/Thornwild/GreenSpikyBlob", name = "Behemoth", role = UnitRole.Heavy, ore = 175, flux = 100, supply = 3, buildTime = 28, hp = 320, armor = 1, armorType = ArmorType.Armored, speed = 2.8f, damage = 24, range = 1.8f, cooldown = 1.4f, hasBonus = true, bonusDamage = 10, bonusVs = ArmorType.Armored, radius = 0.9f, vision = 9, shape = Shape.Sphere, scale = new Vector3(1.8f, 1.3f, 1.8f), hotkey = "Q", description = "Huge melee beast. Bonus damage against armored targets." });

            Add(f, new BuildingDef { id = "heartmound", model = "Models/Kenney/mushroom_redGroup", name = "Heartmound", ore = 400, buildTime = 60, hp = 1400, size = 4, supplyProvided = 12, dropOff = true, trains = { "tender" }, height = 2.2f, shape = Shape.Sphere, hotkey = "Q", description = "Main base. Grows Tenders and receives resources." });
            Add(f, new BuildingDef { id = "spore_sac", model = "Models/Kenney/mushroom_tanTall", name = "Spore Sac", ore = 100, buildTime = 20, hp = 350, size = 2, supplyProvided = 8, height = 1.4f, shape = Shape.Sphere, hotkey = "W", description = "Adds 8 supply." });
            Add(f, new BuildingDef { id = "brood_pit", model = "Models/Kenney/stump_squareDetailedWide", name = "Brood Pit", ore = 150, buildTime = 40, hp = 950, size = 3, trains = { "spiner", "ravager" }, height = 1.5f, shape = Shape.Cylinder, hotkey = "E", description = "Grows Spiners and Ravagers." });
            Add(f, new BuildingDef { id = "sinew_den", model = "Models/Kenney/stump_oldTall", name = "Sinew Den", ore = 150, flux = 100, buildTime = 45, hp = 1050, size = 3, trains = { "behemoth" }, requires = "brood_pit", height = 2f, shape = Shape.Cylinder, hotkey = "R", description = "Grows Behemoths. Needs a Brood Pit." });
            Add(f, new BuildingDef { id = "thornspire", model = "Models/Kenney/cactus_tall", name = "Thornspire", ore = 100, buildTime = 25, hp = 400, size = 2, damage = 10, range = 6.5f, cooldown = 0.9f, height = 2.4f, shape = Shape.Cylinder, hotkey = "T", description = "Defensive spire." });
            f.buildMenu.AddRange(new[] { "heartmound", "spore_sac", "brood_pit", "sinew_den", "thornspire" });

            f.Unit("tender").ability = new AbilityDef { kind = AbilityKind.Mend, name = "Mend", hotkey = "D", targeting = AbilityTargeting.Friendly, cooldown = 18f, flux = 25, range = 4f, amount = 80f, duration = 6f, description = "Regrows 80 health on a friendly unit or structure over 6 seconds." };
            f.Unit("spiner").ability = new AbilityDef { kind = AbilityKind.Volley, name = "Barbed Volley", hotkey = "D", targeting = AbilityTargeting.Enemy, cooldown = 15f, flux = 25, range = 7f, amount = 22f, duration = 4f, multiplier = 0.5f, description = "One heavy barb for 22 damage that halves the target's speed for 4 seconds." };
            f.Unit("ravager").ability = new AbilityDef { kind = AbilityKind.Pounce, name = "Pounce", hotkey = "F", targeting = AbilityTargeting.Enemy, cooldown = 12f, range = 6f, amount = 15f, duration = 0.35f, description = "Leaps onto an enemy up to 6 away and strikes for 15 extra damage." };
            f.Unit("behemoth").ability = new AbilityDef { kind = AbilityKind.Stomp, name = "Quake Stomp", hotkey = "G", targeting = AbilityTargeting.Instant, cooldown = 20f, flux = 50, oneCasterPerUse = true, radius = 3.5f, amount = 20f, duration = 1.5f, description = "Shakes the ground: 20 damage to nearby enemies and stuns units for 1.5 seconds." };
            foreach (var id in new[] { "spiner", "ravager" }) f.Unit(id).weaponBonus = 1f;
            f.Unit("behemoth").weaponBonus = 3f;
            f.researchAt = "sinew_den";
            f.weapons = new UpgradeDef { type = UpgradeType.Weapons, name = "Honed Thorns", hotkey = "Z", ore = new[] { 100, 175 }, flux = new[] { 100, 175 }, time = new[] { 40f, 55f }, description = "+1 damage per level (+3 for Behemoths) for all combat creatures." };
            f.armor = new UpgradeDef { type = UpgradeType.Armor, name = "Thick Hide", hotkey = "X", ore = new[] { 100, 175 }, flux = new[] { 100, 175 }, time = new[] { 40f, 55f }, perLevel = 1f, description = "+1 armour per level for all combat creatures." };
            return f;
        }
    }
}

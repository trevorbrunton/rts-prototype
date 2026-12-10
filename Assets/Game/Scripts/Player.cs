using UnityEngine;

namespace RTS
{
    public class Player
    {
        public int id;
        /// <summary>
        /// Players on the same team are allies: they don't target or hurt each other. Each player starts on a team of its own
        /// (its id), so a plain two-player match is unchanged; a mission puts allies on one team (chapter 4, Crossed Wires).
        /// </summary>
        public int team;
        public string name;
        public FactionDef faction;
        public Color color;
        public bool isHuman;
        public float ore, flux;
        public int supplyUsed, supplyCap;
        /// <summary>Most combat units this player may field and queue (0: no cap). See ArmyRules.</summary>
        public int armyCap;
        /// <summary>Combat units alive plus those queued; recounted with supply every frame.</summary>
        public int armyCount;
        public float gatherMultiplier = 1f;
        /// <summary>How fast this player's buildings train (a Gauntlet boon raises it).</summary>
        public float trainSpeed = 1f;
        /// <summary>The faction's power currency (FactionPowers) and how often its power has been used this match.</summary>
        public float power;
        public int powerUses;
        /// <summary>Keystones dedicated this match (KeystoneDef ids) and tiers being dedicated now.</summary>
        public readonly System.Collections.Generic.List<string> keystones = new System.Collections.Generic.List<string>();
        public readonly System.Collections.Generic.HashSet<int> keystonePending = new System.Collections.Generic.HashSet<int>();
        // read every frame by moving units, shots and turrets: cached when keystones change (RefreshKeystones), no lookups
        public float KeystoneGather { get; private set; } = 1f;
        public float KeystoneDamage { get; private set; } = 1f;
        public float KeystoneSpeed { get; private set; } = 1f;
        public float KeystoneTurretRange { get; private set; }

        public void RefreshKeystones()
        {
            KeystoneGather = Keystones.Has(this, KeystoneEffect.Gather) ? Keystones.GatherBonus : 1f;
            KeystoneDamage = Keystones.Has(this, KeystoneEffect.Damage) ? Keystones.DamageBonus : 1f;
            KeystoneSpeed = Keystones.Has(this, KeystoneEffect.Speed) ? Keystones.SpeedBonus : 1f;
            KeystoneTurretRange = Keystones.Has(this, KeystoneEffect.TurretRange) ? Keystones.TurretRangeBonus : 0f;
        }

        // research, indexed by UpgradeType
        public readonly int[] upgradeLevel = new int[2];
        public readonly bool[] researching = new bool[2];
        public int WeaponLevel => upgradeLevel[(int)UpgradeType.Weapons];
        public int ArmorLevel => upgradeLevel[(int)UpgradeType.Armor];
        public int Level(UpgradeType t) => upgradeLevel[(int)t];

        // stats for the end screen
        public int unitsBuilt, unitsLost, kills;
        /// <summary>Units trained per type id, for self-play reports.</summary>
        public readonly System.Collections.Generic.Dictionary<string, int> builtByType = new System.Collections.Generic.Dictionary<string, int>();
        public float oreGathered, fluxGathered;
        /// <summary>Ore stripped from enemy wrecks (the Drift's salvage trait).</summary>
        public float salvaged;
        /// <summary>Ore turned out of lattice debris by Sounding Posts (the Seamkin). Kept apart from oreGathered, which is mined ore.</summary>
        public float oreFromDebris;

        public const int MaxSupply = 100;

        public Player(int id, string name, FactionDef faction, Color color, bool isHuman)
        {
            this.id = id; team = id; this.name = name; this.faction = faction; this.color = color; this.isHuman = isHuman;
        }

        public bool CanAfford(int o, int f) => ore >= o && flux >= f;
        public void Spend(int o, int f) { ore -= o; flux -= f; }
        public void Refund(int o, int f) { ore += o; flux += f; }
        public int SupplyLimit => Mathf.Min(supplyCap, MaxSupply);
        public bool HasSupplyFor(int s) => supplyUsed + s <= SupplyLimit;
        public bool HasArmyRoomFor(UnitDef u) => armyCap <= 0 || !ArmyRules.Counts(u) || armyCount < armyCap;
        /// <summary>True when the army cap is on and full (the computer then stops saving up and attacks).</summary>
        public bool ArmyCapped => armyCap > 0 && armyCount >= armyCap;
        public bool IsEnemy(Player other) => other != null && other != this && other.team != team;
        /// <summary>This player or one on its team.</summary>
        public bool IsAlly(Player other) => other != null && (other == this || other.team == team);

        FactionDef fieldsFor;
        bool hasFields;
        /// <summary>Whether this player's faction projects resonance fields (looked up once per faction).</summary>
        public bool HasFields
        {
            get
            {
                if (fieldsFor != faction) { fieldsFor = faction; hasFields = FieldRules.HasFields(faction); }
                return hasFields;
            }
        }
    }
}

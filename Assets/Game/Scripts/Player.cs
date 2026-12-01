using UnityEngine;

namespace RTS
{
    public class Player
    {
        public int id;
        public string name;
        public FactionDef faction;
        public Color color;
        public bool isHuman;
        public float ore, flux;
        public int supplyUsed, supplyCap;
        public float gatherMultiplier = 1f;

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
            this.id = id; this.name = name; this.faction = faction; this.color = color; this.isHuman = isHuman;
        }

        public bool CanAfford(int o, int f) => ore >= o && flux >= f;
        public void Spend(int o, int f) { ore -= o; flux -= f; }
        public void Refund(int o, int f) { ore += o; flux += f; }
        public int SupplyLimit => Mathf.Min(supplyCap, MaxSupply);
        public bool HasSupplyFor(int s) => supplyUsed + s <= SupplyLimit;
        public bool IsEnemy(Player other) => other != null && other != this;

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

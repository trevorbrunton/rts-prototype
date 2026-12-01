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

        // stats for the end screen
        public int unitsBuilt, unitsLost, kills;
        public float oreGathered, fluxGathered;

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
    }
}

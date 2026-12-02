using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    /// <summary>
    /// What the home ship does (Stardew report B and C, Civ report H): two bays repaired with salvage, the relight
    /// manifest for chapter 1's gate (with the Authority shortcut that adds Seam Damage), and chapter 1's sector map,
    /// each win claiming a sector with a lasting bonus. Every perk is small (5 to 10%) and applies only to the player
    /// in campaign missions, so self-play and balance rounds never see them.
    /// </summary>
    public static class ShipRules
    {
        public struct Bay { public string id, name, perk; public int cost; }
        public struct Manifest { public string id, gate, service; public (string id, int n)[] needs; }
        public struct Sector { public string name, bonus; public int mission; }
        /// <summary>Starting ore and flux are shares of what the mission gives (so a bonus is never more than 10%).</summary>
        public struct Perks { public float health, gather, sight, oreShare, fluxShare; public int extraSoldiers; }

        public const float MedBayHealth = 1.08f;
        /// <summary>The one perk that isn't a percentage: the report names "one extra starting unit" for the hangar.</summary>
        public const int HangarExtraSoldiers = 1;
        public const float RelayGather = 1.05f;
        public const int AuthorityPrice = 300;
        /// <summary>The most any one percentage edge may reach, with every ship and crew perk on it stacked (ship design rules).</summary>
        public const float MaxPerk = 1.1f;

        /// <summary>Starting flux share with the sector and the Ledger's bond stacked, held to <see cref="MaxPerk"/>.</summary>
        public static float StartingFlux(Perks ship, Crew.Perks crew) => Mathf.Min(MaxPerk, ship.fluxShare * crew.fluxShare);

        /// <summary>
        /// The chapter's loop on the ring map is done: every sector claimed. The ship page says so, a clear point to stop
        /// (ship design rules: each loop ends at a clear stopping point).
        /// </summary>
        public static bool LoopComplete(CampaignProgress p, int chapter)
        {
            var s = SectorsFor(chapter);
            return s.Count > 0 && s.TrueForAll(x => Claimed(p, x));
        }

        public static readonly Bay[] Bays =
        {
            new Bay { id = "med_bay", name = "Med bay", cost = 120, perk = "Your starting units have 8% more health." },
            new Bay { id = "hangar", name = "Hangar", cost = 160, perk = "One extra soldier waits at your base when a mission starts." },
        };

        public static readonly Manifest Gate7 = new Manifest
        {
            id = "gate7", gate = "Gate 7", service = "Gate 7 relay: your workers bring back 5% more in campaign missions.",
            needs = new[] { ("lamp_glass", 2), ("anchor_bolt", 2), ("signal_coil", 1), ("lattice_shard", 1) },
        };

        public static bool RepairBay(ShipLog log, string id, out string why)
        {
            why = null;
            int i = System.Array.FindIndex(Bays, b => b.id == id);
            if (i < 0) { why = "No such bay."; return false; }
            if (log.bays.Contains(id)) { why = Bays[i].name + " is already repaired."; return false; }
            if (log.salvage < Bays[i].cost) { why = "Needs " + Bays[i].cost + " salvage (you have " + log.salvage + ")."; return false; }
            log.salvage -= Bays[i].cost;
            log.bays.Add(id);
            return true;
        }

        public static bool Relit(ShipLog log, Manifest m) => log.manifests.Contains(m.id);

        public static bool CanHandIn(ShipLog log, Manifest m)
        {
            if (Relit(log, m)) return false;
            foreach (var (id, n) in m.needs) if (log.Count(id) < n) return false;
            return true;
        }

        /// <summary>Hands in the manifest's items (all or nothing) and relights the gate's service.</summary>
        public static bool HandIn(ShipLog log, Manifest m, out string why)
        {
            why = null;
            if (Relit(log, m)) { why = m.gate + " is already relit."; return false; }
            if (!CanHandIn(log, m)) { why = "The manifest isn't complete yet."; return false; }
            foreach (var (id, n) in m.needs) log.Take(id, n);
            log.manifests.Add(m.id);
            return true;
        }

        /// <summary>The Authority contract: the service for salvage instead of items, at the cost of one Seam Damage.</summary>
        public static bool BuyWithAuthority(ShipLog log, Manifest m, out string why)
        {
            why = null;
            if (Relit(log, m)) { why = m.gate + " is already relit."; return false; }
            if (log.salvage < AuthorityPrice) { why = "The Authority wants " + AuthorityPrice + " salvage."; return false; }
            log.salvage -= AuthorityPrice;
            log.seamDamage++;
            log.manifests.Add(m.id);
            log.bought.Add(m.id);
            return true;
        }

        /// <summary>A chapter's sectors: one per mission, claimed by winning it (chapter 1 only in this prototype).</summary>
        public static List<Sector> SectorsFor(int chapter)
        {
            var list = new List<Sector>();
            if (chapter != 1) return list;
            string[] names = { "Ashfall flats", "Gate approach", "Gate 7 core" };
            string[] bonus = { "Missions start with 10% more ore.", "Starting units see 5% further.", "Missions start with 10% more flux." };
            int k = 0;
            for (int i = 0; i < CampaignDefs.Missions.Count && k < names.Length; i++)
                if (CampaignDefs.Missions[i].chapter == 1) { list.Add(new Sector { name = names[k], bonus = bonus[k], mission = i }); k++; }
            return list;
        }

        public static bool Claimed(CampaignProgress p, Sector s) => p.IsCompleted(s.mission);

        public static Perks PerksFor(ShipLog log, CampaignProgress p)
        {
            var k = new Perks { health = 1f, gather = 1f, sight = 1f, oreShare = 1f, fluxShare = 1f };
            if (log.bays.Contains("med_bay")) k.health = MedBayHealth;
            if (log.bays.Contains("hangar")) k.extraSoldiers = HangarExtraSoldiers;
            if (Relit(log, Gate7)) k.gather = RelayGather;
            var sectors = SectorsFor(1);
            if (sectors.Count > 0 && Claimed(p, sectors[0])) k.oreShare = 1.1f;
            if (sectors.Count > 1 && Claimed(p, sectors[1])) k.sight = 1.05f;
            if (sectors.Count > 2 && Claimed(p, sectors[2])) k.fluxShare = 1.1f;
            return k;
        }
    }
}

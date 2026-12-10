using System;
using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    [Serializable] public class ItemStack { public string id; public int count; }

    /// <summary>
    /// Everything kept aboard the home ship between missions (Stardew report): salvage, items found in missions,
    /// repaired bays, relit manifests, claimed sectors. Kept in ship.json beside the campaign progress. Timers count
    /// missions played, never real hours, and nothing decays while the player is away.
    /// </summary>
    [Serializable]
    public class ShipLog
    {
        public const int CurrentVersion = 1;
        public int version = CurrentVersion;
        public int missionsPlayed, salvage, seamDamage;
        public List<ItemStack> items = new List<ItemStack>();
        public List<string> bays = new List<string>(), manifests = new List<string>(), bought = new List<string>(), sectors = new List<string>();
        public List<CrewBond> crew = new List<CrewBond>();

        public int Count(string id) { var s = items.Find(x => x.id == id); return s != null ? s.count : 0; }

        public void Add(string id, int n)
        {
            if (n <= 0) return;
            var s = items.Find(x => x.id == id);
            if (s == null) items.Add(new ItemStack { id = id, count = n }); else s.count += n;
        }

        /// <summary>Takes n of an item if there are that many; otherwise takes nothing and returns false.</summary>
        public bool Take(string id, int n)
        {
            var s = items.Find(x => x.id == id);
            if (s == null || s.count < n) return false;
            s.count -= n;
            if (s.count == 0) items.Remove(s);
            return true;
        }

        public static string ToJson(ShipLog l) => JsonUtility.ToJson(l, true);

        /// <summary>Blank text is a fresh log (no file yet); unreadable text or another version is an error.</summary>
        public static ShipLog FromJson(string json, out string error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(json)) return new ShipLog();
            try
            {
                var l = JsonUtility.FromJson<ShipLog>(json);
                if (l == null) { error = "The ship log is empty."; return null; }
                if (l.version != CurrentVersion) { error = "The ship log is version " + l.version + "; this build reads " + CurrentVersion + "."; return null; }
                l.items ??= new List<ItemStack>(); l.bays ??= new List<string>(); l.manifests ??= new List<string>(); l.bought ??= new List<string>(); l.sectors ??= new List<string>(); l.crew ??= new List<CrewBond>(); foreach (var c in l.crew) c.giftAt ??= new List<int>();
                return l;
            }
            catch (Exception e) { error = "The ship log could not be read (" + e.Message + ")."; return null; }
        }
    }

    /// <summary>Things found in missions. Names and lore only; what they do is in the manifests that need them.</summary>
    public static class ShipItems
    {
        static readonly Dictionary<string, (string name, string about)> defs = new Dictionary<string, (string, string)>
        {
            { "lamp_glass", ("Lamp glass", "A cracked lens from a gate lamp. Lamps are what the Lamplighter tends.") },
            { "anchor_bolt", ("Anchor bolt", "A Compact anchor bolt, still threaded. Gate frames need dozens.") },
            { "signal_coil", ("Signal coil", "Copper wound by hand. It still hums when you hold it near a gate.") },
            { "lattice_shard", ("Lattice shard", "A sliver of gate lattice. It glows faintly when no one is looking.") },
            { "gate_log_page", ("Gate log page", "A page torn from a gate log. The dates don't add up.") },
            // keepsakes: gifts for the crew (Crew.cs)
            { "old_photo", ("Old photo", "A gate crew squinting into a sun that isn't Ashfall's.") },
            { "tally_stick", ("Tally stick", "Notched by someone counting days, or debts.") },
            { "music_box", ("Music box", "It plays four notes, then stops, then plays them again.") },
            { "drift_charm", ("Drift charm", "Braided wire and a washer. Drift crews wear them for luck.") },
            { "seam_bell", ("Seam bell", "A tiny bell that rings a beat after you shake it.") },
        };

        public static bool Exists(string id) => defs.ContainsKey(id);
        public static string Name(string id) => defs.TryGetValue(id, out var d) ? d.name : id;
        public static string About(string id) => defs.TryGetValue(id, out var d) ? d.about : "";
        public static IEnumerable<string> All => defs.Keys;
    }

    /// <summary>What came home from one mission.</summary>
    public struct Tally
    {
        public bool won;
        public int salvage;
        public List<(string id, int n)> items;
        /// <summary>One reactive crew line.</summary>
        public string line;
    }

    /// <summary>The homecoming tally (Stardew report, feature A): salvage and items from a mission, won or lost.</summary>
    public static class Homecoming
    {
        public const int KillCap = 70;

        static readonly Dictionary<string, (string[] win, string[] loss)> drops = new Dictionary<string, (string[], string[])>
        {
            { "landfall", (new[] { "lamp_glass", "anchor_bolt", "old_photo" }, new[] { "anchor_bolt" }) },
            { "hold_the_line", (new[] { "signal_coil", "anchor_bolt", "lamp_glass", "tally_stick" }, new[] { "signal_coil" }) },
            { "first_light", (new[] { "lattice_shard", "lamp_glass", "music_box" }, new[] { "lamp_glass" }) },
            { "cold_salvage", (new[] { "lattice_shard", "gate_log_page", "drift_charm" }, new[] { "gate_log_page" }) },
            { "under_gate_3", (new[] { "lattice_shard", "signal_coil", "seam_bell" }, new[] { "lattice_shard" }) },
            { "handshake", (new[] { "signal_coil", "drift_charm", "tally_stick" }, new[] { "signal_coil" }) },
            { "borrowed_hulls", (new[] { "anchor_bolt", "gate_log_page", "drift_charm" }, new[] { "anchor_bolt" }) },
            { "crossed_wires", (new[] { "seam_bell", "gate_log_page", "tally_stick" }, new[] { "seam_bell" }) },
        };

        public static bool HasDrops(string missionId) => drops.ContainsKey(missionId);

        /// <param name="replay">A win of a mission already won: half the salvage and only the mission's keepsake (the gate parts came
        /// home the first time), so crew bonds can keep growing on replays.</param>
        public static Tally For(MissionDef m, bool won, int kills, bool replay = false)
        {
            int k = Mathf.Clamp(kills, 0, KillCap);
            var t = new Tally { won = won, salvage = won ? 60 + k * 2 : 20 + k / 2, items = new List<(string, int)>() };
            if (won && replay)
            {
                t.salvage /= 2;
                if (m != null && drops.TryGetValue(m.id, out var rd))
                    foreach (var id in rd.win) if (System.Array.IndexOf(Crew.Keepsakes, id) >= 0) t.items.Add((id, 1));
            }
            else if (m != null && drops.TryGetValue(m.id, out var d))
                foreach (var id in won ? d.win : d.loss) t.items.Add((id, 1));
            else t.items.Add(("anchor_bolt", 1));   // a mission without its own list still brings something home
            t.line = won ? "Varga: \"Good haul. The Lamplighter will put every piece of it to use.\""
                         : "Mbeki: \"We lost the ground, not the night. We kept what we could carry.\"";
            return t;
        }

        /// <summary>The tally with the crew's salvage perk (Pike's bond) applied.</summary>
        public static Tally WithCrew(Tally t, ShipLog log)
        {
            t.salvage = Mathf.RoundToInt(t.salvage * Crew.PerksFor(log).salvage);
            return t;
        }

        public static void Apply(ShipLog log, Tally t)
        {
            log.missionsPlayed++;
            log.salvage += t.salvage;
            foreach (var (id, n) in t.items) log.Add(id, n);
        }
    }
}

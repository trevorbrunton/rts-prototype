using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    public enum Medal { None, Bronze, Silver, Gold }
    public enum DrillGoal { Workers, Soldiers, ClearCamp }

    public sealed class DrillDef
    {
        public string id, name, goal;
        public DrillGoal kind;
        public int target;
        /// <summary>Medal times in seconds: at or under gold, silver, bronze; over bronze is no medal (and the drill ends).</summary>
        public float gold, silver, bronze;
    }

    /// <summary>
    /// Medal drills (AoE report, idea 3; AoE IV's Art of War): two-to-four-minute challenges on the skirmish map with
    /// the opponent switched off, each teaching one basic and timed for bronze, silver and gold. Bests are kept per
    /// drill. They also make fixed benchmarks for tuning.
    /// </summary>
    public static class Drills
    {
        public static readonly DrillDef[] All =
        {
            new DrillDef { id = "twelve_hands", name = "Twelve Hands", kind = DrillGoal.Workers, target = 12, gold = 110f, silver = 140f, bronze = 180f,
                           goal = "Have 12 workers. Keep the main base training and build supply before you run out." },
            new DrillDef { id = "first_squad", name = "First Squad", kind = DrillGoal.Soldiers, target = 6, gold = 150f, silver = 180f, bronze = 240f,
                           goal = "Have 6 soldiers. Build a barracks early and keep your workers mining." },
            new DrillDef { id = "clear_the_camp", name = "Clear the Camp", kind = DrillGoal.ClearCamp, gold = 90f, silver = 135f, bronze = 210f,
                           goal = "Destroy every structure in the enemy camp with the squad you're given. Focus the turrets." },
        };

        public static DrillDef ById(string id) => System.Array.Find(All, d => d.id == id);

        /// <summary>The medal for a time, on whole seconds (what the end screen shows).</summary>
        public static Medal MedalFor(DrillDef d, float seconds) => MedalForWhole(d, Mathf.Floor(seconds));

        static Medal MedalForWhole(DrillDef d, float seconds) =>
            seconds <= d.gold ? Medal.Gold : seconds <= d.silver ? Medal.Silver : seconds <= d.bronze ? Medal.Bronze : Medal.None;

        public static string Name(Medal m) => m == Medal.None ? "no medal" : m.ToString().ToLowerInvariant();

        /// <summary>Where best medals are kept: PlayerPrefs in the game, a dictionary in tests.</summary>
        public interface IMedalStore { bool TryGet(string key, out int value); void Set(string key, int value); }

        public sealed class DictionaryStore : IMedalStore
        {
            readonly Dictionary<string, int> d = new Dictionary<string, int>();
            public bool TryGet(string key, out int value) => d.TryGetValue(key, out value);
            public void Set(string key, int value) => d[key] = value;
        }

        sealed class PrefsStore : IMedalStore
        {
            public bool TryGet(string key, out int value) { value = PlayerPrefs.GetInt(key, 0); return PlayerPrefs.HasKey(key); }
            public void Set(string key, int value) { PlayerPrefs.SetInt(key, value); PlayerPrefs.Save(); }
        }

        /// <summary>Bests are kept per drill and faction: a drill plays differently with each.</summary>
        static string Key(DrillDef d, string faction) => "drill_" + d.id + (string.IsNullOrEmpty(faction) ? "" : "_" + faction);

        public static Medal Best(IMedalStore store, DrillDef d, string faction = null) => store.TryGet(Key(d, faction), out var v) ? (Medal)v : Medal.None;

        /// <summary>Keeps the better medal; true if this run beat the best.</summary>
        public static bool Record(IMedalStore store, DrillDef d, Medal m, string faction = null)
        {
            if (m <= Best(store, d, faction)) return false;
            store.Set(Key(d, faction), (int)m);
            return true;
        }

        public static IMedalStore Store = new PrefsStore();
    }
}

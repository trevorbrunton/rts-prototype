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

        public static Medal MedalFor(DrillDef d, float seconds) =>
            seconds <= d.gold ? Medal.Gold : seconds <= d.silver ? Medal.Silver : seconds <= d.bronze ? Medal.Bronze : Medal.None;

        public static string Name(Medal m) => m == Medal.None ? "no medal" : m.ToString().ToLowerInvariant();

        public static Medal Best(IDictionary<string, int> store, DrillDef d) => store.TryGetValue("drill_" + d.id, out var v) ? (Medal)v : Medal.None;

        /// <summary>Keeps the better medal; true if this run beat the best.</summary>
        public static bool Record(IDictionary<string, int> store, DrillDef d, Medal m)
        {
            if (m <= Best(store, d)) return false;
            store["drill_" + d.id] = (int)m;
            return true;
        }

        /// <summary>PlayerPrefs as a medal store (the game); tests use a dictionary.</summary>
        public sealed class Prefs : IDictionary<string, int>
        {
            public int this[string key] { get => PlayerPrefs.GetInt(key); set { PlayerPrefs.SetInt(key, value); PlayerPrefs.Save(); } }
            public bool TryGetValue(string key, out int value) { value = PlayerPrefs.GetInt(key, 0); return PlayerPrefs.HasKey(key); }
            public ICollection<string> Keys => throw new System.NotSupportedException();
            public ICollection<int> Values => throw new System.NotSupportedException();
            public int Count => 0;
            public bool IsReadOnly => false;
            public void Add(string key, int value) => this[key] = value;
            public void Add(KeyValuePair<string, int> item) => this[item.Key] = item.Value;
            public void Clear() { }
            public bool Contains(KeyValuePair<string, int> item) => TryGetValue(item.Key, out var v) && v == item.Value;
            public bool ContainsKey(string key) => PlayerPrefs.HasKey(key);
            public void CopyTo(KeyValuePair<string, int>[] array, int arrayIndex) { }
            public IEnumerator<KeyValuePair<string, int>> GetEnumerator() { yield break; }
            public bool Remove(string key) { PlayerPrefs.DeleteKey(key); return true; }
            public bool Remove(KeyValuePair<string, int> item) => Remove(item.Key);
            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        }

        public static IDictionary<string, int> Store = new Prefs();
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace RTS
{
    /// <summary>The twists a weekly mutation adds. New ones go at the end: they are saved by name.</summary>
    public enum Mutator { ThinAir, GlassHulls, RichSeams, SwarmTide, ShortFuse }

    /// <summary>What each mutator does, as numbers the game applies (pure, so they can be tested).</summary>
    public static class Mutators
    {
        static float Has(IEnumerable<Mutator> set, Mutator m, float on)
        {
            if (set != null) foreach (var x in set) if (x == m) return on;
            return 1f;
        }

        public static float VisionScale(IEnumerable<Mutator> s) => Has(s, Mutator.ThinAir, 0.7f);
        public static float HealthScale(IEnumerable<Mutator> s) => Has(s, Mutator.GlassHulls, 0.7f);
        public static float GatherScale(IEnumerable<Mutator> s) => Has(s, Mutator.RichSeams, 1.5f);
        public static float WaveSizeScale(IEnumerable<Mutator> s) => Has(s, Mutator.SwarmTide, 1.4f);
        public static float WaveIntervalScale(IEnumerable<Mutator> s) => Has(s, Mutator.ShortFuse, 0.8f);

        public static string Name(Mutator m) =>
            m == Mutator.ThinAir ? "Thin Air" : m == Mutator.GlassHulls ? "Glass Hulls" : m == Mutator.RichSeams ? "Rich Seams" :
            m == Mutator.SwarmTide ? "Swarm Tide" : "Short Fuse";

        public static string Describe(Mutator m) =>
            m == Mutator.ThinAir ? "Every unit sees 30% less far." :
            m == Mutator.GlassHulls ? "Every unit has 30% less health, on both sides." :
            m == Mutator.RichSeams ? "Your workers bring back 50% more." :
            m == Mutator.SwarmTide ? "Raid waves are 40% bigger." :
            "Raid waves come 20% sooner after each other.";
    }

    /// <summary>One week's mutation: the holdout with two mutators and its own wave count.</summary>
    public sealed class MutationDef
    {
        public string id, name;
        public Mutator[] mutators;
        public int waves = 10;
        /// <summary>Faction indexes (Factions.All) for the player and the raiders.</summary>
        public int playerFaction, raiderFaction;
    }

    /// <summary>
    /// Weekly mutations (SC2-lessons report, section 6): a 10 to 15 minute holdout with two twists, picked by ISO week so
    /// every player gets the same one. A local best score is kept per week; leaderboards come later (design only).
    /// </summary>
    public static class WeeklyMutations
    {
        public static readonly List<MutationDef> Rotation = new List<MutationDef>
        {
            new MutationDef { id = "glass_tide", name = "Glass Tide", mutators = new[] { Mutator.GlassHulls, Mutator.SwarmTide }, waves = 10, playerFaction = 0, raiderFaction = 1 },
            new MutationDef { id = "dark_harvest", name = "Dark Harvest", mutators = new[] { Mutator.ThinAir, Mutator.RichSeams }, waves = 11, playerFaction = 1, raiderFaction = 2 },
            new MutationDef { id = "quick_fuse", name = "Quick Fuse", mutators = new[] { Mutator.ShortFuse, Mutator.RichSeams }, waves = 13, playerFaction = 2, raiderFaction = 0 },
            new MutationDef { id = "blind_swarm", name = "Blind Swarm", mutators = new[] { Mutator.ThinAir, Mutator.SwarmTide }, waves = 10, playerFaction = 0, raiderFaction = 2 },
            new MutationDef { id = "brittle_rush", name = "Brittle Rush", mutators = new[] { Mutator.GlassHulls, Mutator.ShortFuse }, waves = 13, playerFaction = 1, raiderFaction = 0 },
        };

        // holdout timing (WaveDirector): the first wave at 75 s, then one every 55 s; about a minute to clear the last
        const float FirstWave = 75f, Interval = 55f, Clear = 60f;

        public static float ExpectedMinutes(MutationDef m) =>
            (FirstWave + (m.waves - 1) * Interval * Mutators.WaveIntervalScale(m.mutators) + Clear) / 60f;

        public static string WeekId(DateTime date)
        {
            int week = ISOWeek.GetWeekOfYear(date), year = ISOWeek.GetYear(date);
            return year + "-W" + week.ToString("00");
        }

        /// <summary>The mutation for the week holding this date (by the count of weeks since 2026-W01).</summary>
        public static MutationDef ForDate(DateTime date)
        {
            var start = ISOWeek.ToDateTime(2026, 1, DayOfWeek.Monday);
            int weeks = (int)Math.Floor((ISOWeek.ToDateTime(ISOWeek.GetYear(date), ISOWeek.GetWeekOfYear(date), DayOfWeek.Monday) - start).TotalDays / 7.0);
            int i = ((weeks % Rotation.Count) + Rotation.Count) % Rotation.Count;
            return Rotation[i];
        }

        public static MutationDef ById(string id) => Rotation.Find(m => m.id == id);

        /// <summary>
        /// A win beats any loss; then a faster win, or a longer stand; kills only break ties (capped below one second's
        /// worth). Every loss scores under 1,000,000 and every win over it.
        /// </summary>
        public static int Score(bool won, float seconds, int kills)
        {
            int secs = Mathf.Clamp(Mathf.RoundToInt(seconds), 0, 9999), k = Mathf.Clamp(kills, 0, 99);
            return won ? 2000000 - secs * 100 + k : secs * 100 + k;
        }

        /// <summary>Bests are kept per week and mutation, so a rotation change mid-week can't mix two mutations' scores.</summary>
        public static string BestSlot(string week, MutationDef m) => week + "_" + m.id;
        static string BestKey(string slot) => "mutation_best_" + slot;
        public static int Best(string slot) => PlayerPrefs.GetInt(BestKey(slot), -1);
        public static void ForgetBest(string slot) => PlayerPrefs.DeleteKey(BestKey(slot));

        /// <summary>Records a result; true if it is this week's new best on this device.</summary>
        public static bool Record(string slot, int score)
        {
            if (score <= Best(slot)) return false;
            PlayerPrefs.SetInt(BestKey(slot), score);
            PlayerPrefs.Save();
            return true;
        }
    }
}

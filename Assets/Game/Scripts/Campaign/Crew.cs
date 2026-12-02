using System;
using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    [Serializable]
    public class CrewBond
    {
        public string id;
        public int points;
        /// <summary>missionsPlayed when each recent gift was given (a rolling window of GiftWindow missions).</summary>
        public List<int> giftAt = new List<int>();
        /// <summary>The highest level whose scene has been shown.</summary>
        public int sceneSeen;
    }

    /// <summary>
    /// Crew bonds, lite (Stardew report, feature D): three crew aboard the ship, keepsakes found in missions as gifts
    /// (two per crew member every three missions played), three bond levels with a short scene each. Level 2 gives a
    /// small perk in campaign missions; level 3 marks the crew member's loyalty mission as earned (the missions
    /// themselves come with later chapters). Platonic bonds only. Likes are learned by trying.
    /// </summary>
    public static class Crew
    {
        public struct Member { public string id, name, role, loves, likes, perk; }
        public struct Perks { public float structureHealth, salvage, fluxShare; }

        public const int MaxLevel = 3, GiftsPerWindow = 2, GiftWindow = 3;
        public const int LovedPoints = 3, LikedPoints = 2, OtherPoints = 1;
        public static readonly int[] Thresholds = { 3, 7, 12 };

        public static readonly string[] Keepsakes = { "old_photo", "tally_stick", "music_box", "drift_charm", "seam_bell" };

        public static readonly Member[] All =
        {
            new Member { id = "mbeki", name = "Oren Mbeki", role = "Gatewright", loves = "old_photo", likes = "tally_stick", perk = "Structures have 5% more health in campaign missions." },
            new Member { id = "pike", name = "Pike Sorensen", role = "Salvager", loves = "drift_charm", likes = "music_box", perk = "Homecoming salvage is 10% higher." },
            new Member { id = "ledger", name = "The Ledger", role = "Archivist", loves = "seam_bell", likes = "tally_stick", perk = "Missions start with 5% more flux." },
        };

        static readonly Dictionary<string, string[]> scenes = new Dictionary<string, string[]>
        {
            { "mbeki", new[] {
                "Mbeki sets the photo on the bench beside the lamp jig. \"My first gate crew. Half of them never saw it lit.\"",
                "Mbeki walks you through the Gate 7 frame, bolt by bolt. \"Every one of these was carried by hand. Remember that.\"",
                "\"When we go for the Spindle, I'm coming,\" Mbeki says. \"Not as crew. As someone who owes those names a lit gate.\"" } },
            { "pike", new[] {
                "Pike turns the charm over twice. \"Drift luck. You don't give these away.\" A pause. \"Unless you mean it.\"",
                "Pike shows you the salvage marks on the Lamplighter's hull. \"Half this ship was someone else's. Now it's ours.\"",
                "\"The Long Tally owes me a debt,\" Pike says. \"When you go after it, I'm in the first boat.\"" } },
            { "ledger", new[] {
                "The Ledger rings the bell once and listens to it fade. \"Recorded. It is the same note Quiet Hour began on.\"",
                "The Ledger opens a page it has kept sealed. \"Gate 3's log, the night it went dark. I can read it to you now.\"",
                "\"There is an entry I have never been allowed to file,\" the Ledger says. \"Take me to the Seam, and I will file it.\"" } },
        };

        public static string Scene(string id, int level) => scenes.TryGetValue(id, out var s) && level >= 1 && level <= s.Length ? s[level - 1] : null;

        public static int LevelFor(int points)
        {
            int lvl = 0;
            foreach (var t in Thresholds) if (points >= t) lvl++;
            return lvl;
        }

        public static CrewBond Bond(ShipLog log, string id)
        {
            var b = log.crew.Find(x => x.id == id);
            if (b == null) { b = new CrewBond { id = id }; log.crew.Add(b); }
            return b;
        }

        /// <summary>Gifts this crew member can still take: two in any stretch of three missions flown (rolling, not fixed blocks).</summary>
        public static int GiftsLeft(ShipLog log, string id)
        {
            var b = Bond(log, id);
            b.giftAt ??= new List<int>();
            b.giftAt.RemoveAll(x => log.missionsPlayed - x >= GiftWindow);
            return Mathf.Max(0, GiftsPerWindow - b.giftAt.Count);
        }

        /// <summary>Gives a keepsake (it leaves the hold). A reaction line, or why not.</summary>
        public static bool Give(ShipLog log, string id, string keepsake, out string reaction) => Give(log, id, keepsake, null, out reaction);

        /// <summary>As above, during a Lantern Tide: a gift to that tide's crew member earns one more bond point.</summary>
        public static bool Give(ShipLog log, string id, string keepsake, LanternTides.Tide? tide, out string reaction)
        {
            reaction = null;
            int mi = Array.FindIndex(All, m => m.id == id);
            if (mi < 0) { reaction = "No such crew member."; return false; }
            if (Array.IndexOf(Keepsakes, keepsake) < 0) { reaction = "That isn't a keepsake."; return false; }
            if (log.Count(keepsake) <= 0) { reaction = "There's no " + ShipItems.Name(keepsake) + " in the hold."; return false; }
            var m = All[mi];
            if (GiftsLeft(log, id) <= 0) { reaction = m.name + " has had two gifts these missions. Fly a few more missions first."; return false; }
            var b = Bond(log, id);
            b.giftAt.Add(log.missionsPlayed);
            log.Take(keepsake, 1);
            int pts = keepsake == m.loves ? LovedPoints : keepsake == m.likes ? LikedPoints : OtherPoints;
            int bonus = tide.HasValue ? LanternTides.GiftBonus(tide.Value, id) : 0;
            b.points += pts + bonus;
            string first = m.name.StartsWith("The ") ? m.name : m.name.Split(' ')[0];
            reaction = first + (pts == LovedPoints ? " loves it." : pts == LikedPoints ? " likes it." : " thanks you.");
            if (bonus > 0) reaction += " (" + tide.Value.name + ": one more.)";
            return true;
        }

        public static Perks PerksFor(ShipLog log)
        {
            var k = new Perks { structureHealth = 1f, salvage = 1f, fluxShare = 1f };
            foreach (var b in log.crew)
            {
                if (LevelFor(b.points) < 2) continue;
                if (b.id == "mbeki") k.structureHealth = 1.05f;
                if (b.id == "pike") k.salvage = 1.1f;
                if (b.id == "ledger") k.fluxShare = 1.05f;
            }
            return k;
        }
    }
}

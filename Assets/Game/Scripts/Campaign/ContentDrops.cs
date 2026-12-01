using System;
using System.Collections.Generic;

namespace RTS
{
    /// <summary>One monthly drop: 2 to 3 missions, or one commander (docs/design/live-ops.md, section 3).</summary>
    public sealed class ContentDrop
    {
        /// <summary>The month it belongs to, "2027-01".</summary>
        public string id;
        /// <summary>When it comes out: 00:00 UTC on the 1st of the month.</summary>
        public DateTime release;
        public string[] missions = Array.Empty<string>();
        public string[] commanders = Array.Empty<string>();
    }

    /// <summary>
    /// The monthly drop manifest and its rules. A drop's missions are ordinary MissionDefs with a <c>drop</c> id,
    /// appended after everything released before them, and hidden (not shown locked) until the drop's date.
    /// <see cref="Validate"/> runs in the EditMode tests, so a drop that breaks a rule fails CI.
    /// </summary>
    public static class ContentDrops
    {
        /// <summary>Every drop, oldest first. Empty until the first monthly drop is made.</summary>
        public static readonly List<ContentDrop> All = new List<ContentDrop>();

        public static ContentDrop ById(string id, IList<ContentDrop> drops = null)
        {
            foreach (var d in drops ?? All) if (d.id == id) return d;
            return null;
        }

        /// <summary>Base missions are always out; a drop mission from its drop's release time (UTC).</summary>
        public static bool IsReleased(MissionDef m, DateTime now, IList<ContentDrop> drops = null)
        {
            if (m == null || string.IsNullOrEmpty(m.drop)) return true;
            var d = ById(m.drop, drops);
            return d != null && now.ToUniversalTime() >= d.release;
        }

        public static bool IsReleased(MissionDef m) => IsReleased(m, DateTime.UtcNow);

        /// <summary>Every broken rule, as a sentence; empty when the manifest is good.</summary>
        public static List<string> Validate(IList<ContentDrop> drops, IList<MissionDef> missions)
        {
            var errors = new List<string>();
            var ids = new HashSet<string>();
            var claimed = new Dictionary<string, string>();
            var byId = new Dictionary<string, MissionDef>();
            int lastBaseChapter = 0;
            foreach (var m in missions)
            {
                if (byId.ContainsKey(m.id)) errors.Add("Two missions share the id " + m.id + ".");
                byId[m.id] = m;
                if (string.IsNullOrEmpty(m.drop)) lastBaseChapter = Math.Max(lastBaseChapter, m.chapter);
            }
            DateTime last = DateTime.MinValue;
            foreach (var d in drops)
            {
                if (!ids.Add(d.id)) errors.Add("Drop " + d.id + " is listed twice.");
                if (d.release.Day != 1 || d.release.TimeOfDay != TimeSpan.Zero || d.release.Kind != DateTimeKind.Utc)
                    errors.Add("Drop " + d.id + " must come out at 00:00 UTC on the 1st of a month.");
                if (d.id != d.release.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture))
                    errors.Add("Drop " + d.id + " is named for a different month than its release date.");
                if (d.release <= last) errors.Add("Drop " + d.id + " is not in date order (one drop a month, oldest first).");
                last = d.release;
                // commanders: no registry of droppable commanders exists yet, so their ids can't be checked here (TODO with the first commander drop)
                int nm = d.missions?.Length ?? 0, nc = d.commanders?.Length ?? 0;
                if (nc > 0 && (nc != 1 || nm != 0)) errors.Add("Drop " + d.id + " must be one commander and no missions, or 2 to 3 missions.");
                else if (nc == 0 && (nm < 2 || nm > 3)) errors.Add("Drop " + d.id + " must have 2 to 3 missions (it has " + nm + ").");
                foreach (var id in d.missions ?? Array.Empty<string>())
                {
                    if (string.IsNullOrEmpty(id)) { errors.Add("Drop " + d.id + " lists an empty mission id."); continue; }
                    if (claimed.TryGetValue(id, out var other)) errors.Add("Mission " + id + " is in drops " + other + " and " + d.id + ".");
                    claimed[id] = d.id;
                    if (!byId.TryGetValue(id, out var m)) { errors.Add("Drop " + d.id + " names " + id + ", but there is no mission with that id."); continue; }
                    if (m.drop != d.id) errors.Add("Mission " + id + " says it is in drop " + (m.drop ?? "none") + ", not " + d.id + ".");
                    if (string.IsNullOrWhiteSpace(m.story)) errors.Add("Mission " + id + " has no briefing.");
                    if (string.IsNullOrWhiteSpace(m.debrief)) errors.Add("Mission " + id + " has no debrief.");
                    if (string.IsNullOrWhiteSpace(m.defeat)) errors.Add("Mission " + id + " has no defeat line.");
                    if (!m.objectives.Exists(o => !o.bonus)) errors.Add("Mission " + id + " has no primary objective.");
                    // unlocks run in list order, so a drop mission belongs to the last base chapter or a later one
                    if (m.chapter < lastBaseChapter) errors.Add("Mission " + id + " is in chapter " + m.chapter + ", before the last base chapter (" + lastBaseChapter + ").");
                    if (CampaignDefs.Chapter(m.chapter) == null) errors.Add("Mission " + id + " is in chapter " + m.chapter + ", which doesn't exist.");
                }
            }
            // missions in play order: every base mission first, then each drop's in release order (unlocks run in this order)
            int lastRank = -1;
            foreach (var m in missions)
            {
                int rank = string.IsNullOrEmpty(m.drop) ? -1 : IndexOf(drops, m.drop);
                if (!string.IsNullOrEmpty(m.drop) && rank < 0) { errors.Add("Mission " + m.id + " names drop " + m.drop + ", which isn't in the manifest."); continue; }
                if (rank < lastRank) errors.Add("Mission " + m.id + " is out of order: drop missions come after base missions and earlier drops.");
                lastRank = Math.Max(lastRank, rank);
                if (!string.IsNullOrEmpty(m.drop) && !claimed.ContainsKey(m.id)) errors.Add("Mission " + m.id + " says drop " + m.drop + " but the drop doesn't list it.");
            }
            return errors;
        }

        static int IndexOf(IList<ContentDrop> drops, string id)
        {
            for (int i = 0; i < drops.Count; i++) if (drops[i].id == id) return i;
            return -1;
        }
    }
}

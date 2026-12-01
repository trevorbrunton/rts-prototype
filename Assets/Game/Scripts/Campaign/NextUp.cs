using System;

namespace RTS
{
    /// <summary>
    /// What the end of a match shows next (Civ report, feature C): progress toward three things (the chapter, this
    /// week's mutation, the campaign) and the next mission, with one large button to start it.
    /// </summary>
    public static class NextUp
    {
        public struct Lines { public string chapter, weekly, next; public int nextIndex; }

        public static Lines AfterMission(CampaignProgress p, int index, bool won, DateTime utcNow)
        {
            var m = CampaignDefs.Missions[index];
            var (_, count) = CampaignDefs.PlaceInChapter(index);
            int done = 0;
            for (int i = 0, n = CampaignDefs.ReleasedCount; i < n; i++)
                if (CampaignDefs.Missions[i].chapter == m.chapter && p.IsCompleted(i)) done++;
            var l = new Lines
            {
                chapter = "Chapter " + m.chapter + ": " + done + " of " + count + " missions won",
                weekly = Weekly(utcNow),
                nextIndex = -1,
            };
            if (!won) { l.next = "Next: " + m.title + " again"; l.nextIndex = index; }
            else if (index + 1 < CampaignDefs.ReleasedCount && p.IsUnlocked(index + 1) && Entitlements.CanPlay(CampaignDefs.Missions[index + 1]))
            {
                var n = CampaignDefs.Missions[index + 1];
                l.next = "Next: " + n.title + " (" + n.subtitle + ")";
                l.nextIndex = index + 1;
            }
            else l.next = "Next: this week's mutation, " + WeeklyMutations.ForDate(utcNow).name;
            return l;
        }

        /// <summary>After a skirmish, holdout or mutation: the first campaign mission not yet won. After a mutation, its own
        /// week's best and a nudge to beat it (the end detail already gives the score).</summary>
        public static Lines AfterMatch(CampaignProgress p, DateTime utcNow, MutationDef played = null, string playedWeek = null)
        {
            int next = 0;
            while (next < CampaignDefs.ReleasedCount && p.IsCompleted(next)) next++;
            var l = new Lines { weekly = Weekly(utcNow), nextIndex = -1 };
            if (played != null && !string.IsNullOrEmpty(playedWeek))
            {
                int best = WeeklyMutations.Best(WeeklyMutations.BestSlot(playedWeek, played));
                l.weekly = played.name + " (" + playedWeek + "): play again to beat " + (best >= 0 ? best.ToString() : "your score");
            }
            if (next < CampaignDefs.ReleasedCount && Entitlements.CanPlay(CampaignDefs.Missions[next]))
            {
                var n = CampaignDefs.Missions[next];
                l.chapter = "Campaign: chapter " + n.chapter;
                l.next = "Next: " + n.title + " (" + n.subtitle + ")";
                l.nextIndex = next;
            }
            else
            {
                l.chapter = "Campaign: every open mission won";
                l.next = played != null ? "Next: " + played.name + " again, or a skirmish" : "Next: this week's mutation, " + WeeklyMutations.ForDate(utcNow).name;
            }
            return l;
        }

        static string Weekly(DateTime utcNow)
        {
            var w = WeeklyMutations.ForDate(utcNow);
            int best = WeeklyMutations.Best(WeeklyMutations.BestSlot(WeeklyMutations.WeekId(utcNow), w));
            return "This week: " + w.name + (best >= 0 ? ", your best " + best : ", not played yet");
        }
    }
}

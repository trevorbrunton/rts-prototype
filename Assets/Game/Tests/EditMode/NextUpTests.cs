using System;
using NUnit.Framework;

namespace RTS.Tests
{
    /// <summary>The "next up" lines after a match (Civ report, feature C): progress toward three things and what comes next.</summary>
    public class NextUpTests
    {
        [Test]
        public void AfterAWinTheNextMissionIsNamedWithItsChapterProgress()
        {
            var p = CampaignProgress.New();
            p.RecordVictory(0, 300f, false);
            var lines = NextUp.AfterMission(p, 0, true, new DateTime(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc));
            StringAssert.Contains("1 of " + CampaignDefs.PlaceInChapter(0).count, lines.chapter);
            StringAssert.Contains(CampaignDefs.Missions[1].title, lines.next);
            StringAssert.Contains(WeeklyMutations.ForDate(new DateTime(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc)).name, lines.weekly);
        }

        [Test]
        public void AfterADefeatNextIsTheSameMission()
        {
            var lines = NextUp.AfterMission(CampaignProgress.New(), 0, false, DateTime.UtcNow);
            StringAssert.Contains(CampaignDefs.Missions[0].title, lines.next);
            StringAssert.Contains("again", lines.next);
        }

        [Test]
        public void TheLastMissionPointsAtTheWeeklyMutation()
        {
            var p = CampaignProgress.New();
            int last = CampaignDefs.Missions.Count - 1;
            for (int i = 0; i <= last; i++) p.RecordVictory(i, 300f, false);
            var lines = NextUp.AfterMission(p, last, true, DateTime.UtcNow);
            StringAssert.Contains("mutation", lines.next.ToLowerInvariant());
        }

        [Test]
        public void SkirmishAndHoldoutPointAtTheCampaign()
        {
            var p = CampaignProgress.New();
            var lines = NextUp.AfterMatch(p, DateTime.UtcNow);
            StringAssert.Contains(CampaignDefs.Missions[0].title, lines.next);
        }
    }
}

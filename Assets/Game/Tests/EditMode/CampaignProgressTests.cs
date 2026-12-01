using NUnit.Framework;

namespace RTS.Tests
{
    /// <summary>Campaign progress: unlock rules, best times, bonus records and the JSON file format.</summary>
    public class CampaignProgressTests
    {
        [Test]
        public void OnlyTheFirstMissionIsUnlockedAtFirst()
        {
            var p = CampaignProgress.New();
            Assert.IsTrue(p.IsUnlocked(0));
            Assert.IsFalse(p.IsUnlocked(1));
            Assert.IsFalse(p.IsUnlocked(2));
            Assert.IsFalse(p.IsCompleted(0));
        }

        [Test]
        public void WinningAMissionUnlocksOnlyTheNextOne()
        {
            var p = CampaignProgress.New();
            p.RecordVictory(0, 300f, false);
            Assert.IsTrue(p.IsCompleted(0));
            Assert.IsTrue(p.IsUnlocked(1));
            Assert.IsFalse(p.IsUnlocked(2));
            p.RecordVictory(1, 400f, false);
            Assert.IsTrue(p.IsUnlocked(2));
            Assert.IsFalse(p.CampaignComplete);
            p.RecordVictory(2, 500f, false);
            Assert.IsTrue(p.ChapterComplete(1));
            Assert.IsFalse(p.CampaignComplete, "chapters 2 and 3 are still to play");
        }

        [Test]
        public void BestTimeKeepsTheFastestWin()
        {
            var p = CampaignProgress.New();
            Assert.Less(p.BestTime(0), 0f, "no time before a win");
            p.RecordVictory(0, 250f, false);
            p.RecordVictory(0, 400f, false);
            Assert.AreEqual(250f, p.BestTime(0), 1e-4);
            p.RecordVictory(0, 200f, false);
            Assert.AreEqual(200f, p.BestTime(0), 1e-4);
        }

        [Test]
        public void BonusIsKeptOnceEarned()
        {
            var p = CampaignProgress.New();
            p.RecordVictory(2, 100f, true);
            p.RecordVictory(2, 90f, false);
            Assert.IsTrue(p.HasBonus(2));
            Assert.IsFalse(p.HasBonus(0));
        }

        [Test]
        public void OutOfRangeIndicesAreIgnored()
        {
            var p = CampaignProgress.New();
            Assert.DoesNotThrow(() => p.RecordVictory(7, 10f, true));
            Assert.DoesNotThrow(() => p.RecordVictory(-1, 10f, true));
            Assert.IsFalse(p.IsUnlocked(-1));
            Assert.IsFalse(p.IsUnlocked(CampaignDefs.Missions.Count));
            Assert.IsFalse(p.IsCompleted(9));
        }

        [Test]
        public void JsonRoundTripKeepsEverything()
        {
            var p = CampaignProgress.New();
            p.RecordVictory(0, 321.5f, false);
            p.RecordVictory(1, 456f, true);
            var back = CampaignProgress.FromJson(p.ToJson(), out var error);
            Assert.IsNull(error);
            Assert.IsTrue(back.IsCompleted(0));
            Assert.IsTrue(back.IsCompleted(1));
            Assert.IsFalse(back.IsCompleted(2));
            Assert.AreEqual(321.5f, back.BestTime(0), 1e-4);
            Assert.IsTrue(back.HasBonus(1));
        }

        [Test]
        public void MissingFileGivesFreshProgressWithoutError()
        {
            var p = CampaignProgress.FromJson(null, out var error);
            Assert.IsNull(error);
            Assert.IsTrue(p.IsUnlocked(0));
            Assert.IsFalse(p.IsUnlocked(1));
        }

        [Test]
        public void CorruptJsonGivesFreshProgressAndAnError()
        {
            var p = CampaignProgress.FromJson("{ this is not json", out var error);
            Assert.IsNotNull(error);
            Assert.IsFalse(p.IsUnlocked(1));
        }

        [Test]
        public void WrongVersionGivesFreshProgressAndAnError()
        {
            var p = CampaignProgress.New();
            p.RecordVictory(0, 10f, false);
            p.version = 999;
            var back = CampaignProgress.FromJson(p.ToJson(), out var error);
            Assert.IsNotNull(error);
            StringAssert.Contains("version", error);
            Assert.IsFalse(back.IsCompleted(0));
        }

        [Test]
        public void UnknownMissionRecordsAreHarmless()
        {
            var p = CampaignProgress.New();
            p.missions.Add(new MissionRecord { id = "removed_mission", completed = true, bestTime = 5f });
            var back = CampaignProgress.FromJson(p.ToJson(), out var error);
            Assert.IsNull(error);
            Assert.IsFalse(back.IsUnlocked(1));
        }
            /// <summary>A campaign.json written before chapters 2 and 3 existed (three missions, version 1).</summary>
        static string OldProgress(params string[] completed)
        {
            var parts = new System.Collections.Generic.List<string>();
            foreach (var id in completed) parts.Add("{\"id\":\"" + id + "\",\"completed\":true,\"bestTime\":412.5,\"bonus\":false}");
            return "{\"version\":1,\"missions\":[" + string.Join(",", parts) + "]}";
        }

        [Test]
        public void OldProgressPartwayThroughChapterOneLoadsWithTheNewMissionsLocked()
        {
            var p = CampaignProgress.FromJson(OldProgress("landfall"), out var error);
            Assert.IsNull(error);
            Assert.IsTrue(p.IsCompleted(0));
            Assert.AreEqual(412.5f, p.BestTime(0), 1e-4);
            Assert.IsTrue(p.IsUnlocked(1));
            Assert.IsFalse(p.IsUnlocked(2));
            for (int i = 3; i < CampaignDefs.Missions.Count; i++)
            {
                Assert.IsFalse(p.IsUnlocked(i), CampaignDefs.Missions[i].id + " locked");
                Assert.IsFalse(p.IsCompleted(i), CampaignDefs.Missions[i].id + " not completed");
            }
            Assert.IsFalse(p.ChapterComplete(1));
        }

        [Test]
        public void OldProgressWithChapterOneDoneOpensOnlyChapterTwo()
        {
            var p = CampaignProgress.FromJson(OldProgress("landfall", "hold_the_line", "first_light"), out var error);
            Assert.IsNull(error);
            Assert.IsTrue(p.ChapterComplete(1));
            Assert.IsFalse(p.ChapterComplete(2));
            int salt = CampaignDefs.Missions.FindIndex(m => m.chapter == 2);
            int nine = CampaignDefs.Missions.FindIndex(m => m.chapter == 3);
            Assert.IsTrue(p.IsUnlocked(salt), "chapter 2 opens once chapter 1 is won");
            Assert.IsFalse(p.IsCompleted(salt));
            Assert.IsFalse(p.IsUnlocked(nine), "chapter 3 waits for chapter 2");
            Assert.IsFalse(p.CampaignComplete, "the new chapters are still to play");
        }

        [Test]
        public void ChaptersUnlockInOrder()
        {
            var p = CampaignProgress.New();
            for (int i = 0; i < CampaignDefs.Missions.Count; i++)
            {
                Assert.IsTrue(p.IsUnlocked(i), CampaignDefs.Missions[i].id);
                if (i + 1 < CampaignDefs.Missions.Count) Assert.IsFalse(p.IsUnlocked(i + 1), CampaignDefs.Missions[i + 1].id);
                p.RecordVictory(i, 100f, false);
            }
            Assert.IsTrue(p.CampaignComplete);
            for (int c = 1; c <= 3; c++) Assert.IsTrue(p.ChapterComplete(c), "chapter " + c);
            Assert.IsFalse(p.ChapterComplete(4), "a story-only chapter has nothing to complete");
        }
    }
}

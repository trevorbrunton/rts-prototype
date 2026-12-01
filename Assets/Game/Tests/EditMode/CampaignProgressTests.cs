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
            Assert.IsTrue(p.CampaignComplete);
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
    }
}

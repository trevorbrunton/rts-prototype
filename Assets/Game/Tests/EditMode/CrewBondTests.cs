using NUnit.Framework;

namespace RTS.Tests
{
    /// <summary>Crew bonds, lite (Stardew report, feature D): keepsakes as gifts, a cap per stretch of missions, three levels.</summary>
    public class CrewBondTests
    {
        static ShipLog WithKeepsakes(int n)
        {
            var log = new ShipLog();
            foreach (var k in Crew.Keepsakes) log.Add(k, n);
            return log;
        }

        [Test]
        public void ThreeCrewWithThreeLevelsAndAScenePerLevel()
        {
            Assert.AreEqual(3, Crew.All.Length);
            foreach (var c in Crew.All)
                for (int lvl = 1; lvl <= Crew.MaxLevel; lvl++) Assert.IsFalse(string.IsNullOrEmpty(Crew.Scene(c.id, lvl)), c.id + " level " + lvl);
        }

        [Test]
        public void AGiftUsesTheKeepsakeAndALovedOneCountsMore()
        {
            var log = WithKeepsakes(1);
            var c = Crew.All[0];
            Assert.IsTrue(Crew.Give(log, c.id, c.loves, out var reaction));
            Assert.AreEqual(0, log.Count(c.loves), "the keepsake is given away");
            Assert.AreEqual(Crew.LovedPoints, Crew.Bond(log, c.id).points);
            StringAssert.Contains(c.name.Split(' ')[0], reaction);
        }

        [Test]
        public void TwoGiftsPerCrewEveryThreeMissions()
        {
            var log = WithKeepsakes(5);
            var c = Crew.All[1];
            string k = Crew.Keepsakes[0];
            Assert.IsTrue(Crew.Give(log, c.id, k, out _));
            Assert.IsTrue(Crew.Give(log, c.id, k, out _));
            Assert.IsFalse(Crew.Give(log, c.id, k, out var why), "capped");
            StringAssert.Contains("missions", why);
            Assert.IsTrue(Crew.Give(log, Crew.All[0].id, k, out _), "the cap is per crew member");
            log.missionsPlayed += Crew.GiftWindow;
            Assert.IsTrue(Crew.Give(log, c.id, k, out _), "a new stretch of missions, new gifts");
        }

        [Test]
        public void OnlyKeepsakesAreGifts()
        {
            var log = new ShipLog(); log.Add("lamp_glass", 3);
            Assert.IsFalse(Crew.Give(log, Crew.All[0].id, "lamp_glass", out _), "manifest parts aren't gifts");
            Assert.IsFalse(Crew.Give(log, Crew.All[0].id, Crew.Keepsakes[0], out _), "nothing to give");
        }

        [Test]
        public void LevelsComeFromPointsAndPerksStaySmall()
        {
            Assert.AreEqual(0, Crew.LevelFor(0));
            Assert.AreEqual(1, Crew.LevelFor(Crew.Thresholds[0]));
            Assert.AreEqual(Crew.MaxLevel, Crew.LevelFor(1000));
            var log = new ShipLog();
            foreach (var c in Crew.All) Crew.Bond(log, c.id).points = 1000;
            var k = Crew.PerksFor(log);
            foreach (var x in new[] { k.structureHealth, k.salvage, k.fluxShare }) Assert.That(x, Is.InRange(1f, 1.1f));
            var none = Crew.PerksFor(new ShipLog());
            Assert.AreEqual(1f, none.structureHealth); Assert.AreEqual(1f, none.salvage); Assert.AreEqual(1f, none.fluxShare);
        }

        [Test]
        public void EveryKeepsakeDropsSomewhereAndIsAKnownItem()
        {
            foreach (var k in Crew.Keepsakes)
            {
                Assert.IsTrue(ShipItems.Exists(k), k);
                bool drops = false;
                foreach (var m in CampaignDefs.Missions) foreach (var (id, _) in Homecoming.For(m, true, 0).items) if (id == k) drops = true;
                Assert.IsTrue(drops, k + " comes home from some mission");
            }
        }
    }
}

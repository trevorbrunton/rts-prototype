using System.Collections.Generic;
using NUnit.Framework;

namespace RTS.Tests
{
    /// <summary>The ship log and the homecoming tally (Stardew report, feature A): what came home from each mission.</summary>
    public class ShipLogTests
    {
        [Test]
        public void ItemsAddTakeAndCount()
        {
            var log = new ShipLog();
            log.Add("lamp_glass", 2);
            Assert.AreEqual(2, log.Count("lamp_glass"));
            Assert.IsFalse(log.Take("lamp_glass", 3), "can't take more than there is");
            Assert.AreEqual(2, log.Count("lamp_glass"), "and nothing is taken");
            Assert.IsTrue(log.Take("lamp_glass", 2));
            Assert.AreEqual(0, log.Count("lamp_glass"));
        }

        [Test]
        public void AWinBringsHomeMoreThanALossAndALossStillBringsSomething()
        {
            var m = CampaignDefs.Missions[0];
            var win = Homecoming.For(m, true, 10);
            var loss = Homecoming.For(m, false, 10);
            Assert.Greater(win.salvage, loss.salvage);
            Assert.Greater(win.items.Count, loss.items.Count);
            Assert.GreaterOrEqual(loss.items.Count, 1, "losing still moves the story");
            Assert.IsFalse(string.IsNullOrEmpty(win.line));
        }

        [Test]
        public void EveryMissionDropsKnownItems()
        {
            foreach (var m in CampaignDefs.Missions)
                foreach (bool won in new[] { true, false })
                    foreach (var (id, n) in Homecoming.For(m, won, 0).items)
                    {
                        Assert.IsTrue(ShipItems.Exists(id), m.id + " drops " + id);
                        Assert.Greater(n, 0);
                    }
        }

        [Test]
        public void SalvageFromKillsIsCapped()
        {
            var m = CampaignDefs.Missions[0];
            Assert.AreEqual(Homecoming.For(m, true, 500).salvage, Homecoming.For(m, true, 70).salvage, "a long grind isn't worth more");
        }

        [Test]
        public void ApplyingATallyCountsTheMissionAndAddsEverything()
        {
            var log = new ShipLog();
            var t = Homecoming.For(CampaignDefs.Missions[0], true, 5);
            Homecoming.Apply(log, t);
            Assert.AreEqual(1, log.missionsPlayed, "timers count missions, not hours");
            Assert.AreEqual(t.salvage, log.salvage);
            foreach (var (id, n) in t.items) Assert.GreaterOrEqual(log.Count(id), n);
        }

        [Test]
        public void TheLogRoundTripsAndABrokenFileIsRefused()
        {
            var log = new ShipLog { salvage = 42, missionsPlayed = 3 };
            log.Add("signal_coil", 1);
            log.bays.Add("med_bay");
            var back = ShipLog.FromJson(ShipLog.ToJson(log), out var error);
            Assert.IsNull(error);
            Assert.AreEqual(42, back.salvage); Assert.AreEqual(1, back.Count("signal_coil")); CollectionAssert.Contains(back.bays, "med_bay");
            ShipLog.FromJson("{ not json", out error);
            Assert.IsNotNull(error);
            Assert.IsNotNull(ShipLog.FromJson("", out error), "no file yet: a fresh log");
            Assert.IsNull(error);
        }
    }
}

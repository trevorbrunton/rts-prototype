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
        public void EveryMissionHasItsOwnDropList()
        {
            foreach (var m in CampaignDefs.Missions) Assert.IsTrue(Homecoming.HasDrops(m.id), m.id + " has a drop list (not the fallback)");
        }

        [Test]
        public void AReplayedWinPaysHalfTheSalvageAndOnlyItsKeepsake()
        {
            var m = CampaignDefs.Missions[0];
            var first = Homecoming.For(m, true, 10);
            var again = Homecoming.For(m, true, 10, replay: true);
            Assert.AreEqual(first.salvage / 2, again.salvage);
            foreach (var (id, _) in again.items) CollectionAssert.Contains(Crew.Keepsakes, id, "replays bring home only keepsakes");
        }

        [Test]
        public void AnUnreadableLogIsKeptAndNeverWrittenOver()
        {
            string keep = SaveStore.Directory;
            string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "rts-ship-test-" + System.Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(dir);
            try
            {
                SaveStore.Directory = dir;
                System.IO.File.WriteAllText(SaveStore.ShipPath, "{ broken");
                var log = SaveStore.LoadShip(out var error);
                Assert.IsNotNull(error);
                Assert.AreEqual(0, log.salvage, "a fresh log for now");
                Assert.IsNotNull(SaveStore.ShipNotice, "the player is told");
                Assert.AreEqual(1, System.IO.Directory.GetFiles(dir, "ship.bad-*.json").Length, "a copy is kept");
                log.salvage = 99;
                Assert.IsFalse(SaveStore.SaveShip(log, out _), "the file on disk is never written over this session");
                Assert.AreEqual("{ broken", System.IO.File.ReadAllText(SaveStore.ShipPath));
                // a good file loads and can be saved again
                System.IO.File.WriteAllText(SaveStore.ShipPath, ShipLog.ToJson(new ShipLog { salvage = 7 }));
                Assert.AreEqual(7, SaveStore.LoadShip(out error).salvage);
                Assert.IsNull(error);
                Assert.IsTrue(SaveStore.SaveShip(new ShipLog { salvage = 8 }, out _));
                // another version is refused the same way
                System.IO.File.WriteAllText(SaveStore.ShipPath, "{\"version\": 99}");
                SaveStore.LoadShip(out error);
                StringAssert.Contains("version", error);
                Assert.IsFalse(SaveStore.SaveShip(new ShipLog(), out _));
            }
            finally
            {
                SaveStore.Directory = keep;
                SaveStore.LoadShip(out _);   // clear the unwritable state for the rest of the run
                System.IO.Directory.Delete(dir, true);
            }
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

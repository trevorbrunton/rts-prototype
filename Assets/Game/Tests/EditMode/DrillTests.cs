using NUnit.Framework;

namespace RTS.Tests
{
    /// <summary>Medal drills (AoE report, idea 3): short timed challenges with bronze, silver and gold.</summary>
    public class DrillTests
    {
        [Test]
        public void ThreeShortDrillsWithOrderedMedals()
        {
            Assert.GreaterOrEqual(Drills.All.Length, 3);
            foreach (var d in Drills.All)
            {
                Assert.IsFalse(string.IsNullOrEmpty(d.name)); Assert.IsFalse(string.IsNullOrEmpty(d.goal));
                Assert.Less(d.gold, d.silver, d.id); Assert.Less(d.silver, d.bronze, d.id);
                Assert.That(d.bronze, Is.InRange(120f, 240f), d.id + ": two to four minutes");
            }
        }

        [Test]
        public void FasterIsABetterMedal()
        {
            var d = Drills.All[0];
            Assert.AreEqual(Medal.Gold, Drills.MedalFor(d, d.gold));
            Assert.AreEqual(Medal.Silver, Drills.MedalFor(d, d.gold + 1f));
            Assert.AreEqual(Medal.Bronze, Drills.MedalFor(d, d.silver + 1f));
            Assert.AreEqual(Medal.None, Drills.MedalFor(d, d.bronze + 1f));
        }

        [Test]
        public void TheBestMedalIsKeptNotTheLatest()
        {
            var store = new System.Collections.Generic.Dictionary<string, int>();
            var d = Drills.All[1];
            Assert.IsTrue(Drills.Record(store, d, Medal.Silver));
            Assert.IsFalse(Drills.Record(store, d, Medal.Bronze), "a worse run doesn't replace it");
            Assert.AreEqual(Medal.Silver, Drills.Best(store, d));
            Assert.IsTrue(Drills.Record(store, d, Medal.Gold));
            Assert.AreEqual(Medal.Gold, Drills.Best(store, d));
        }
    }
}

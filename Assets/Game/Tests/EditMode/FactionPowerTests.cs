using NUnit.Framework;
using UnityEngine;

namespace RTS.Tests
{
    /// <summary>Faction power (AoE report, idea 2): each faction earns its own way, and its power costs more each use.</summary>
    public class FactionPowerTests
    {
        [Test]
        public void EachFactionHasItsOwnPowerAndCurrency()
        {
            var names = new System.Collections.Generic.HashSet<string>();
            foreach (var f in Factions.All)
            {
                var p = FactionPowers.For(f);
                Assert.IsFalse(string.IsNullOrEmpty(p.currency)); Assert.IsFalse(string.IsNullOrEmpty(p.name)); Assert.IsFalse(string.IsNullOrEmpty(p.description));
                Assert.IsTrue(names.Add(p.name), p.name + " is unique");
                Assert.Greater(p.radius, 0f);
            }
        }

        [Test]
        public void CostRisesWithEachUse()
        {
            Assert.AreEqual(FactionPowers.BaseCost, FactionPowers.Cost(0));
            Assert.Greater(FactionPowers.Cost(1), FactionPowers.Cost(0));
            Assert.Greater(FactionPowers.Cost(2), FactionPowers.Cost(1));
            Assert.AreEqual(Mathf.RoundToInt(FactionPowers.BaseCost * 1.5f), FactionPowers.Cost(1));
            for (int n = 0; n < 50; n++) Assert.LessOrEqual(FactionPowers.Cost(n), FactionPowers.Cap, "use " + n + " can always be afforded again");
            Assert.AreEqual((int)FactionPowers.Cap, FactionPowers.Cost(10));
        }

        [Test]
        public void TheCompactEarnMostByDefending()
        {
            Assert.Greater(FactionPowers.KillEarn(Factions.Compact, nearOwnStructure: true, salvage: 0f), FactionPowers.KillEarn(Factions.Compact, false, 0f));
        }

        [Test]
        public void TheDriftEarnFromSalvage()
        {
            Assert.Greater(FactionPowers.KillEarn(Factions.Drift, false, salvage: 20f), FactionPowers.KillEarn(Factions.Drift, false, 0f));
            Assert.AreEqual(FactionPowers.KillEarn(Factions.Compact, false, 20f), FactionPowers.KillEarn(Factions.Compact, false, 0f), "salvage is the Drift's way");
        }

        [Test]
        public void TheSeamkinEarnFromTheirFields()
        {
            Assert.AreEqual(0f, FactionPowers.FieldEarn(Factions.Seamkin, 0, 1f));
            Assert.Greater(FactionPowers.FieldEarn(Factions.Seamkin, 3, 1f), FactionPowers.FieldEarn(Factions.Seamkin, 1, 1f));
            Assert.AreEqual(0f, FactionPowers.FieldEarn(Factions.Compact, 3, 1f), "fields are the Seamkin's way");
        }

        [Test]
        public void PowerIsCappedAndSpendingNeedsEnough()
        {
            var p = new Player(0, "A", Factions.Compact, Color.blue, true);
            FactionPowers.Earn(p, 10000f);
            Assert.AreEqual(FactionPowers.Cap, p.power);
            Assert.IsTrue(FactionPowers.TrySpend(p, out _));
            Assert.AreEqual(FactionPowers.Cap - FactionPowers.Cost(0), p.power);
            Assert.AreEqual(1, p.powerUses);
            p.power = 10;
            Assert.IsFalse(FactionPowers.TrySpend(p, out var why));
            StringAssert.Contains(FactionPowers.For(p.faction).currency, why);
        }

        [Test]
        public void TheComputerAimsAtTheDensestCluster()
        {
            var pts = new System.Collections.Generic.List<Vector3> { new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(0, 0, 1), new Vector3(30, 0, 30) };
            Assert.IsTrue(FactionPowers.BestCluster(pts, 4f, 3, out var at));
            Assert.Less(Vector3.Distance(at, new Vector3(0.33f, 0, 0.33f)), 0.5f);
            Assert.IsFalse(FactionPowers.BestCluster(pts, 4f, 4, out _), "not worth it on fewer than the minimum");
        }
    }
}

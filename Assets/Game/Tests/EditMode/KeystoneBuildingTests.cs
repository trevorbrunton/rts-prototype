using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace RTS.Tests
{
    /// <summary>Dedicating a keystone at its structure: paid up front, one tier at a time, refunded if the structure falls.</summary>
    public class KeystoneBuildingTests
    {
        GameObject gmObject;

        [SetUp]
        public void MakeGameManager()
        {
            LogAssert.ignoreFailingMessages = true;
            gmObject = new GameObject("test gm");
            gmObject.AddComponent<GameManager>().scenario = ScenarioId.Skirmish;
        }

        [TearDown]
        public void CleanUp()
        {
            if (World.I != null) Object.DestroyImmediate(World.I.gameObject);
            Object.DestroyImmediate(gmObject);
            LogAssert.ignoreFailingMessages = false;
        }

        [Test]
        public void PaidUpFrontRefundedAndReopenedWhenTheStructureFalls()
        {
            LogAssert.ignoreFailingMessages = true;
            var w = World.Create(40, 40);
            var p = w.AddPlayer("A", Factions.Compact, Color.blue, true);
            p.ore = 1000; p.flux = 1000;
            var rax = w.SpawnBuilding(Factions.Compact.Building("muster_yard"), p, new Vector2Int(10, 10), true);
            var k = rax.KeystoneChoices[0];
            Assert.IsTrue(rax.TryKeystone(k, out var why), why);
            Assert.AreEqual(1000 - k.ore, p.ore, 1e-3);
            Assert.IsTrue(p.keystonePending.Contains(2));
            Assert.IsFalse(rax.TryKeystone(rax.KeystoneChoices[1], out _), "one tier 2 keystone at a time");
            rax.Die();
            Assert.AreEqual(1000f, p.ore, 1e-3, "refunded");
            Assert.IsFalse(p.keystonePending.Contains(2), "the tier is open again");
            Assert.IsNull(Keystones.ChosenAt(p, 2));
        }

        [Test]
        public void OnlyTheTierStructuresOfferKeystones()
        {
            LogAssert.ignoreFailingMessages = true;
            var w = World.Create(40, 40);
            var p = w.AddPlayer("A", Factions.Seamkin, Color.blue, true);
            var f = Factions.Seamkin;
            Assert.AreEqual(2, w.SpawnBuilding(f.Building(f.barracks), p, new Vector2Int(5, 5), true).KeystoneChoices.Length);
            Assert.AreEqual(2, w.SpawnBuilding(f.Building(f.foundry), p, new Vector2Int(15, 5), true).KeystoneChoices.Length);
            Assert.AreEqual(0, w.SpawnBuilding(f.Building(f.supply), p, new Vector2Int(25, 5), true).KeystoneChoices.Length);
        }
    }
}

using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace RTS.Tests
{
    /// <summary>The phone army cap: a small army per side (workers apart), so every unit counts and a phone screen stays readable.</summary>
    public class ArmyCapTests
    {
        GameObject gmObject;

        [SetUp]
        public void MakeGameManager()
        {
            LogAssert.ignoreFailingMessages = true;   // Destroy outside play mode logs an error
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
        public void CapIsInTheResearchedRangeAndOnlyInSquadMode()
        {
            Assert.That(ArmyRules.SquadCap, Is.InRange(15, 20));
            Assert.AreEqual(0, ArmyRules.CapFor(ArmySize.Full), "no cap on the full-size game");
            Assert.AreEqual(ArmyRules.SquadCap, ArmyRules.CapFor(ArmySize.Squad));
        }

        [Test]
        public void PhonesDefaultToSquadsAndDesktopsToFull()
        {
            Assert.AreEqual(ArmySize.Squad, ArmyRules.DefaultFor(true));
            Assert.AreEqual(ArmySize.Full, ArmyRules.DefaultFor(false));
        }

        [Test]
        public void WorkersNeverCountTowardTheCap()
        {
            var p = new Player(0, "A", Factions.Compact, Color.blue, true) { armyCap = 2, armyCount = 2 };
            Assert.IsTrue(p.HasArmyRoomFor(Factions.Compact.WorkerDef));
            Assert.IsFalse(p.HasArmyRoomFor(Factions.Compact.units["picket"]));
        }

        [Test]
        public void NoCapMeansAlwaysRoom()
        {
            var p = new Player(0, "A", Factions.Compact, Color.blue, true) { armyCap = 0, armyCount = 500 };
            Assert.IsTrue(p.HasArmyRoomFor(Factions.Compact.units["picket"]));
        }

        [Test]
        public void RecountCountsLivingCombatUnitsAndQueuedOnes()
        {
            LogAssert.ignoreFailingMessages = true;   // set again in the test body, as TrainedUnitCountTests does
            var w = World.Create(40, 40);
            var p = w.AddPlayer("A", Factions.Compact, Color.blue, true);
            p.armyCap = ArmyRules.SquadCap;
            w.SpawnUnit(Factions.Compact.WorkerDef, p, new Vector3(10, 0, 10));
            w.SpawnUnit(Factions.Compact.units["picket"], p, new Vector3(12, 0, 10));
            w.SpawnUnit(Factions.Compact.units["gantry"], p, new Vector3(14, 0, 10));
            var yard = w.SpawnBuilding(Factions.Compact.Building("muster_yard"), p, new Vector2Int(20, 20), true);
            yard.queue.Add(Factions.Compact.units["picket"]);
            w.RecountSupply();
            Assert.AreEqual(3, p.armyCount, "two combat units and one in the queue; the worker is apart");
        }

        [Test]
        public void TrainingIsRefusedAtTheCapWithAReason()
        {
            LogAssert.ignoreFailingMessages = true;   // set again in the test body, as TrainedUnitCountTests does
            var w = World.Create(40, 40);
            var p = w.AddPlayer("A", Factions.Compact, Color.blue, true);
            p.ore = p.flux = 10000;
            w.SpawnBuilding(Factions.Compact.Building("bunkhouse"), p, new Vector2Int(5, 5), true);
            var yard = w.SpawnBuilding(Factions.Compact.Building("muster_yard"), p, new Vector2Int(20, 20), true);
            w.RecountSupply();
            p.armyCap = 1;
            var picket = Factions.Compact.units["picket"];
            Assert.IsTrue(yard.Enqueue(picket, out _), "first one fits");
            Assert.AreEqual(1, p.armyCount, "reserved at once, before the recount");
            Assert.IsFalse(yard.CanTrain(picket, out var reason));
            StringAssert.Contains("Army cap", reason);
        }
    }
}

using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace RTS.Tests
{
    /// <summary>Units built counts only units that finish production, not scenario spawns such as the starting workers.</summary>
    public class TrainedUnitCountTests
    {
        GameObject gmObject;

        [SetUp]
        public void MakeGameManager()
        {
            LogAssert.ignoreFailingMessages = true;   // see MatchSnapshotTests: Destroy outside play mode logs an error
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
        public void ScenarioSpawnsAreNotCountedAsTrained()
        {
            // CodeRabbit 4755209598: builtByType counted the six starting workers as trained
            LogAssert.ignoreFailingMessages = true;
            var w = World.Create(40, 40);
            var p = w.AddPlayer("A", Factions.Directorate, Color.blue, true);
            var worker = Factions.Directorate.WorkerDef;
            w.SpawnUnit(worker, p, new Vector3(10, 0, 10));
            Assert.AreEqual(0, p.unitsBuilt, "a scenario spawn");
            Assert.IsFalse(p.builtByType.ContainsKey(worker.id));
            w.SpawnUnit(worker, p, new Vector3(12, 0, 10), true);
            Assert.AreEqual(1, p.unitsBuilt, "a unit out of production");
            Assert.AreEqual(1, p.builtByType[worker.id]);
        }
    }
}

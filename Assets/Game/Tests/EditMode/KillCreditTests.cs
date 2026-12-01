using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace RTS.Tests
{
    /// <summary>
    /// Kills through Entity.TakeDamage in a real (edit mode) world: who gets the kill, and when the Drift's salvage pays.
    /// Salvage pays only for what someone paid for: trained units and structures a worker started. Scenario spawns,
    /// starting units and raid waves cost nothing, so they give nothing.
    /// </summary>
    public class KillCreditTests
    {
        GameObject gmObject;
        Player compact, drift;
        World w;

        [SetUp]
        public void MakeWorld()
        {
            LogAssert.ignoreFailingMessages = true;   // see MatchSnapshotTests: Destroy outside play mode logs an error
            gmObject = new GameObject("test gm");
            gmObject.AddComponent<GameManager>().scenario = ScenarioId.Skirmish;
            w = World.Create(40, 40);
            compact = w.AddPlayer("A", Factions.Compact, Color.blue, true);
            drift = w.AddPlayer("B", Factions.Drift, Color.red, false);
        }

        [TearDown]
        public void CleanUp()
        {
            if (World.I != null) Object.DestroyImmediate(World.I.gameObject);
            Object.DestroyImmediate(gmObject);
            var fx = GameObject.Find("Effects");
            if (fx != null) Object.DestroyImmediate(fx);
            LogAssert.ignoreFailingMessages = false;
        }

        Unit Raider() => w.SpawnUnit(drift.faction.Unit("scrapjack"), drift, new Vector3(20, 0, 22));

        static void Kill(Entity victim, Entity source) => victim.TakeDamage(victim.hp + 1000f, source);

        [Test]
        public void AKillIsCreditedToTheKillersOwnerNotTheVictims()
        {
            LogAssert.ignoreFailingMessages = true;
            var picket = w.SpawnUnit(compact.faction.Unit("picket"), compact, new Vector3(20, 0, 20), true);
            Kill(picket, Raider());
            Assert.IsFalse(picket.alive);
            Assert.AreEqual(1, drift.kills, "the killer's owner");
            Assert.AreEqual(0, compact.kills, "not the victim's owner");
            float share = drift.faction.salvageShare * SalvageRules.Value(picket.def);
            Assert.AreEqual(share, drift.salvaged, 1e-3, "salvage goes to the killer's owner");
            Assert.AreEqual(0f, compact.salvaged, 1e-4);
        }

        [Test]
        public void TrainedUnitsPaySalvageAndFreeSpawnsDont()
        {
            LogAssert.ignoreFailingMessages = true;
            var raider = Raider();
            float ore = drift.ore;
            var free = w.SpawnUnit(compact.faction.Unit("picket"), compact, new Vector3(20, 0, 20));   // scenario, wave or starting unit
            Kill(free, raider);
            Assert.AreEqual(1, drift.kills, "still a kill");
            Assert.AreEqual(0f, drift.salvaged, 1e-4, "nothing to salvage from a unit that cost nothing");
            Assert.AreEqual(ore, drift.ore, 1e-4);

            var trained = w.SpawnUnit(compact.faction.Unit("picket"), compact, new Vector3(21, 0, 20), true);
            Kill(trained, raider);
            float share = drift.faction.salvageShare * SalvageRules.Value(trained.def);
            Assert.AreEqual(share, drift.salvaged, 1e-3);
            Assert.AreEqual(ore + share, drift.ore, 1e-3);
        }

        [Test]
        public void BuiltStructuresPaySalvageAndScenarioStructuresDont()
        {
            LogAssert.ignoreFailingMessages = true;
            var raider = Raider();
            var f = compact.faction;
            var placed = w.SpawnBuilding(f.Building(f.supply), compact, new Vector2Int(5, 5), true);   // a starting structure
            Kill(placed, raider);
            Assert.AreEqual(0f, drift.salvaged, 1e-4, "a scenario structure cost nothing");

            compact.ore = 1000f;
            var worker = w.SpawnUnit(f.WorkerDef, compact, new Vector3(12, 0, 12));
            Assert.IsTrue(w.TryStartBuilding(worker, f.Building(f.supply), new Vector2Int(14, 14), out var why), why);
            var site = w.buildings.Find(b => b.cell == new Vector2Int(14, 14));
            site.SetConstructionProgress(0.5f);
            Kill(site, raider);
            float share = drift.faction.salvageShare * SalvageRules.Value(site.def, false, 0.5f);
            Assert.Greater(share, 0f);
            Assert.AreEqual(share, drift.salvaged, 1e-3, "a foundation pays for what went into it");
        }
    }
}

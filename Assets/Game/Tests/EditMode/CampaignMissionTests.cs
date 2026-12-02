using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace RTS.Tests
{
    /// <summary>
    /// Campaign mission rules that need a world: Cold Salvage's camp pays salvage and is worth the objective, the
    /// Moorings objective needs a structure that cast off and moored, and Under Gate 3's gate dims as it is sung closed.
    /// </summary>
    public class CampaignMissionTests
    {
        GameObject gmObject;
        Player drift, compact;
        World w;

        [SetUp]
        public void MakeWorld()
        {
            LogAssert.ignoreFailingMessages = true;   // Destroy outside play mode logs an error
            gmObject = new GameObject("test gm");
            gmObject.AddComponent<GameManager>().scenario = ScenarioId.Campaign;
            w = World.Create(96, 96);
            drift = w.AddPlayer("Drift", Factions.Drift, Color.yellow, false);
            compact = w.AddPlayer("Compact", Factions.Compact, Color.blue, false);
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

        static MissionDef ColdSalvage => CampaignDefs.Missions[CampaignDefs.IndexOf("cold_salvage")];

        // ---------- salvage ----------

        [Test]
        public void TheSalvageCampIsPaidForAndWorthTheObjective()
        {
            LogAssert.ignoreFailingMessages = true;
            Scenarios.SalvageCamp(w, compact);
            float worth = 0f;
            int n = 0;
            foreach (var u in w.units) if (u.owner == compact) { Assert.IsTrue(u.paid, u.def.id + " is paid for, so it gives salvage"); worth += SalvageRules.Ore(drift.faction, u.SalvageValue, true); n++; }
            foreach (var b in w.buildings) if (b.owner == compact) { Assert.IsTrue(b.paid, b.def.id + " is paid for, so it gives salvage"); worth += SalvageRules.Ore(drift.faction, b.SalvageValue, true); n++; }
            Assert.Greater(n, 0);
            int target = ColdSalvage.objectives.Find(o => o.id == "salvage").target;
            Assert.GreaterOrEqual(worth, target * 2f, "the whole camp pays well over the salvage target (" + worth + " vs " + target + ")");
        }

        [Test]
        public void KillingTheCampPaysTheDriftSalvage()
        {
            LogAssert.ignoreFailingMessages = true;
            Scenarios.SalvageCamp(w, compact);
            var raider = w.SpawnUnit(drift.faction.Unit("scrapjack"), drift, new Vector3(60, 0, 60));
            var picket = w.units.Find(u => u.owner == compact && !u.IsWorker);
            var turret = w.buildings.Find(b => b.owner == compact && b.def.id == compact.faction.turret);
            picket.TakeDamage(picket.hp + 1000f, raider);
            Assert.Greater(drift.salvaged, 0f, "a camp soldier pays salvage");
            float after = drift.salvaged;
            turret.TakeDamage(turret.hp + 1000f, raider);
            Assert.Greater(drift.salvaged, after, "a camp structure pays salvage");
        }

        // ---------- Moorings ----------

        [Test]
        public void AStructureBuiltByTheWrecksDoesNotCountAsMooredThere()
        {
            LogAssert.ignoreFailingMessages = true;
            var f = drift.faction;
            var site = w.grid.WorldToCell(Scenarios.WreckMoorSite);
            var berth = w.SpawnBuilding(f.Building(f.supply), drift, site, true);
            Assert.IsFalse(berth.Relocated);
            Assert.IsFalse(MissionDirector.MooredBy(berth, drift), "it never cast off");
        }

        [Test]
        public void TheMooringMooredByTheWrecksCounts()
        {
            LogAssert.ignoreFailingMessages = true;
            var f = drift.faction;
            // only the Mooring casts off (Trevor, 2 Dec 2026), so Cold Salvage moves the Mooring itself
            var hq = w.SpawnBuilding(f.Building(f.hq), drift, new Vector2Int(10, 10), true);
            Assert.IsFalse(MissionDirector.MooredBy(hq, drift), "at home");
            var site = w.grid.WorldToCell(Scenarios.WreckMoorSite - new Vector3(2f, 0, 2f));
            Assert.IsTrue(hq.MoorAt(site, out var why), why);
            Assert.IsFalse(MissionDirector.MooredBy(hq, drift), "still adrift");
            for (int i = 0; i < 1000 && hq.Adrift; i++) hq.Step(0.1f);
            Assert.IsFalse(hq.Adrift);
            Assert.IsTrue(hq.Relocated);
            Assert.IsTrue(MissionDirector.MooredBy(hq, drift));
            Assert.IsFalse(MissionDirector.MooredBy(hq, compact), "only the player's own");
            var slip = w.SpawnBuilding(f.Building(f.barracks), drift, new Vector2Int(11, 22), true);
            Assert.IsFalse(slip.MoorAt(w.grid.WorldToCell(Scenarios.WreckMoorSite + new Vector3(4f, 0, -6f)), out _), "the Slipway can't cast off");
        }

        // ---------- the gate glow ----------

        [Test]
        public void ARelitGateBrightensAndACollapsingGateDims()
        {
            Assert.Less(MissionDirector.GateGlow(false, 0f), MissionDirector.GateGlow(false, 1f), "relighting brightens");
            Assert.Greater(MissionDirector.GateGlow(true, 0f), MissionDirector.GateGlow(true, 1f), "singing it closed dims it");
            Assert.AreEqual(0f, MissionDirector.GateGlow(true, 1f), 1e-4, "dark once closed");
            Assert.IsTrue(CampaignDefs.Missions[CampaignDefs.IndexOf("under_gate_3")].gateCloses);
            Assert.IsFalse(CampaignDefs.Missions[CampaignDefs.IndexOf("first_light")].gateCloses);
        }
    }
}

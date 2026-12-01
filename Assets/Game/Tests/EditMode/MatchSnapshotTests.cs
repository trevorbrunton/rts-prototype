using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace RTS.Tests
{
    /// <summary>
    /// Captures a small hand-built match, sends it through JSON and restores it into a fresh world,
    /// then compares entity by entity. Runs in the editor without playing (no Update calls).
    /// </summary>
    public class MatchSnapshotTests
    {
        GameManager gm;
        GameObject gmObject;

        [SetUp]
        public void MakeGameManager()
        {
            // building units and structures removes primitive colliders with Destroy, which Unity reports as an
            // error outside play mode; it is harmless here (the objects are thrown away after each test)
            LogAssert.ignoreFailingMessages = true;
            gmObject = new GameObject("test gm");
            gm = gmObject.AddComponent<GameManager>();   // Awake doesn't run in edit mode, so nothing else boots
            gm.scenario = ScenarioId.Skirmish;
        }

        [TearDown]
        public void CleanUp()
        {
            if (World.I != null) Object.DestroyImmediate(World.I.gameObject);
            Object.DestroyImmediate(gmObject);
            LogAssert.ignoreFailingMessages = false;
        }

        static World NewWorld()
        {
            LogAssert.ignoreFailingMessages = true;   // set inside the test body; the test runner resets it per test
            if (World.I != null) Object.DestroyImmediate(World.I.gameObject);
            var w = World.Create(40, 40);
            w.AddPlayer("A", Factions.Directorate, Color.blue, true);
            w.AddPlayer("B", Factions.Thornwild, Color.red, false);
            return w;
        }

        static World BuildMatch()
        {
            var w = NewWorld();
            var me = w.players[0]; var foe = w.players[1];
            var f = me.faction;
            var node = ResourceNode.Create(ResourceType.Ore, new Vector2Int(5, 5), 640);
            ResourceNode.Create(ResourceType.Flux, new Vector2Int(8, 3), 1200);
            var rax = w.SpawnBuilding(f.Building(f.barracks), me, new Vector2Int(10, 10), true);
            rax.queue.Add(f.Unit("trooper")); rax.queue.Add(f.Unit("lancer"));
            rax.prodTimer = 4.5f; rax.hp = 777f;
            rax.SetRally(new Vector3(15, 0, 16), null);
            var site = w.SpawnBuilding(f.Building(f.supply), me, new Vector2Int(20, 10), false);
            site.SetConstructionProgress(0.4f); site.hp = 160f;
            w.SpawnBuilding(foe.faction.Building(foe.faction.turret), foe, new Vector2Int(30, 30), true);

            var trooper = w.SpawnUnit(f.Unit("trooper"), me, new Vector3(20.5f, 0, 21.25f));
            trooper.hp = 31f;
            trooper.AttackMoveTo(new Vector3(30, 0, 28));
            var rigger = w.SpawnUnit(f.WorkerDef, me, new Vector3(7.5f, 0, 7.5f));
            rigger.Gather(node);
            rigger.carry = 5; rigger.carryType = ResourceType.Ore;
            var builder = w.SpawnUnit(f.WorkerDef, me, new Vector3(18f, 0, 12f));
            builder.Build(site);
            var spiner = w.SpawnUnit(foe.faction.Unit("spiner"), foe, new Vector3(33f, 0, 25f));
            spiner.HoldPosition();
            me.ore = 345.5f; me.flux = 12f; me.kills = 3; me.oreGathered = 900f;
            w.elapsed = 321.25f;
            return w;
        }

        SaveGame RoundTrip(World w)
        {
            var s = MatchSnapshot.Capture(gm, w);
            Assert.IsTrue(SaveCodec.TryParse(SaveCodec.ToJson(s), out var back, out var error), error);
            return back;
        }

        [Test]
        public void RestoredMatchMatchesTheSavedOne()
        {
            var w = BuildMatch();
            int units = w.units.Count, buildings = w.buildings.Count, nodes = w.resources.Count;
            var save = RoundTrip(w);

            var w2 = NewWorld();
            string warning = MatchSnapshot.Restore(gm, w2, save);
            Assert.IsNull(warning);
            Assert.AreEqual(units, w2.units.Count);
            Assert.AreEqual(buildings, w2.buildings.Count);
            Assert.AreEqual(nodes, w2.resources.Count);
            Assert.AreEqual(321.25f, w2.elapsed, 1e-3);
            Assert.AreEqual(345.5f, w2.players[0].ore, 1e-3);
            Assert.AreEqual(3, w2.players[0].kills);
            Assert.AreEqual(900f, w2.players[0].oreGathered, 1e-3);

            var t = w2.units.Find(u => u.def.id == "trooper");
            Assert.AreEqual(20.5f, t.Pos.x, 1e-3); Assert.AreEqual(21.25f, t.Pos.z, 1e-3);
            Assert.AreEqual(31f, t.hp, 1e-3);
            Assert.AreEqual(OrderType.AttackMove, t.order);
            Assert.AreEqual(30f, t.destination.x, 1e-3);

            var g = w2.units.Find(u => u.IsWorker && u.order == OrderType.Gather);
            Assert.IsNotNull(g, "gatherer still gathering");
            Assert.AreEqual(new Vector2Int(5, 5), g.gatherNode.cell);
            Assert.AreEqual(5, g.carry);

            var b = w2.units.Find(u => u.IsWorker && u.order == OrderType.Build);
            Assert.IsNotNull(b, "builder still building");
            Assert.AreEqual(new Vector2Int(20, 10), b.buildTarget.cell);

            Assert.AreEqual(OrderType.Hold, w2.units.Find(u => u.owner == w2.players[1]).order);

            var rax = w2.buildings.Find(x => x.def.id == "barracks");
            Assert.AreEqual(777f, rax.hp, 1e-3);
            Assert.AreEqual(2, rax.queue.Count);
            Assert.AreEqual("lancer", rax.queue[1].id);
            Assert.AreEqual(4.5f, rax.prodTimer, 1e-3);
            Assert.IsTrue(rax.hasRally);
            var site = w2.buildings.Find(x => x.def.id == "habitat");
            Assert.IsFalse(site.complete);
            Assert.AreEqual(0.4f, site.progress, 1e-3);
            Assert.AreEqual(640, w2.resources.Find(r => r.type == ResourceType.Ore).amount);
            Assert.IsTrue(w2.grid.IsBlocked(new Vector2Int(11, 11)), "structures block the grid again");
        }

        [Test]
        public void UnknownOrdersLoadAsIdleAndUnknownTypesAreSkipped()
        {
            var w = BuildMatch();
            var save = RoundTrip(w);
            var trooper = save.units.Find(u => u.def == "trooper");
            const string unknownOrder = "FutureOrderForCompatibilityTest";
            Assert.IsFalse(System.Enum.IsDefined(typeof(OrderType), unknownOrder), "the test order must not exist");
            trooper.order = unknownOrder;              // an order this build doesn't have
            save.units.Find(u => u.def == "spiner").def = "mystery_beast";
            save.buildings[0].queue.Add("mystery_beast");
            save.units.Add(new UnitSave { def = "trooper", owner = 7, x = 3, z = 3, hp = 10, order = "Idle" });

            var w2 = NewWorld();
            string warning = MatchSnapshot.Restore(gm, w2, save);
            Assert.IsNotNull(warning, "skipped items are reported");
            Assert.AreEqual(OrderType.Idle, w2.units.Find(u => u.def.id == "trooper").order);
            Assert.AreEqual(w.units.Count - 1, w2.units.Count, "unknown type and bad owner left out");
        }

        [Test]
        public void AnAnchoredBastionLoadsAnchoredAndUnanchorsToIdle()
        {
            var w = NewWorld();
            var me = w.players[0];
            var bastion = w.SpawnUnit(me.faction.Unit("bastion"), me, new Vector3(12f, 0, 12f));
            Assert.IsTrue(bastion.TryUseAbility(out var why) && bastion.Anchored, "anchor: " + why);
            Assert.AreEqual(OrderType.Hold, bastion.order);
            var save = RoundTrip(w);

            var w2 = NewWorld();
            Assert.IsNull(MatchSnapshot.Restore(gm, w2, save));
            var b = w2.units.Find(u => u.def.id == "bastion");
            Assert.IsTrue(b.Anchored, "the anchored state comes back with its Hold");
            Assert.AreEqual(OrderType.Hold, b.order);
            Assert.IsTrue(b.TryUseAbility(out why), "unanchor: " + why);
            Assert.IsFalse(b.Anchored);
            Assert.AreEqual(OrderType.Idle, b.order, "the anchor's Hold goes with it, so AllIn can order it");

            // a save from before the field: the unit comes back on a plain Hold, not anchored
            foreach (var us in save.units) us.anchored = false;
            var w3 = NewWorld();
            MatchSnapshot.Restore(gm, w3, save);
            var old = w3.units.Find(u => u.def.id == "bastion");
            Assert.IsFalse(old.Anchored);
            Assert.AreEqual(OrderType.Hold, old.order);
            Assert.IsTrue(BaseRecovery.AllInTakes(old.order, old.Anchored), "the all-in still takes it");
            var fx = GameObject.Find("Effects");
            if (fx != null) Object.DestroyImmediate(fx);
        }

        [Test]
        public void OrderNamesAreWrittenNotNumbers()
        {
            var w = BuildMatch();
            var s = MatchSnapshot.Capture(gm, w);
            Assert.AreEqual("AttackMove", s.units.Find(u => u.def == "trooper").order);
        }
    }
}

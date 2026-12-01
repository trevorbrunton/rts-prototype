using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace RTS.Tests
{
    /// <summary>
    /// The computer opponent with the faction signatures (story step 3c review): a real AIController thinking in a small
    /// edit-mode world. Moorings: an overrun Drift base flies away when it can, and otherwise keeps the price of a new
    /// base for a worker evacuation. Gate Anchors: the Compact sends idle units through once per trip, never braced ones.
    /// </summary>
    public class AISignatureTests
    {
        [TearDown]
        public void CleanUp()
        {
            if (World.I != null) Object.DestroyImmediate(World.I.gameObject);
            LogAssert.ignoreFailingMessages = false;
        }

        static World NewWorld(FactionDef mine, FactionDef theirs)
        {
            LogAssert.ignoreFailingMessages = true;
            if (World.I != null) Object.DestroyImmediate(World.I.gameObject);
            var w = World.Create(80, 80);
            w.AddPlayer("AI", mine, Color.yellow, false);
            w.AddPlayer("Foe", theirs, Color.blue, false);
            w.elapsed = 200f;
            return w;
        }

        static void Think(World w, AIController ai, int times = 1)
        {
            for (int i = 0; i < times; i++) { w.RefreshVisionNow(); w.RecountSupply(); ai.Tick(3f); }
        }

        // ---------- Moorings ----------

        static FactionDef D => Factions.Drift;

        /// <summary>A Drift base at home site 0, overrun by four Compact Pickets; other base sites as given.</summary>
        static (World w, AIController ai, Building hq) OverrunDrift(params Vector2Int[] otherSites)
        {
            var w = NewWorld(Factions.Drift, Factions.Compact);
            var me = w.players[0]; var foe = w.players[1];
            var home = new Vector2Int(8, 8);
            w.expansionSites.Add(home);
            foreach (var s in otherSites)
            {
                w.expansionSites.Add(s);
                ResourceNode.Create(ResourceType.Ore, s + new Vector2Int(6, 0), 1000);
            }
            var hq = w.SpawnBuilding(D.Building(D.hq), me, home, true);
            hq.hp = hq.maxHp * 0.4f;
            ResourceNode.Create(ResourceType.Ore, home + new Vector2Int(6, 0), 1000);
            for (int i = 0; i < 3; i++) w.SpawnUnit(D.WorkerDef, me, new Vector3(5f + i, 0, 15f)).Stop();
            for (int i = 0; i < 4; i++) w.SpawnUnit(Factions.Compact.Unit("picket"), foe, new Vector3(13f + i * 0.8f, 0, 10f)).HoldPosition();
            me.ore = 500; me.flux = 100;
            var ai = new AIController(w, me, foe, Difficulty.Normal, 1);
            return (w, ai, hq);
        }

        [Test]
        public void AnOverrunMooringCastsOffAndHeadsForAFreeSite()
        {
            var far = new Vector2Int(60, 60);
            var (w, ai, hq) = OverrunDrift(far);
            Think(w, ai);
            Assert.IsTrue(hq.Adrift, "it cast off");
            Assert.IsTrue(hq.HasMoorSite);
            Assert.AreEqual(far, hq.MoorSite);
            Assert.AreEqual(1, ai.stats.relocations);
            Assert.AreEqual(0, ai.stats.evacuations, "no worker sent to build a new base");
            Assert.IsFalse(ai.KeepingRebuildFunds, "a relocation is under way: no base to save for");
        }

        [Test]
        public void WhenItCannotRelocateItKeepsTheRebuildFundsAndEvacuatesAWorker()
        {
            var far = new Vector2Int(60, 60);
            var (w, ai, hq) = OverrunDrift(far);
            ai.LastRelocation = w.elapsed - 10f;   // moved only 10 s ago: too soon to move again
            Think(w, ai);
            Assert.IsFalse(hq.Adrift);
            Assert.AreEqual(0, ai.stats.relocations);
            Assert.IsTrue(ai.KeepingRebuildFunds, "the price of a new base is kept for the evacuation");
            Assert.AreEqual(1, ai.stats.evacuations, "a worker sets off to build elsewhere instead");
        }

        [Test]
        public void WithNowhereToGoItKeepsTheRebuildFunds()
        {
            var (w, ai, hq) = OverrunDrift();   // no other base site
            Think(w, ai);
            Assert.IsFalse(hq.Adrift);
            Assert.IsTrue(ai.KeepingRebuildFunds);
        }

        [Test]
        public void ASiteTakenOnTheWayIsReplacedByAnother()
        {
            var a = new Vector2Int(60, 60); var b = new Vector2Int(60, 20);
            var (w, ai, hq) = OverrunDrift(a, b);
            Think(w, ai);
            Assert.IsTrue(hq.HasMoorSite);
            var first = hq.MoorSite;
            w.SpawnBuilding(Factions.Compact.Building(Factions.Compact.supply), w.players[1], first + new Vector2Int(1, 1), true);
            for (int i = 0; i < 1200 && hq.HasMoorSite; i++) hq.Step(0.1f);
            Assert.IsTrue(hq.Adrift);
            Assert.IsFalse(hq.HasMoorSite, "refused on arrival");
            Think(w, ai);
            Assert.IsTrue(hq.HasMoorSite, "the computer picked somewhere else");
            Assert.AreNotEqual(first, hq.MoorSite);
            var newCentre = new Vector3(hq.MoorSite.x + 2f, 0, hq.MoorSite.y + 2f);
            foreach (var u in w.units)
                if (u.owner == w.players[0] && u.IsWorker && u.order == OrderType.Move)
                    Assert.Less(Unit.Dist2D(u.destination, newCentre), 3f, "workers still on their way follow the base to its new site");
            for (int i = 0; i < 1200 && hq.Adrift; i++) hq.Step(0.1f);
            Assert.IsFalse(hq.Adrift, "and moored there");
        }

        // ---------- Gate Anchors ----------

        [Test]
        public void AHurtUnitOnItsWayToAGateIsNotPulledBack()
        {
            var w = NewWorld(Factions.Compact, Factions.Drift);
            var me = w.players[0]; var foe = w.players[1];
            w.expansionSites.Add(new Vector2Int(6, 6));
            w.SpawnBuilding(C.Building(C.hq), me, new Vector2Int(6, 6), true);
            for (int i = 0; i < 3; i++) w.SpawnUnit(C.WorkerDef, me, new Vector3(5f + i, 0, 14f)).Stop();
            var gate = C.Building(C.gate);
            w.SpawnBuilding(gate, me, new Vector2Int(12, 6), true);
            var far = w.SpawnBuilding(gate, me, new Vector2Int(60, 60), true);
            var hurt = w.SpawnUnit(C.Unit("picket"), me, new Vector3(50f, 0, 50f));
            hurt.hp = hurt.maxHp * 0.15f;
            hurt.Transit(far);
            for (int i = 0; i < 3; i++) w.SpawnUnit(D.Unit("deckhand"), foe, new Vector3(53f + i, 0, 50f)).HoldPosition();   // close by
            var ai = new AIController(w, me, foe, Difficulty.Hard, 1);   // Hard pulls hurt units back
            Assert.IsTrue(ai.profile.pullBackHurt);
            Think(w, ai, 3);
            Assert.AreEqual(OrderType.Transit, hurt.order, "the gate trip is kept: pull-back and gate dispatch agree");
            Assert.AreSame(far, hurt.TransitAnchor);
        }

        static FactionDef C => Factions.Compact;

        [Test]
        public void TheComputerSendsIdleUnitsThroughOncePerTripAndNeverBracedOnes()
        {
            var w = NewWorld(Factions.Compact, Factions.Drift);
            var me = w.players[0]; var foe = w.players[1];
            w.expansionSites.Add(new Vector2Int(6, 6));
            w.SpawnBuilding(C.Building(C.hq), me, new Vector2Int(6, 6), true);
            var gate = C.Building(C.gate);
            var near = w.SpawnBuilding(gate, me, new Vector2Int(12, 6), true);
            var far = w.SpawnBuilding(gate, me, new Vector2Int(66, 66), true);
            for (int i = 0; i < 3; i++) w.SpawnUnit(C.WorkerDef, me, new Vector3(5f + i, 0, 14f)).Stop();   // scouts come from these
            var idle = w.SpawnUnit(C.Unit("picket"), me, new Vector3(64f, 0, 63f));
            var held = w.SpawnUnit(C.Unit("picket"), me, new Vector3(63f, 0, 63f));
            held.HoldPosition();
            var braced = w.SpawnUnit(C.Unit("gantry"), me, new Vector3(62f, 0, 64f));
            braced.RestoreAnchor(false);
            for (int i = 0; i < 4; i++) w.SpawnUnit(D.Unit("deckhand"), foe, new Vector3(16f + i, 0, 12f)).HoldPosition();
            var ai = new AIController(w, me, foe, Difficulty.Normal, 1);

            Think(w, ai);
            Assert.AreEqual(OrderType.Transit, idle.order, "the idle picket goes through");
            Assert.AreSame(far, idle.TransitAnchor, "in at the far anchor, out next to the fight at " + near.def.name);
            Assert.AreEqual(OrderType.Hold, held.order, "a unit on Hold is left alone");
            Assert.AreNotEqual(OrderType.Transit, braced.order, "a braced Gantry is not ordered off its brace");
            Assert.AreEqual(1, ai.stats.transits);

            // later thinks: the same trip is neither re-ordered nor counted again (the AI may unbrace the Gantry on its own
            // and then send it, which is a second trip)
            Think(w, ai, 3);
            Assert.AreSame(far, idle.TransitAnchor);
            Assert.AreEqual(OrderType.Hold, held.order);
            int expected = 1 + (braced.order == OrderType.Transit ? 1 : 0);
            Assert.AreEqual(expected, ai.stats.transits, "each trip counted once");
        }
    }
}

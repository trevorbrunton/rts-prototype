using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace RTS.Tests
{
    /// <summary>
    /// Gate Anchors (story step 3c), the Compact's signature: two finished anchors link, and a unit that steps into one
    /// comes out at the other after a short delay. Checked in a small edit-mode world stepped by hand.
    /// </summary>
    public class GateAnchorTests
    {
        static FactionDef C => Factions.Compact;
        static BuildingDef Gate => C.Building(C.gate);

        [TearDown]
        public void CleanUp()
        {
            if (World.I != null) Object.DestroyImmediate(World.I.gameObject);
            LogAssert.ignoreFailingMessages = false;
        }

        static World NewWorld()
        {
            LogAssert.ignoreFailingMessages = true;
            if (World.I != null) Object.DestroyImmediate(World.I.gameObject);
            var w = World.Create(40, 40);
            w.AddPlayer("Compact", Factions.Compact, Color.blue, false);
            w.AddPlayer("Drift", Factions.Drift, Color.yellow, false);
            return w;
        }

        /// <summary>Steps the units and structures together, as the game does each frame.</summary>
        static void Step(World w, float seconds, float dt = 0.05f)
        {
            for (float t = 0f; t < seconds - 1e-4f; t += dt)
            {
                foreach (var u in new List<Unit>(w.units)) u.Step(dt);
                foreach (var b in new List<Building>(w.buildings)) b.Step(dt);
            }
        }

        // ---------- data and menu ----------

        [Test]
        public void TheCompactHaveAGateAnchorAndNobodyElseDoes()
        {
            Assert.AreEqual("gate_anchor", C.gate);
            Assert.AreEqual("Gate Anchor", Gate.name);
            Assert.IsTrue(Gate.gateLink);
            Assert.AreEqual(2, Gate.maxCount, "a pair: one link");
            CollectionAssert.Contains(C.buildMenu, "gate_anchor");
            foreach (var f in new[] { Factions.Drift, Factions.Seamkin })
            {
                Assert.IsNull(f.gate);
                foreach (var b in f.buildings.Values) Assert.IsFalse(b.gateLink, b.id);
            }
            Assert.Greater(GateTuning.TransitDelay, 0f);
        }

        [Test]
        public void TheCooldownGrowsWithTheUnitsSize()
        {
            Assert.AreEqual(GateTuning.CooldownPerSupply, GateRules.Cooldown(C.Unit("picket")), 1e-4);
            Assert.AreEqual(3f * GateTuning.CooldownPerSupply, GateRules.Cooldown(C.Unit("gantry")), 1e-4);
        }

        [Test]
        public void ALongBuildMenuIsSplitIntoPages()
        {
            Assert.Greater(C.buildMenu.Count, CommandCard.BuildSlots, "the Compact's menu no longer fits on one card");
            var first = CommandCard.BuildMenuPage(C.buildMenu, 0, out bool paged);
            Assert.IsTrue(paged);
            Assert.AreEqual(CommandCard.BuildSlots - 1, first.Count, "the last slot turns the page");
            var second = CommandCard.BuildMenuPage(C.buildMenu, 1, out paged);
            Assert.IsTrue(paged);
            var all = new List<string>(first); all.AddRange(second);
            CollectionAssert.AreEqual(C.buildMenu, all, "every structure is on one page or the other, in order");
            Assert.AreEqual(first, CommandCard.BuildMenuPage(C.buildMenu, 2, out _), "pages wrap round");

            var short_ = CommandCard.BuildMenuPage(Factions.Seamkin.buildMenu, 0, out paged);
            Assert.IsFalse(paged, "five fit without pages");
            CollectionAssert.AreEqual(Factions.Seamkin.buildMenu, short_);
        }

        [Test]
        public void OnlyTwoAnchorsMayStand()
        {
            var w = NewWorld();
            var me = w.players[0];
            w.SpawnBuilding(C.Building(C.barracks), me, new Vector2Int(2, 30), true);   // the anchor needs a Muster Yard
            w.SpawnBuilding(Gate, me, new Vector2Int(5, 5), true);
            Assert.IsTrue(w.CanPlace(Gate, new Vector2Int(30, 30), me, out var why), why);
            w.SpawnBuilding(Gate, me, new Vector2Int(30, 30), false);
            Assert.IsFalse(w.CanPlace(Gate, new Vector2Int(15, 15), me, out why), "a third is refused, even while the second is going up");
            StringAssert.Contains("Gate Anchor", why);
        }

        // ---------- transit ----------

        [Test]
        public void TransitMovesAUnitToTheLinkedAnchor()
        {
            var w = NewWorld();
            var me = w.players[0];
            var a = w.SpawnBuilding(Gate, me, new Vector2Int(5, 5), true);
            var b = w.SpawnBuilding(Gate, me, new Vector2Int(32, 32), true);
            Assert.AreSame(b, a.GatePartner);
            Assert.AreSame(a, b.GatePartner);
            var u = w.SpawnUnit(C.Unit("picket"), me, new Vector3(10f, 0, 6f));
            u.Transit(a);
            Assert.AreEqual(OrderType.Transit, u.order);

            bool wasInGate = false, wasUntargetable = false;
            for (int i = 0; i < 400 && !(wasInGate && !u.InGate); i++)
            {
                Step(w, 0.05f);
                if (u.InGate) { wasInGate = true; if (!u.Targetable) wasUntargetable = true; }
            }
            Assert.IsTrue(wasInGate, "it stepped into the anchor");
            Assert.IsTrue(wasUntargetable, "nothing can hit it on the way");
            Assert.IsFalse(u.InGate);
            Assert.Less(b.EdgeDistance(u.Pos), 3f, "it came out at the other anchor");
            Assert.AreEqual(OrderType.Idle, u.order);
            Assert.IsTrue(u.Targetable);
        }

        [Test]
        public void TheTripTakesTheTransitDelay()
        {
            var w = NewWorld();
            var me = w.players[0];
            var a = w.SpawnBuilding(Gate, me, new Vector2Int(5, 5), true);
            w.SpawnBuilding(Gate, me, new Vector2Int(32, 32), true);
            var u = w.SpawnUnit(C.Unit("picket"), me, new Vector3(8f, 0, 6f));
            Assert.IsTrue(a.TryAccept(u, out var why), why);
            Assert.IsTrue(u.InGate);
            Step(w, GateTuning.TransitDelay * 0.8f);
            Assert.IsTrue(u.InGate, "still on the way");
            Assert.Less(Unit.Dist2D(u.Pos, a.Center), 5f);
            Step(w, GateTuning.TransitDelay * 0.4f);
            Assert.IsFalse(u.InGate);
            Assert.Greater(Unit.Dist2D(u.Pos, a.Center), 20f);
        }

        [Test]
        public void NothingHappensWithOnlyOneAnchor()
        {
            var w = NewWorld();
            var me = w.players[0];
            var a = w.SpawnBuilding(Gate, me, new Vector2Int(5, 5), true);
            var unfinished = w.SpawnBuilding(Gate, me, new Vector2Int(32, 32), false);
            Assert.IsNull(a.GatePartner, "an anchor still going up doesn't link");
            Assert.IsNull(unfinished.GatePartner);
            var u = w.SpawnUnit(C.Unit("picket"), me, new Vector3(8f, 0, 6f));
            Assert.IsFalse(a.TryAccept(u, out var why));
            Assert.IsFalse(string.IsNullOrEmpty(why));
            u.Transit(a);
            Step(w, 5f);
            Assert.IsFalse(u.InGate);
            Assert.AreEqual(OrderType.Idle, u.order, "the order is dropped");
            Assert.Less(Unit.Dist2D(u.Pos, a.Center), 6f, "still at home");
        }

        [Test]
        public void TheCooldownIsRespected()
        {
            var w = NewWorld();
            var me = w.players[0];
            var a = w.SpawnBuilding(Gate, me, new Vector2Int(5, 5), true);
            w.SpawnBuilding(Gate, me, new Vector2Int(32, 32), true);
            var first = w.SpawnUnit(C.Unit("gantry"), me, new Vector3(8f, 0, 6f));
            var second = w.SpawnUnit(C.Unit("picket"), me, new Vector3(8f, 0, 7.5f));
            Assert.IsTrue(a.TryAccept(first, out var why), why);
            float cd = GateRules.Cooldown(C.Unit("gantry"));
            Assert.AreEqual(cd, a.GateCooldownLeft, 1e-4);
            Assert.IsFalse(a.TryAccept(second, out why), "recharging");
            Assert.IsFalse(second.InGate);

            // a unit sent meanwhile waits at the anchor and goes once it is ready
            second.Transit(a);
            Step(w, cd * 0.5f);
            Assert.IsFalse(second.InGate, "waits for the anchor");
            Assert.AreEqual(OrderType.Transit, second.order);
            Step(w, cd * 0.5f + 0.3f);
            Assert.IsTrue(second.InGate || Unit.Dist2D(second.Pos, a.Center) > 20f, "goes once the anchor is ready");
        }

        [Test]
        public void DestroyingAnAnchorBreaksTheLink()
        {
            var w = NewWorld();
            var me = w.players[0];
            var a = w.SpawnBuilding(Gate, me, new Vector2Int(5, 5), true);
            var b = w.SpawnBuilding(Gate, me, new Vector2Int(32, 32), true);
            var traveller = w.SpawnUnit(C.Unit("picket"), me, new Vector3(8f, 0, 6f));
            Assert.IsTrue(a.TryAccept(traveller, out var why), why);
            var start = traveller.Pos;

            b.TakeDamage(99999f, null);
            Assert.IsFalse(b.alive);
            Assert.IsNull(a.GatePartner, "the link is gone");
            Step(w, GateTuning.TransitDelay + 0.2f);
            Assert.IsFalse(traveller.InGate);
            Assert.Less(Unit.Dist2D(traveller.Pos, start), 3f, "a unit on the way comes back out where it went in");
            Assert.IsTrue(traveller.alive);

            var late = w.SpawnUnit(C.Unit("picket"), me, new Vector3(9f, 0, 6f));
            Assert.IsFalse(a.TryAccept(late, out _));
        }

        [Test]
        public void DestroyingTheEntryAnchorMidTripAlsoSendsTheUnitBackOut()
        {
            var w = NewWorld();
            var me = w.players[0];
            var a = w.SpawnBuilding(Gate, me, new Vector2Int(5, 5), true);
            var b = w.SpawnBuilding(Gate, me, new Vector2Int(32, 32), true);
            var traveller = w.SpawnUnit(C.Unit("picket"), me, new Vector3(8f, 0, 6f));
            Assert.IsTrue(a.TryAccept(traveller, out var why), why);
            var start = traveller.Pos;
            a.TakeDamage(99999f, null);   // the anchor it went in by
            Assert.IsFalse(a.alive);
            Step(w, GateTuning.TransitDelay + 0.2f);
            Assert.IsFalse(traveller.InGate);
            Assert.Less(Unit.Dist2D(traveller.Pos, start), 3f, "one rule: either anchor falling sends it back out where it went in");
            Assert.Greater(b.EdgeDistance(traveller.Pos), 10f);
        }

        [Test]
        public void BothAnchorsDyingMidTripLeavesTheUnitAtItsEntrySpot()
        {
            var w = NewWorld();
            var me = w.players[0];
            var a = w.SpawnBuilding(Gate, me, new Vector2Int(5, 5), true);
            var b = w.SpawnBuilding(Gate, me, new Vector2Int(32, 32), true);
            var traveller = w.SpawnUnit(C.Unit("picket"), me, new Vector3(8f, 0, 6f));
            Assert.IsTrue(a.TryAccept(traveller, out var why), why);
            var start = traveller.Pos;
            a.TakeDamage(99999f, null); b.TakeDamage(99999f, null);
            Step(w, GateTuning.TransitDelay + 0.2f);
            Assert.IsFalse(traveller.InGate);
            Assert.IsTrue(traveller.alive);
            Assert.Less(Unit.Dist2D(traveller.Pos, start), 3f);
        }

        [Test]
        public void TransitAgainIsIgnoredForUnitsInTheGateOrOnTheirWay()
        {
            var w = NewWorld();
            var me = w.players[0];
            var a = w.SpawnBuilding(Gate, me, new Vector2Int(5, 5), true);
            var b = w.SpawnBuilding(Gate, me, new Vector2Int(32, 32), true);
            var rider = w.SpawnUnit(C.Unit("picket"), me, new Vector3(8f, 0, 6f));
            var walker = w.SpawnUnit(C.Unit("picket"), me, new Vector3(20f, 0, 20f));
            Assert.IsTrue(a.TryAccept(rider, out var why), why);
            rider.Transit(a);   // pressing N again while it is inside
            Assert.AreNotEqual(OrderType.Transit, rider.order, "no second trip queued from inside the gate");
            walker.Transit(b);
            walker.Transit(a);   // a second press picks the nearest anchor again, maybe another one
            Assert.AreSame(b, walker.TransitAnchor, "a unit already on its way keeps its trip");
            Step(w, GateTuning.TransitDelay + 0.3f);
            Assert.Less(b.EdgeDistance(rider.Pos), 3f);
            Step(w, 6f);
            Assert.Less(b.EdgeDistance(rider.Pos), 3f, "it stays at the far end instead of going back through");
        }

        [Test]
        public void AUnitInTheGateShowsNothingAtTheAnchorAndSaysSo()
        {
            var w = NewWorld();
            var me = w.players[0];
            var a = w.SpawnBuilding(Gate, me, new Vector2Int(5, 5), true);
            var b = w.SpawnBuilding(Gate, me, new Vector2Int(32, 32), true);
            var rigger = w.SpawnUnit(C.WorkerDef, me, new Vector3(8f, 0, 6f));
            rigger.carry = 5; rigger.carryType = ResourceType.Ore;
            rigger.Step(0.05f);   // shows its cargo
            Assert.IsTrue(a.TryAccept(rigger, out var why), why);
            rigger.MoveTo(new Vector3(30f, 0, 25f));   // an order given on the way waits until it is out
            Step(w, 0.2f);
            foreach (var r in rigger.GetComponentsInChildren<Renderer>())
                if (rigger.selectionRing == null || r.gameObject != rigger.selectionRing)
                    Assert.IsFalse(r.gameObject.activeInHierarchy, r.gameObject.name + " still shows at the anchor");
            Assert.AreEqual("In the gate", HUD.OrderText(rigger), "not Moving while inside");
            Assert.AreEqual(OrderType.Move, rigger.order, "the order is kept");
            Step(w, GateTuning.TransitDelay);
            Assert.IsFalse(rigger.InGate);
            Assert.AreEqual("Moving", HUD.OrderText(rigger), "and runs once it is out");
            int shown = 0;
            foreach (var r in rigger.GetComponentsInChildren<Renderer>()) if (r.gameObject.activeInHierarchy) shown++;
            Assert.Greater(shown, 0, "visible again");
            Assert.Less(b.EdgeDistance(rigger.Pos), 6f);
        }

        [Test]
        public void ALoadedWorkerWalkingIntoTheGateHidesItsCargoForTheWholeTrip()
        {
            // CodeRabbit on PR #7: entering through Transit inside Step hid the cargo cube, then the carry refresh at the
            // end of the same Step showed it again for the whole trip
            var w = NewWorld();
            var me = w.players[0];
            var a = w.SpawnBuilding(Gate, me, new Vector2Int(5, 5), true);
            w.SpawnBuilding(Gate, me, new Vector2Int(32, 32), true);
            var rigger = w.SpawnUnit(C.WorkerDef, me, new Vector3(10f, 0, 6f));
            rigger.carry = 5; rigger.carryType = ResourceType.Ore;
            rigger.Step(0.05f);
            var cube = CargoCube(rigger);
            Assert.IsNotNull(cube, "a worker has a cargo cube");
            Assert.IsTrue(cube.activeSelf, "shown while carrying");
            rigger.Transit(a);
            for (int i = 0; i < 400 && !rigger.InGate; i++) Step(w, 0.05f);
            Assert.IsTrue(rigger.InGate, "it walked into the gate");
            Assert.IsFalse(cube.activeSelf, "hidden on the Step it went in");
            Step(w, GateTuning.TransitDelay * 0.5f);
            Assert.IsTrue(rigger.InGate);
            Assert.IsFalse(cube.activeSelf, "and for the rest of the trip");
        }

        static GameObject CargoCube(Unit u)
        {
            var f = typeof(Unit).GetField("carryVisual", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            return f?.GetValue(u) as GameObject;
        }

        [Test]
        public void AnEnemyCannotUseYourAnchors()
        {
            var w = NewWorld();
            var me = w.players[0];
            var a = w.SpawnBuilding(Gate, me, new Vector2Int(5, 5), true);
            w.SpawnBuilding(Gate, me, new Vector2Int(32, 32), true);
            var raider = w.SpawnUnit(Factions.Drift.Unit("deckhand"), w.players[1], new Vector3(8f, 0, 6f));
            Assert.IsFalse(a.TryAccept(raider, out _));
        }

        // ---------- the computer ----------

        [Test]
        public void TheComputerTransitsOnlyWhenTheGateSavesALongWalk()
        {
            Assert.IsTrue(GatePlanner.ShouldTransit(60f, 15f));
            Assert.IsFalse(GatePlanner.ShouldTransit(15f, 5f), "short walks are walked");
            Assert.IsFalse(GatePlanner.ShouldTransit(60f, 50f), "the gate barely helps");
        }
        [Test]
        public void AnAllysAnchorsCarryYourUnitsButAnEnemysDont()
        {
            var w = NewWorld();
            var colony = w.players[0]; var other = w.players[1];
            var drift = w.AddPlayer("Drift", Factions.Drift, Color.yellow, false);
            drift.team = colony.team;   // Borrowed Hulls: the colony lends its anchors
            var a = w.SpawnBuilding(Gate, colony, new Vector2Int(5, 5), true);
            w.SpawnBuilding(Gate, colony, new Vector2Int(32, 32), true);
            var foe = w.SpawnUnit(Factions.Compact.Unit("picket"), other, new Vector3(8f, 0, 8f));
            Assert.IsFalse(a.TryAccept(foe, out var why), "an enemy can't use them");
            foe.Transit(a);
            Assert.AreNotEqual(OrderType.Transit, foe.order, "nor walk to them for a trip");
            var ship = w.SpawnUnit(Factions.Drift.WorkerDef, drift, new Vector3(8f, 0, 6f));
            Assert.IsTrue(a.TryAccept(ship, out why), why);
            Assert.IsTrue(ship.InGate);
        }
    }
}

using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace RTS.Tests
{
    /// <summary>
    /// Moorings (story step 3c), the Drift's signature: the finished Mooring casts off, drifts as a slow hulk and
    /// moors again somewhere else (only the Mooring, since 2 Dec 2026). Checked in a small edit-mode world stepped by hand.
    /// </summary>
    public class MooringTests
    {
        static FactionDef D => Factions.Drift;

        [TearDown]
        public void CleanUp()
        {
            if (World.I != null) Object.DestroyImmediate(World.I.gameObject);
            LogAssert.ignoreFailingMessages = false;
        }

        /// <summary>A 40x40 world with the Drift in slot 0 and the Compact in slot 1 (no human: no HUD or sound).</summary>
        static World NewWorld()
        {
            // building units removes primitive colliders with Destroy, which Unity reports as an error outside play mode
            LogAssert.ignoreFailingMessages = true;
            if (World.I != null) Object.DestroyImmediate(World.I.gameObject);
            var w = World.Create(40, 40);
            w.AddPlayer("Drift", Factions.Drift, Color.yellow, false);
            w.AddPlayer("Compact", Factions.Compact, Color.blue, false);
            return w;
        }

        static void Step(Building b, float seconds, float dt = 0.1f)
        {
            for (float t = 0f; t < seconds - 1e-4f; t += dt) b.Step(dt);
        }

        static bool AllBlocked(World w, Vector2Int c, int size)
        {
            for (int y = c.y; y < c.y + size; y++)
                for (int x = c.x; x < c.x + size; x++)
                    if (!w.grid.IsBlocked(x, y)) return false;
            return true;
        }
        static bool AllFree(World w, Vector2Int c, int size)
        {
            for (int y = c.y; y < c.y + size; y++)
                for (int x = c.x; x < c.x + size; x++)
                    if (w.grid.IsBlocked(x, y)) return false;
            return true;
        }

        // ---------- data ----------

        [Test]
        public void OnlyTheMooringCanCastOff()
        {
            // Trevor, 2 Dec 2026: only the Mooring casts off (simpler on a phone, easier to balance)
            foreach (var b in D.buildings.Values)
                if (b.id == D.hq) Assert.Greater(b.liftSpeed, 0f, b.id);
                else Assert.AreEqual(0f, b.liftSpeed, b.id + " no longer casts off");
            foreach (var f in new[] { Factions.Compact, Factions.Seamkin })
                foreach (var b in f.buildings.Values) Assert.AreEqual(0f, b.liftSpeed, b.id);
            Assert.Less(D.Building(D.hq).liftSpeed, D.WorkerDef.speed, "a slow hulk");
            Assert.Greater(MooringTuning.SettleTime, 0f);
        }

        // ---------- cells ----------

        [Test]
        public void CastingOffFreesTheCellsAndMooringClaimsTheNewOnes()
        {
            var w = NewWorld();
            var from = new Vector2Int(6, 6); var to = new Vector2Int(26, 24);
            var m = w.SpawnBuilding(D.Building(D.hq), w.players[0], from, true);
            Assert.IsTrue(AllBlocked(w, from, 4));
            Assert.IsTrue(m.Working);
            Assert.IsFalse(m.Relocated, "built where it stands");

            Assert.IsTrue(m.CastOff(out var why), why);
            Assert.IsTrue(m.Adrift);
            Assert.IsFalse(m.Working);
            Assert.IsTrue(AllFree(w, from, 4), "the old footprint is open ground again");
            Assert.IsFalse(m.CastOff(out _), "already adrift");

            Assert.IsTrue(m.MoorAt(to, out why), why);
            for (int i = 0; i < 600 && m.Adrift; i++) m.Step(0.1f);
            Assert.IsFalse(m.Adrift, "moored at the end of the trip");
            Assert.AreEqual(to, m.cell);
            Assert.IsTrue(AllBlocked(w, to, 4), "the new footprint is claimed");
            Assert.IsTrue(AllFree(w, from, 4));
            Assert.AreEqual(to.x + 2f, m.Center.x, 1e-3); Assert.AreEqual(to.y + 2f, m.Center.z, 1e-3);
            Assert.IsTrue(m.Settling, "settles before it works again");
            Assert.IsTrue(m.Relocated, "it has moored somewhere new");
            Assert.IsFalse(m.Working);
            Step(m, MooringTuning.SettleTime + 0.2f);
            Assert.IsTrue(m.Working);
        }

        [Test]
        public void MooringStraightFromTheGroundCastsOffFirstAndMayOverlapItsOwnFootprint()
        {
            var w = NewWorld();
            var m = w.SpawnBuilding(D.Building(D.hq), w.players[0], new Vector2Int(10, 10), true);
            Assert.IsTrue(m.MoorAt(new Vector2Int(11, 10), out var why), why);
            Assert.IsTrue(m.Adrift);
            Step(m, 20f);
            Assert.IsFalse(m.Adrift);
            Assert.IsTrue(AllBlocked(w, new Vector2Int(11, 10), 4));
            Assert.IsFalse(w.grid.IsBlocked(10, 10), "the cell it left is free");
        }

        [Test]
        public void AnInvalidSiteIsRefused()
        {
            var w = NewWorld();
            var me = w.players[0];
            var m = w.SpawnBuilding(D.Building(D.hq), me, new Vector2Int(6, 6), true);
            w.SpawnBuilding(D.Building(D.barracks), me, new Vector2Int(20, 20), true);
            w.grid.SetRect(30, 5, 3, 3, 1);   // rocks

            Assert.IsFalse(m.MoorAt(new Vector2Int(19, 19), out var why), "on another structure");
            Assert.IsFalse(string.IsNullOrEmpty(why));
            Assert.IsFalse(m.MoorAt(new Vector2Int(29, 4), out _), "on rocks");
            Assert.IsFalse(m.MoorAt(new Vector2Int(37, 37), out _), "off the map edge");
            Assert.IsFalse(m.Adrift, "a refused order doesn't cast off");
            Assert.IsTrue(AllBlocked(w, new Vector2Int(6, 6), 4));
        }

        [Test]
        public void ASiteTakenDuringTheTripIsRefusedOnArrival()
        {
            var w = NewWorld();
            var me = w.players[0];
            var m = w.SpawnBuilding(D.Building(D.hq), me, new Vector2Int(4, 4), true);
            var site = new Vector2Int(28, 28);
            Assert.IsTrue(m.MoorAt(site, out var why), why);
            w.SpawnBuilding(D.Building(D.supply), me, new Vector2Int(29, 29), true);   // put down while it drifts
            Step(m, 60f);
            Assert.IsTrue(m.Adrift, "it stays adrift rather than land on top of something");
            Assert.IsFalse(m.HasMoorSite);
            Assert.IsTrue(w.grid.IsBlocked(29, 29), "the other structure keeps its cells");
            Assert.IsFalse(w.grid.IsBlocked(28, 28));
            // CodeRabbit on PR #7: it used to finish the trip to the site centre and hover over the newcomer's footprint
            var rest = w.grid.WorldToCell(m.Center);
            Assert.IsFalse(w.grid.IsBlocked(rest), "it came to rest over open ground, at " + m.Center);
            Assert.IsTrue(w.grid.OnMainGround(rest), "on the main ground");
        }

        [Test]
        public void AHulkWhoseDriftTargetIsBuiltOnStopsOnOpenGround()
        {
            // CodeRabbit on PR #7: only a hulk with a mooring site re-checked its target on arrival; a plain drift order
            // whose target was built on mid-trip ended with the hulk hovering over the newcomer's footprint
            var w = NewWorld();
            var me = w.players[0];
            var m = w.SpawnBuilding(D.Building(D.hq), me, new Vector2Int(4, 4), true);
            Assert.IsTrue(m.CastOff(out var why), why);
            Assert.IsTrue(m.DriftTo(new Vector3(30.5f, 0, 30.5f)));
            Step(m, 1f);
            w.SpawnBuilding(Factions.Compact.Building(Factions.Compact.supply), w.players[1], new Vector2Int(29, 29), true);   // put down while it drifts
            Step(m, 60f);
            Assert.IsTrue(m.Adrift, "still adrift: it was only moved");
            var rest = w.grid.WorldToCell(m.Center);
            Assert.IsFalse(w.grid.IsBlocked(rest), "it came to rest over open ground, at " + m.Center);
            Assert.IsTrue(w.grid.OnMainGround(rest), "on the main ground");
            var stop = m.Center;
            Step(m, 5f);
            Assert.Less(Vector3.Distance(stop, m.Center), 0.01f, "and stays there: one retarget, no wandering");
        }

        [Test]
        public void AHulkAtRestMovesOffAStructureBuiltUnderIt()
        {
            // a hulk holds no cells, so something can be put down under one that has stopped
            var w = NewWorld();
            var me = w.players[0];
            var m = w.SpawnBuilding(D.Building(D.hq), me, new Vector2Int(4, 4), true);
            Assert.IsTrue(m.CastOff(out var why), why);
            Assert.IsTrue(m.DriftTo(new Vector3(20.5f, 0, 20.5f)));
            Step(m, 60f);
            Assert.Less(Vector3.Distance(m.Center, new Vector3(20.5f, 0, 20.5f)), 0.05f, "arrived");
            w.SpawnBuilding(Factions.Compact.Building(Factions.Compact.supply), w.players[1], new Vector2Int(19, 19), true);
            Step(m, 30f);
            var rest = w.grid.WorldToCell(m.Center);
            Assert.IsFalse(w.grid.IsBlocked(rest), "it moved off the newcomer, to " + m.Center);
            Assert.IsTrue(w.grid.OnMainGround(rest));
        }

        [Test]
        public void OnlyAFinishedMooringCastsOff()
        {
            var w = NewWorld();
            var site = w.SpawnBuilding(D.Building(D.hq), w.players[0], new Vector2Int(10, 10), false);
            Assert.IsFalse(site.CastOff(out var why));
            StringAssert.Contains("construction", why);
            var ids = new[] { D.supply, D.barracks, D.foundry, D.turret };
            for (int i = 0; i < ids.Length; i++)
            {
                var id = ids[i];
                var other = w.SpawnBuilding(D.Building(id), w.players[0], new Vector2Int(20, 4 + 8 * i), true);
                Assert.IsFalse(other.CastOff(out why), id + " doesn't cast off");
                StringAssert.Contains("can't cast off", why);
                Assert.IsFalse(other.Adrift);
                Assert.IsFalse(other.MoorAt(new Vector2Int(30, 30), out _), id + " can't be sent to moor either");
            }
            var compact = w.SpawnBuilding(Factions.Compact.Building(Factions.Compact.supply), w.players[1], new Vector2Int(30, 4), true);
            Assert.IsFalse(compact.CastOff(out _), "the Compact's structures don't lift");
        }

        [Test]
        public void AHulkDiesWithoutTouchingTheGridUnderIt()
        {
            var w = NewWorld();
            var m = w.SpawnBuilding(D.Building(D.hq), w.players[0], new Vector2Int(10, 10), true);
            Assert.IsTrue(m.CastOff(out _));
            m.DriftTo(new Vector3(21f, 0, 21f));
            Step(m, 20f);
            w.grid.SetRect(20, 20, 2, 2, 1);   // rocks under where it hovers
            m.TakeDamage(9999f, null);
            Assert.IsFalse(m.alive);
            Assert.IsTrue(w.grid.IsBlocked(20, 20), "terrain under a hulk stays terrain");
        }

        // ---------- what stops while adrift ----------

        [Test]
        public void NoProductionSupplyOrDropOffWhileAdriftAndTheQueueResumes()
        {
            var w = NewWorld();
            var me = w.players[0];
            me.ore = 1000;
            var m = w.SpawnBuilding(D.Building(D.hq), me, new Vector2Int(6, 6), true);
            w.RecountSupply();
            Assert.AreEqual(D.Building(D.hq).supplyProvided, me.supplyCap);
            Assert.IsTrue(m.Enqueue(D.WorkerDef, out var why), why);
            Step(m, 2f);
            float timer = m.prodTimer;
            Assert.Greater(timer, 0f);

            Assert.IsTrue(m.CastOff(out why), why);
            Assert.IsFalse(m.CanTrain(D.WorkerDef, out why), "no new units while adrift");
            Assert.IsFalse(string.IsNullOrEmpty(why));
            Step(m, D.WorkerDef.buildTime + 2f);
            Assert.AreEqual(0, w.units.Count, "the queue is paused");
            Assert.AreEqual(1, m.queue.Count);
            Assert.AreEqual(timer, m.prodTimer, 1e-4);
            w.RecountSupply();
            Assert.AreEqual(0, me.supplyCap, "no supply while adrift");
            Assert.IsNull(w.FindNearestDropOff(me, m.Center), "workers can't unload into a hulk");
            Assert.AreSame(m, w.MainBase(me), "it is still the main base");

            Assert.IsTrue(m.MoorAt(new Vector2Int(20, 20), out why), why);
            for (int i = 0; i < 400 && m.Adrift; i++) m.Step(0.1f);
            Assert.IsTrue(m.Settling);
            w.RecountSupply();
            Assert.AreEqual(0, me.supplyCap, "no supply while settling either");
            Assert.IsNull(w.FindNearestDropOff(me, m.Center), "nor cargo");
            Assert.IsTrue(w.HasDropOffAdriftOrSettling(me), "workers carrying cargo wait for it");
            Step(m, 40f);
            Assert.IsFalse(m.Adrift);
            Assert.AreEqual(1, w.units.Count, "the queue picks up where it stopped once settled");
            Assert.AreEqual(0, m.queue.Count);
            Assert.AreSame(m, w.FindNearestDropOff(me, m.Center));
            w.RecountSupply();
            Assert.AreEqual(D.Building(D.hq).supplyProvided, me.supplyCap, "supply again once settled");
        }

        [Test]
        public void AGunMastStaysPutAndKeepsFiring()
        {
            // the Gun Mast cast off and held fire until 2 Dec 2026; now only the Mooring lifts
            var w = NewWorld();
            var mast = w.SpawnBuilding(D.Building(D.turret), w.players[0], new Vector2Int(10, 10), true);
            var foe = w.SpawnUnit(Factions.Compact.Unit("picket"), w.players[1], new Vector3(14f, 0, 11f));
            foe.HoldPosition();
            Assert.IsFalse(mast.CastOff(out _));
            w.RefreshVisionNow();
            float hp = foe.hp;
            Step(mast, 5f);
            Assert.IsTrue(mast.Working);
            Assert.Less(foe.hp, hp, "it fires");
        }

        // ---------- hulks stay within reach ----------

        static bool Reachable(World w, Vector3 p)
        {
            var c = w.grid.WorldToCell(p);
            return !w.grid.IsBlocked(c) && w.grid.HasWayOut(c, 20);
        }

        [Test]
        public void AHulkSentOverRockStopsWhereMeleeCanReachIt()
        {
            var w = NewWorld();
            w.grid.SetRect(20, 20, 12, 12, 1);   // a rock plateau
            var m = w.SpawnBuilding(D.Building(D.hq), w.players[0], new Vector2Int(6, 6), true);
            Assert.IsTrue(m.CastOff(out var why), why);
            m.DriftTo(new Vector3(26f, 0, 26f));   // the middle of the rock
            Step(m, 60f);
            Assert.IsTrue(Reachable(w, m.Center), "it stopped at " + m.Center + ", where units can stand under it");
            Assert.Less(Unit.Dist2D(m.Center, new Vector3(26f, 0, 26f)), 10f, "as close as it could get");
        }

        /// <summary>A ring of rock around a 6x6 pocket (36 open cells: more than a small-room check would ask for).</summary>
        static void SealedPocket(World w, int x0, int y0)
        {
            w.grid.SetRect(x0, y0, 8, 1, 1); w.grid.SetRect(x0, y0 + 7, 8, 1, 1);
            w.grid.SetRect(x0, y0, 1, 8, 1); w.grid.SetRect(x0 + 7, y0, 1, 8, 1);
        }

        [Test]
        public void AHulkNeverStopsInASealedRockPocket()
        {
            var w = NewWorld();
            SealedPocket(w, 20, 20);
            Assert.IsTrue(w.grid.HasWayOut(new Vector2Int(24, 24), 20), "the pocket is roomy: a size check alone would pass it");
            Assert.IsFalse(w.grid.OnMainGround(new Vector2Int(24, 24)), "but it is cut off from the main ground");
            Assert.IsTrue(w.grid.OnMainGround(new Vector2Int(5, 5)));
            var m = w.SpawnBuilding(D.Building(D.hq), w.players[0], new Vector2Int(6, 6), true);
            Assert.IsTrue(m.CastOff(out var why), why);
            m.DriftTo(new Vector3(24f, 0, 24f));
            Step(m, 60f);
            Assert.IsTrue(w.grid.OnMainGround(w.grid.WorldToCell(m.Center)), "it stopped at " + m.Center + ", outside the pocket");
            Assert.IsFalse(m.MoorAt(new Vector2Int(23, 23), out why), "and can't moor inside it");
            StringAssert.Contains("reach", why);
            Assert.IsTrue(m.MoorAt(new Vector2Int(10, 10), out why), "open ground is still fine: " + why);
        }

        [Test]
        public void AHulkSentDeepIntoAPocketWiderThanItsSearchStaysOut()
        {
            // CodeRabbit on PR #7: with no valid cell within the 24-ring search, Reachable returned the unchecked point,
            // so a hulk sent to the middle of a big sealed pocket stopped inside it
            LogAssert.ignoreFailingMessages = true;
            if (World.I != null) Object.DestroyImmediate(World.I.gameObject);
            var w = World.Create(120, 120);
            w.AddPlayer("Drift", Factions.Drift, Color.yellow, false);
            w.AddPlayer("Compact", Factions.Compact, Color.blue, false);
            // a rock ring from 10 to 71: the inside is 60 cells across, so its middle is ~30 cells from open ground
            w.grid.SetRect(10, 10, 62, 1, 1); w.grid.SetRect(10, 71, 62, 1, 1);
            w.grid.SetRect(10, 10, 1, 62, 1); w.grid.SetRect(71, 10, 1, 62, 1);
            Assert.IsFalse(w.grid.OnMainGround(new Vector2Int(40, 40)), "the inside is cut off");
            var m = w.SpawnBuilding(D.Building(D.hq), w.players[0], new Vector2Int(95, 95), true);
            Assert.IsTrue(m.CastOff(out var why), why);
            var start = m.Center;
            Assert.IsFalse(m.DriftTo(new Vector3(40.5f, 0, 40.5f)), "nowhere it could stop near there: the order is refused");
            Step(m, 120f);
            Assert.IsTrue(w.grid.OnMainGround(w.grid.WorldToCell(m.Center)), "it stayed outside, at " + m.Center);
            Assert.Less(Vector3.Distance(m.Center, start), 0.5f, "it kept its old target (where it lifted off)");
            Assert.IsTrue(m.DriftTo(new Vector3(100f, 0, 60f)), "an order to open ground still works");
        }

        [Test]
        public void ATerrainChangeIsSeenByTheMainGroundCheck()
        {
            var w = NewWorld();
            Assert.IsTrue(w.grid.OnMainGround(new Vector2Int(24, 24)));
            SealedPocket(w, 20, 20);
            Assert.IsFalse(w.grid.OnMainGround(new Vector2Int(24, 24)), "recomputed after the rock went in");
            w.grid.SetRect(23, 20, 1, 1, 0);   // a gap in the ring
            Assert.IsTrue(w.grid.OnMainGround(new Vector2Int(24, 24)), "and again after it opened");
            w.SpawnBuilding(D.Building(D.supply), w.players[0], new Vector2Int(30, 30), true);
            Assert.IsTrue(w.grid.OnMainGround(new Vector2Int(31, 31)), "structures don't cut the ground: they can be destroyed");
        }

        [Test]
        public void AHulkSentToTheMapEdgeStopsWhereMeleeCanReachIt()
        {
            var w = NewWorld();
            w.grid.SetRect(0, 0, 40, 1, 1); w.grid.SetRect(0, 0, 1, 40, 1);   // a rock rim, as the maps have
            var m = w.SpawnBuilding(D.Building(D.hq), w.players[0], new Vector2Int(10, 10), true);
            Assert.IsTrue(m.CastOff(out var why), why);
            m.DriftTo(new Vector3(-5f, 0, -5f));
            Step(m, 60f);
            Assert.IsTrue(Reachable(w, m.Center), "it stopped at " + m.Center);
            Assert.IsTrue(m.Adrift, "still adrift: it was only moved");
        }

        [Test]
        public void ADriftingHulkIsSeenWhereItIsNow()
        {
            var w = NewWorld();
            var m = w.SpawnBuilding(D.Building(D.hq), w.players[0], new Vector2Int(5, 5), true);
            var watcher = w.SpawnUnit(Factions.Compact.Unit("picket"), w.players[1], new Vector3(30f, 0, 30f));
            watcher.HoldPosition();
            Assert.IsTrue(m.CastOff(out _));
            m.DriftTo(new Vector3(30f, 0, 26f));
            Step(m, 40f);
            w.RefreshVisionNow();
            Assert.Less(Unit.Dist2D(m.Center, new Vector3(30f, 0, 26f)), 0.2f, "it drifted to the point");
            Assert.IsTrue(w.CanSee(w.players[1], m), "seen where it hovers");
            Assert.IsTrue(w.VisionOf(w.players[0]).IsVisible(new Vector3(30f, 0, 26f)), "it sees from where it is");
            Assert.IsFalse(w.VisionOf(w.players[0]).IsVisible(new Vector3(6f, 0, 6f)), "and no longer from where it was");
        }

        // ---------- Phasing and hulks ----------

        static World PhaseWorld()
        {
            LogAssert.ignoreFailingMessages = true;
            if (World.I != null) Object.DestroyImmediate(World.I.gameObject);
            var w = World.Create(40, 40);
            w.AddPlayer("Drift", Factions.Drift, Color.yellow, false);
            w.AddPlayer("Seamkin", Factions.Seamkin, Color.magenta, false);
            return w;
        }

        [Test]
        public void AHulkAdriftIsNoObstacleToAPhasedUnit()
        {
            var w = PhaseWorld();
            var hulk = w.SpawnBuilding(D.Building(D.hq), w.players[0], new Vector2Int(16, 10), true);
            Assert.IsTrue(hulk.CastOff(out var why), why);   // hovering over cells 16-19, 10-13, which are open again
            var purl = w.SpawnUnit(Factions.Seamkin.Unit("purl"), w.players[1], new Vector3(10.5f, 0, 10.5f));
            var to = new Vector3(16.5f, 0, 10.5f);
            Assert.IsTrue(purl.TryUseAbility(to, out why), why);
            for (int i = 0; i < 80 && purl.Phased; i++) purl.Step(0.05f);
            Assert.IsFalse(purl.Phased);
            Assert.Less(Unit.Dist2D(purl.Pos, to), 0.6f, "it comes out right under the hulk");
        }

        [Test]
        public void AHulkMooringOnAPhasedUnitsExitDoesNotTrapIt()
        {
            var w = PhaseWorld();
            var hulk = w.SpawnBuilding(D.Building(D.hq), w.players[0], new Vector2Int(15, 10), true);
            var purl = w.SpawnUnit(Factions.Seamkin.Unit("purl"), w.players[1], new Vector3(10.5f, 0, 10.5f));
            var to = new Vector3(16.5f, 0, 10.5f);
            Assert.IsTrue(hulk.CastOff(out var why), why);
            Assert.IsTrue(purl.TryUseAbility(to, out why), why);
            Assert.IsTrue(hulk.MoorAt(new Vector2Int(16, 10), out why), why);   // a one-cell drift: it moors on the exit at once
            for (int i = 0; i < 10 && hulk.Adrift; i++) hulk.Step(0.1f);
            Assert.IsFalse(hulk.Adrift);
            Assert.IsTrue(w.grid.IsBlockedWorld(to), "the exit is under the moored structure now");
            for (int i = 0; i < 80 && purl.Phased; i++) purl.Step(0.05f);
            Assert.IsFalse(purl.Phased);
            Assert.IsFalse(w.grid.IsBlockedWorld(purl.Pos), "it re-picked an open exit instead of coming out inside");
            Assert.IsTrue(w.grid.HasWayOut(w.grid.WorldToCell(purl.Pos), 4), "and it can walk away");
        }

        // ---------- the computer ----------

        [Test]
        public void TheComputerRelocatesAnOverrunMooringInsteadOfEvacuatingAWorker()
        {
            Assert.IsTrue(BaseRecovery.RelocateNow(true, true, false, true, 999f, 0f));
            Assert.IsFalse(BaseRecovery.RelocateNow(false, true, false, true, 999f, 0f), "a base that can't lift evacuates a worker instead");
            Assert.IsFalse(BaseRecovery.RelocateNow(true, false, false, true, 999f, 0f), "not overrun");
            Assert.IsFalse(BaseRecovery.RelocateNow(true, true, true, true, 999f, 0f), "already moving");
            Assert.IsFalse(BaseRecovery.RelocateNow(true, true, false, false, 999f, 0f), "nowhere to go");
            Assert.IsFalse(BaseRecovery.RelocateNow(true, true, false, true, 30f, 0f), "not again so soon after the last move");
        }
    }
}

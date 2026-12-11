using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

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
            gmObject = new GameObject("test gm");
            gm = gmObject.AddComponent<GameManager>();   // Awake doesn't run in edit mode, so nothing else boots
            gm.scenario = ScenarioId.Skirmish;
        }

        [TearDown]
        public void CleanUp()
        {
            if (World.I != null) Object.DestroyImmediate(World.I.gameObject);
            Object.DestroyImmediate(gmObject);
        }

        static World NewWorld()
        {
            if (World.I != null) Object.DestroyImmediate(World.I.gameObject);
            var w = World.Create(40, 40);
            w.AddPlayer("A", Factions.Compact, Color.blue, true);
            w.AddPlayer("B", Factions.Drift, Color.red, false);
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
            rax.queue.Add(f.Unit("picket")); rax.queue.Add(f.Unit("ringrunner"));
            rax.prodTimer = 4.5f; rax.hp = 777f;
            rax.SetRally(new Vector3(15, 0, 16), null);
            var site = w.SpawnBuilding(f.Building(f.supply), me, new Vector2Int(20, 10), false);
            site.SetConstructionProgress(0.4f); site.hp = 160f;
            site.paid = true;   // as if a worker had started it (World.TryStartBuilding)
            w.SpawnBuilding(foe.faction.Building(foe.faction.turret), foe, new Vector2Int(30, 30), true);

            var picket = w.SpawnUnit(f.Unit("picket"), me, new Vector3(20.5f, 0, 21.25f), true);
            picket.hp = 31f;
            picket.AttackMoveTo(new Vector3(30, 0, 28));
            var rigger = w.SpawnUnit(f.WorkerDef, me, new Vector3(7.5f, 0, 7.5f));
            rigger.Gather(node);
            rigger.carry = 5; rigger.carryType = ResourceType.Ore;
            var builder = w.SpawnUnit(f.WorkerDef, me, new Vector3(18f, 0, 12f));
            builder.Build(site);
            var deckhand = w.SpawnUnit(foe.faction.Unit("deckhand"), foe, new Vector3(33f, 0, 25f));
            deckhand.HoldPosition();
            me.ore = 345.5f; me.flux = 12f; me.kills = 3; me.oreGathered = 900f;
            foe.salvaged = 37.5f;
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
        public void RestoredUnitsUseSavedResearchAndCanTransitAlliedGatesImmediately()
        {
            var w = NewWorld();
            var ally = w.players[0];
            var me = w.players[1];
            me.team = ally.team;
            me.upgradeLevel[(int)UpgradeType.Armor] = 1;
            var anchor = w.SpawnBuilding(ally.faction.Building("gate_anchor"), ally, new Vector2Int(8, 8), true);
            var u = w.SpawnUnit(me.faction.Unit("deckhand"), me, new Vector3(18, 0, 18));
            u.Transit(anchor);
            float armor = u.armor;
            var save = RoundTrip(w);

            var restored = NewWorld();
            Assert.IsNull(MatchSnapshot.Restore(gm, restored, save));
            Assert.AreEqual(armor, restored.units[0].armor);
            Assert.AreSame(restored.buildings[0], restored.units[0].TransitAnchor);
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

            Assert.AreEqual(37.5f, w2.players[1].salvaged, 1e-3, "salvaged ore survives a save");

            var t = w2.units.Find(u => u.def.id == "picket");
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

            // salvage pays only for what was paid for, and that survives a save
            Assert.IsTrue(t.paid, "a trained unit");
            Assert.IsFalse(g.paid, "a starting worker");
            Assert.IsFalse(w2.units.Find(u => u.owner == w2.players[1]).paid, "a scenario spawn");

            var rax = w2.buildings.Find(x => x.def.id == "muster_yard");
            Assert.AreEqual(777f, rax.hp, 1e-3);
            Assert.AreEqual(2, rax.queue.Count);
            Assert.AreEqual("ringrunner", rax.queue[1].id);
            Assert.AreEqual(4.5f, rax.prodTimer, 1e-3);
            Assert.IsTrue(rax.hasRally);
            var site = w2.buildings.Find(x => x.def.id == "bunkhouse");
            Assert.IsFalse(site.complete);
            Assert.AreEqual(0.4f, site.progress, 1e-3);
            Assert.IsTrue(site.paid, "a structure a worker started");
            Assert.IsFalse(rax.paid, "a scenario structure");
            Assert.AreEqual(640, w2.resources.Find(r => r.type == ResourceType.Ore).amount);
            Assert.IsTrue(w2.grid.IsBlocked(new Vector2Int(11, 11)), "structures block the grid again");
        }

        [Test]
        public void UnknownOrdersLoadAsIdleAndUnknownTypesAreSkipped()
        {
            var w = BuildMatch();
            var save = RoundTrip(w);
            var picket = save.units.Find(u => u.def == "picket");
            const string unknownOrder = "FutureOrderForCompatibilityTest";
            Assert.IsFalse(System.Enum.IsDefined(typeof(OrderType), unknownOrder), "the test order must not exist");
            picket.order = unknownOrder;              // an order this build doesn't have
            save.units.Find(u => u.def == "deckhand").def = "mystery_beast";
            save.buildings[0].queue.Add("mystery_beast");
            save.units.Add(new UnitSave { def = "picket", owner = 7, x = 3, z = 3, hp = 10, order = "Idle" });

            var w2 = NewWorld();
            string warning = MatchSnapshot.Restore(gm, w2, save);
            Assert.IsNotNull(warning, "skipped items are reported");
            Assert.AreEqual(OrderType.Idle, w2.units.Find(u => u.def.id == "picket").order);
            Assert.AreEqual(w.units.Count - 1, w2.units.Count, "unknown type and bad owner left out");
        }

        static World SeamkinWorld()
        {
            if (World.I != null) Object.DestroyImmediate(World.I.gameObject);
            var w = World.Create(40, 40);
            w.AddPlayer("A", Factions.Seamkin, Color.magenta, true);
            w.AddPlayer("B", Factions.Compact, Color.red, false);
            return w;
        }

        [Test]
        public void APhasedUnitIsSavedAndComesBackPhased()
        {
            var w = SeamkinWorld();
            var me = w.players[0];
            var purl = w.SpawnUnit(Factions.Seamkin.Unit("purl"), me, new Vector3(10f, 0, 10f));
            var other = w.SpawnUnit(Factions.Seamkin.Unit("purl"), me, new Vector3(20f, 0, 20f));
            Assert.IsTrue(purl.TryUseAbility(new Vector3(16f, 0, 12f), out var why), why);
            purl.Step(0.5f);
            float left = purl.PhaseTimeLeft, cd = purl.AbilityCooldownLeft;
            Vector3 to = purl.PhaseTarget, at = purl.Pos;
            Assert.Greater(left, 0f);
            var save = RoundTrip(w);

            var w2 = SeamkinWorld();
            Assert.IsNull(MatchSnapshot.Restore(gm, w2, save));
            var back = w2.units.Find(u => Unit.Dist2D(u.Pos, at) < 0.01f);
            Assert.IsNotNull(back, "the phased unit is restored where it was in the Seam");
            Assert.IsTrue(back.Phased);
            Assert.IsFalse(back.Targetable);
            Assert.AreEqual(left, back.PhaseTimeLeft, 1e-3);
            Assert.AreEqual(to.x, back.PhaseTarget.x, 1e-3); Assert.AreEqual(to.z, back.PhaseTarget.z, 1e-3);
            Assert.AreEqual(cd, back.AbilityCooldownLeft, 1e-3, "the recharge is saved too");
            var still = w2.units.Find(u => u != back);
            Assert.IsFalse(still.Phased);
            Assert.AreEqual(0f, still.AbilityCooldownLeft, 1e-4);
            back.Step(left + 0.1f);
            Assert.IsFalse(back.Phased, "re-emerges after the rest of its time");
        }

        /// <summary>A rock wall at x 10-12 across the whole map, and structures over x 13-20 near z 20.</summary>
        static void WallAndBlockedFarSide(World w)
        {
            w.grid.SetRect(10, 0, 3, 40, 1);
            w.grid.SetRect(13, 14, 8, 13, 2);
        }

        /// <summary>A Purl that phased from (7.5, 20.5) toward (15.5, 20.5) and was saved while under the rock wall.</summary>
        SaveGame PurlSavedUnderRock(out Vector3 from, out Vector3 at)
        {
            var w = SeamkinWorld();
            w.grid.SetRect(10, 0, 3, 40, 1);
            from = new Vector3(7.5f, 0, 20.5f);
            var purl = w.SpawnUnit(Factions.Seamkin.Unit("purl"), w.players[0], from);
            Assert.IsTrue(purl.TryUseAbility(new Vector3(15.5f, 0, 20.5f), out var why), why);
            for (int i = 0; i < 40 && !w.grid.IsBlockedWorld(purl.Pos); i++) purl.Step(0.05f);
            Assert.IsTrue(purl.Phased);
            Assert.IsTrue(w.grid.IsBlockedWorld(purl.Pos), "saved while under the rock, at " + purl.Pos);
            at = purl.Pos;
            return RoundTrip(w);
        }

        [Test]
        public void ALoadedPhaseRemembersWhereItWentIn()
        {
            var save = PurlSavedUnderRock(out var from, out var at);
            Assert.IsTrue(save.units[0].hasPhaseFrom);
            Assert.AreEqual(from.x, save.units[0].phaseFromX, 1e-3); Assert.AreEqual(from.z, save.units[0].phaseFromZ, 1e-3);

            var w2 = SeamkinWorld();
            Assert.IsNull(MatchSnapshot.Restore(gm, w2, save));
            WallAndBlockedFarSide(w2);   // its exit is now covered: the way back runs to where it went in, past the rock
            var back = w2.units[0];
            Assert.AreEqual(at.x, back.Pos.x, 1e-3, "restored under the rock");
            for (int i = 0; i < 80 && back.Phased; i++) back.Step(0.05f);
            Assert.IsFalse(back.Phased);
            Assert.IsFalse(w2.grid.IsBlockedWorld(back.Pos), "came out on open ground, not in the rock, at " + back.Pos);
            Assert.Less(back.Pos.x, 10f, "on the side it went in from");
        }

        [Test]
        public void AnOlderPhaseSaveWithoutTheEntryPointUsesWhereTheUnitIs()
        {
            var save = PurlSavedUnderRock(out _, out var at);
            string json = SaveCodec.ToJson(save);
            json = Regex.Replace(json, "\"(hasPhaseFrom|phaseFromX|phaseFromZ)\":[^,}]*,?", "");
            StringAssert.DoesNotContain("phaseFrom", json);
            Assert.IsTrue(SaveCodec.TryParse(json, out var old, out var error), error);
            Assert.IsFalse(old.units[0].hasPhaseFrom);
            var w2 = SeamkinWorld();
            Assert.IsNull(MatchSnapshot.Restore(gm, w2, old));
            var back = w2.units[0];
            Assert.IsTrue(back.Phased);
            Assert.AreEqual(at.x, back.Pos.x, 1e-3);
            for (int i = 0; i < 80 && back.Phased; i++) back.Step(0.05f);
            Assert.IsFalse(back.Phased, "still re-emerges");
        }

        [Test]
        public void ASoundingPostsDebrisPileIsSaved() => SeamkinTests.WithDebrisOre(() =>
        {
            var w = SeamkinWorld();
            var me = w.players[0];
            var def = Factions.Seamkin.Building(Factions.Seamkin.supply);
            var post = w.SpawnBuilding(def, me, new Vector2Int(10, 10), true);
            for (int i = 0; i < 100; i++) post.Step(1f);
            float left = post.DebrisLeft, fromDebris = me.oreFromDebris;
            Assert.Less(left, def.debrisPool);
            var save = RoundTrip(w);
            var w2 = SeamkinWorld();
            Assert.IsNull(MatchSnapshot.Restore(gm, w2, save));
            Assert.AreEqual(left, w2.buildings[0].DebrisLeft, 1e-3, "the pile doesn't refill on loading");
            Assert.AreEqual(fromDebris, w2.players[0].oreFromDebris, 1e-3);
        });

        [Test]
        public void SavedPhaseLongerThanTheAbilityAllowsIsCut()
        {
            var w = SeamkinWorld();
            var purl = w.SpawnUnit(Factions.Seamkin.Unit("purl"), w.players[0], new Vector3(10f, 0, 10f));
            var save = RoundTrip(w);
            save.units[0].phaseLeft = 999f; save.units[0].phaseX = 500f; save.units[0].phaseZ = -40f; save.units[0].abilityCd = 999f;
            var w2 = SeamkinWorld();
            MatchSnapshot.Restore(gm, w2, save);
            var back = w2.units[0];
            var a = Factions.Seamkin.Unit("purl").ability;
            Assert.LessOrEqual(back.PhaseTimeLeft, a.duration);
            Assert.LessOrEqual(back.AbilityCooldownLeft, a.cooldown);
            Assert.That(back.PhaseTarget.x, Is.InRange(0f, 40f)); Assert.That(back.PhaseTarget.z, Is.InRange(0f, 40f));
        }

        static World DriftWorld()
        {
            if (World.I != null) Object.DestroyImmediate(World.I.gameObject);
            var w = World.Create(40, 40);
            w.AddPlayer("A", Factions.Drift, Color.yellow, true);
            w.AddPlayer("B", Factions.Compact, Color.blue, false);
            return w;
        }

        [Test]
        public void ALiftedStructureIsSavedAdriftAndComesBackAdrift()
        {
            var w = DriftWorld();
            var me = w.players[0]; var f = me.faction;
            me.ore = 500;
            var hq = w.SpawnBuilding(f.Building(f.hq), me, new Vector2Int(4, 4), true);
            w.RecountSupply();
            Assert.IsTrue(hq.Enqueue(f.WorkerDef, out var why), why);
            hq.prodTimer = 3f;
            Assert.IsTrue(hq.MoorAt(new Vector2Int(26, 24), out why), why);
            for (int i = 0; i < 40; i++) hq.Step(0.1f);   // part of the way
            var at = hq.Center;
            Assert.IsTrue(hq.Adrift);
            // a second Mooring (only Moorings cast off), moored again and settling
            var second = w.SpawnBuilding(f.Building(f.hq), me, new Vector2Int(10, 30), true);
            Assert.IsTrue(second.MoorAt(new Vector2Int(11, 30), out why), why);
            for (int i = 0; i < 30 && second.Adrift; i++) second.Step(0.1f);
            Assert.IsTrue(second.Settling, "the second one has moored and is settling");
            float settle = second.SettleLeft;
            var save = RoundTrip(w);

            var w2 = DriftWorld();
            Assert.IsNull(MatchSnapshot.Restore(gm, w2, save));
            var back = w2.buildings.Find(b => b.def.id == f.hq && b.Adrift);
            Assert.IsNotNull(back, "the first Mooring comes back adrift");
            Assert.IsTrue(back.Adrift);
            Assert.AreEqual(at.x, back.Center.x, 1e-3); Assert.AreEqual(at.z, back.Center.z, 1e-3);
            Assert.IsTrue(back.HasMoorSite);
            Assert.AreEqual(new Vector2Int(26, 24), back.MoorSite);
            Assert.AreEqual(1, back.queue.Count, "the paused queue is kept");
            Assert.AreEqual(3f, back.prodTimer, 1e-3);
            Assert.IsFalse(w2.grid.IsBlocked(5, 5), "the old footprint stays open");
            for (int y = 0; y < 40; y++)
                for (int x = 0; x < 40; x++)
                    Assert.IsFalse(w2.grid.Kind(x, y) == 2 && Unit.Dist2D(new Vector3(x + 0.5f, 0, y + 0.5f), back.Center) < 1.5f, "a hulk claims no cells");
            var b2 = w2.buildings.Find(b => b.def.id == f.hq && b != back);
            Assert.IsFalse(b2.Adrift);
            Assert.IsTrue(b2.Settling);
            Assert.AreEqual(settle, b2.SettleLeft, 1e-3);
            Assert.AreEqual(new Vector2Int(11, 30), b2.cell);
            Assert.IsTrue(b2.Relocated, "it has moored somewhere new (Cold Salvage's Moorings objective)");
            Assert.IsFalse(back.Relocated, "still on its way");

            for (int i = 0; i < 400 && back.Adrift; i++) back.Step(0.1f);
            Assert.IsFalse(back.Adrift, "it carries on and moors where it was going");
            Assert.AreEqual(new Vector2Int(26, 24), back.cell);
            Assert.IsTrue(w2.grid.IsBlocked(27, 25));
        }

        [Test]
        public void AHulksSavedTargetIsKeptOnLoadEvenIfABlockerIsRestoredFirst()
        {
            var w = DriftWorld();
            var me = w.players[0]; var f = me.faction;
            var hq = w.SpawnBuilding(f.Building(f.hq), me, new Vector2Int(4, 4), true);
            Assert.IsTrue(hq.CastOff(out var why), why);
            hq.DriftTo(new Vector3(30.5f, 0, 30.5f));
            hq.Step(0.5f);
            var to = hq.DriftTarget;
            Assert.AreEqual(30.5f, to.x, 1e-3);
            var save = RoundTrip(w);
            // something now stands on the target (the hulk's order was given before it went up)
            save.buildings.Insert(0, new BuildingSave { def = "bunkhouse", owner = 1, cellX = 30, cellY = 30, hp = 400f, complete = true, progress = 1f });

            var w2 = DriftWorld();
            Assert.IsNull(MatchSnapshot.Restore(gm, w2, save));
            var back = w2.buildings.Find(x => x.def.id == f.hq);
            Assert.IsTrue(back.Adrift);
            Assert.AreEqual(to.x, back.DriftTarget.x, 1e-3, "no new target picked on load");
            Assert.AreEqual(to.z, back.DriftTarget.z, 1e-3);
        }

        [Test]
        public void AnOlderSavesBerthAdriftMoorsOnTheNearestOpenGround()
        {
            // until 2 Dec 2026 every Drift structure could cast off; now only the Mooring does. A save from before can
            // hold a Berth adrift: it still loads, moored on open ground nearest where it hovered, and works.
            var w = DriftWorld();
            var me = w.players[0]; var f = me.faction;
            w.SpawnBuilding(f.Building(f.hq), me, new Vector2Int(4, 4), true);
            var berth = w.SpawnBuilding(f.Building(f.supply), me, new Vector2Int(30, 4), true);
            w.SpawnBuilding(f.Building(f.barracks), me, new Vector2Int(19, 19), true);   // stands where the Berth hovers
            var save = RoundTrip(w);
            var bs = save.buildings.Find(b => b.def == f.supply);
            bs.adrift = true; bs.x = 20f; bs.z = 20f; bs.driftX = 20f; bs.driftZ = 20f;
            Assert.IsTrue(SaveCodec.TryParse(SaveCodec.ToJson(save), out var old, out var error), "an older save with a Berth adrift still reads: " + error);

            var w2 = DriftWorld();
            Assert.IsNull(MatchSnapshot.Restore(gm, w2, old));
            var back = w2.buildings.Find(b => b.def.id == f.supply);
            Assert.IsNotNull(back, "the Berth is kept");
            Assert.IsFalse(back.Adrift, "a Berth can't be adrift any more");
            Assert.IsTrue(back.Working);
            var slip = w2.buildings.Find(b => b.def.id == f.barracks);
            Assert.AreEqual(new Vector2Int(19, 19), slip.cell, "the structure under it keeps its place");
            for (int y = back.cell.y; y < back.cell.y + back.def.size; y++)
                for (int x = back.cell.x; x < back.cell.x + back.def.size; x++)
                {
                    Assert.IsTrue(w2.grid.IsBlocked(x, y), "it claims its cells");
                    Assert.IsFalse(x >= 19 && x < 22 && y >= 19 && y < 22, "not on the Slipway's cells");
                }
            Assert.Less(Unit.Dist2D(back.Center, new Vector3(20f, 0, 20f)), 5f, "near where it hovered, at " + back.Center);
            Assert.IsFalse(w2.grid.IsBlocked(31, 5), "its old ground stays open");
        }

        [Test]
        public void AnOlderSavesStrandedStructureNeverMoorsInASealedPocketOrOnAMooringsSite()
        {
            var w = DriftWorld();
            var me = w.players[0]; var f = me.faction;
            var hq = w.SpawnBuilding(f.Building(f.hq), me, new Vector2Int(2, 30), true);
            w.SpawnBuilding(f.Building(f.supply), me, new Vector2Int(30, 4), true);
            Assert.IsTrue(hq.MoorAt(new Vector2Int(14, 14), out var why), why);   // the Mooring is heading for open ground by the pocket
            hq.Step(0.5f);
            var save = RoundTrip(w);
            var bs = save.buildings.Find(b => b.def == f.supply);
            // a Berth hovering over a sealed rock pocket (4x4 inside, rock ring 20-25)
            bs.adrift = true; bs.x = 23f; bs.z = 23f; bs.driftX = 23f; bs.driftZ = 23f;
            Assert.IsTrue(SaveCodec.TryParse(SaveCodec.ToJson(save), out var old, out var error), error);

            var w2 = DriftWorld();
            w2.grid.SetRect(20, 20, 6, 1, 1); w2.grid.SetRect(20, 25, 6, 1, 1);
            w2.grid.SetRect(20, 20, 1, 6, 1); w2.grid.SetRect(25, 20, 1, 6, 1);
            Assert.IsNull(MatchSnapshot.Restore(gm, w2, old));
            var berth = w2.buildings.Find(b => b.def.id == f.supply);
            Assert.IsNotNull(berth);
            Assert.IsTrue(w2.grid.OnMainGround(berth.cell), "not inside the pocket: " + berth.cell);
            Assert.IsFalse(new RectInt(berth.cell.x, berth.cell.y, 2, 2).Overlaps(new RectInt(14, 14, 4, 4)), "clear of the Mooring's saved site");
            var back = w2.buildings.Find(b => b.def.id == f.hq);
            for (int i = 0; i < 400 && back.Adrift; i++) back.Step(0.1f);
            Assert.IsFalse(back.Adrift, "the Mooring still moors where it was going");
            Assert.AreEqual(new Vector2Int(14, 14), back.cell);
        }

        [Test]
        public void AnOlderSavesStrandedStructureLooksFurtherThanItsNeighbourhoodBeforeItIsLost()
        {
            // CodeRabbit on PR #43: with no open ground within 24 cells of where it hovered, it used to be left out
            var w = DriftWorld();
            var me = w.players[0]; var f = me.faction;
            w.SpawnBuilding(f.Building(f.supply), me, new Vector2Int(30, 4), true);
            var save = RoundTrip(w);
            var bs = save.buildings.Find(b => b.def == f.supply);
            bs.adrift = true; bs.x = 6f; bs.z = 6f; bs.driftX = 6f; bs.driftZ = 6f;
            Assert.IsTrue(SaveCodec.TryParse(SaveCodec.ToJson(save), out var old, out var error), error);

            var w2 = DriftWorld();
            w2.grid.SetRect(0, 0, 33, 33, 1);   // rock everywhere within 24 cells of where it hovered
            Assert.IsNull(MatchSnapshot.Restore(gm, w2, old), "nothing is left out");
            var berth = w2.buildings.Find(b => b.def.id == f.supply);
            Assert.IsNotNull(berth, "the Berth is kept");
            Assert.IsTrue(berth.cell.x >= 33 || berth.cell.y >= 33, "on open ground beyond the rock, at " + berth.cell);
        }

        [Test]
        public void TheComputersLastRelocationSurvivesALoad()
        {
            var w = DriftWorld();
            var me = w.players[0]; var foe = w.players[1];
            w.SpawnBuilding(Factions.Compact.Building(Factions.Compact.hq), foe, new Vector2Int(30, 30), true);
            w.elapsed = 400f;
            gm.ai = new AIController(w, foe, me, Difficulty.Normal, 1);
            gm.ai.LastRelocation = 380f;
            var save = RoundTrip(w);
            Assert.AreEqual(380f, save.players[1].lastRelocation, 1e-3);

            var w2 = DriftWorld();
            gm.enemy = w2.players[1];
            Assert.IsNull(MatchSnapshot.Restore(gm, w2, save));
            Assert.IsNotNull(gm.ai);
            Assert.AreEqual(380f, gm.ai.LastRelocation, 1e-3, "a load doesn't let the computer move its base again at once");
        }

        [Test]
        public void AUnitInAGateAndAnAnchorsCooldownAreSaved()
        {
            var w = NewWorld();
            var me = w.players[0]; var f = me.faction;
            var gate = f.Building(f.gate);
            var a = w.SpawnBuilding(gate, me, new Vector2Int(5, 5), true);
            var b = w.SpawnBuilding(gate, me, new Vector2Int(30, 30), true);
            var rider = w.SpawnUnit(f.Unit("picket"), me, new Vector3(8f, 0, 6f));
            var walker = w.SpawnUnit(f.Unit("picket"), me, new Vector3(15f, 0, 15f));
            Assert.IsTrue(a.TryAccept(rider, out var why), why);
            walker.Transit(b);
            rider.Step(0.5f);
            float left = rider.GateTimeLeft, cd = a.GateCooldownLeft;
            var save = RoundTrip(w);

            var w2 = NewWorld();
            Assert.IsNull(MatchSnapshot.Restore(gm, w2, save));
            var a2 = w2.buildings.Find(x => x.cell == new Vector2Int(5, 5));
            var b2 = w2.buildings.Find(x => x.cell == new Vector2Int(30, 30));
            Assert.AreEqual(cd, a2.GateCooldownLeft, 1e-3);
            var r2 = w2.units.Find(u => u.InGate);
            Assert.IsNotNull(r2, "the rider is still in the gate");
            Assert.AreEqual(left, r2.GateTimeLeft, 1e-3);
            Assert.AreSame(b2, r2.GateDestination);
            Assert.IsFalse(r2.Targetable);
            var walker2 = w2.units.Find(u => !u.InGate);
            Assert.AreEqual(OrderType.Transit, walker2.order);
            Assert.AreSame(b2, walker2.TransitAnchor);
            r2.Step(left + 0.1f);
            Assert.IsFalse(r2.InGate);
            Assert.Less(b2.EdgeDistance(r2.Pos), 3f, "it comes out at the other anchor");
        }

        [Test]
        public void AnAnchoredGantryLoadsAnchoredAndUnanchorsToIdle()
        {
            var w = NewWorld();
            var me = w.players[0];
            var gantry = w.SpawnUnit(me.faction.Unit("gantry"), me, new Vector3(12f, 0, 12f));
            Assert.IsTrue(gantry.TryUseAbility(out var why) && gantry.Anchored, "anchor: " + why);
            Assert.AreEqual(OrderType.Hold, gantry.order);
            var save = RoundTrip(w);

            var w2 = NewWorld();
            Assert.IsNull(MatchSnapshot.Restore(gm, w2, save));
            var b = w2.units.Find(u => u.def.id == "gantry");
            Assert.IsTrue(b.Anchored, "the anchored state comes back with its Hold");
            Assert.AreEqual(OrderType.Hold, b.order);
            Assert.Greater(b.AbilityCooldownLeft, 0f, "the Brace recharge is saved too (version 4)");

            // once the recharge has run out, it unanchors
            foreach (var us in save.units) us.abilityCd = 0f;
            var w2b = NewWorld();
            Assert.IsNull(MatchSnapshot.Restore(gm, w2b, save));
            b = w2b.units.Find(u => u.def.id == "gantry");
            Assert.IsTrue(b.Anchored);
            Assert.IsTrue(b.TryUseAbility(out why), "unanchor: " + why);
            Assert.IsFalse(b.Anchored);
            Assert.AreEqual(OrderType.Idle, b.order, "the anchor's Hold goes with it, so AllIn can order it");

            // a save from before the field: the unit comes back on a plain Hold, not anchored
            foreach (var us in save.units) us.anchored = false;
            var w3 = NewWorld();
            MatchSnapshot.Restore(gm, w3, save);
            var old = w3.units.Find(u => u.def.id == "gantry");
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
            Assert.AreEqual("AttackMove", s.units.Find(u => u.def == "picket").order);
        }
    }
}

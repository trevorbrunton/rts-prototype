using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace RTS.Tests
{
    /// <summary>
    /// Support units (plans for support units, Dec 2026): the Fettler (Compact), Bosun (Drift) and Chorister (Seamkin).
    /// No weapon, an aura on friendly units near them and an area ability. Checked in a small edit-mode world stepped by hand.
    /// </summary>
    public class SupportUnitTests
    {
        static FactionDef C => Factions.Compact;
        static FactionDef D => Factions.Drift;
        static FactionDef S => Factions.Seamkin;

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
            var w = World.Create(48, 48);
            w.AddPlayer("Me", mine, Color.blue, false);
            w.AddPlayer("Them", theirs, Color.red, false);
            return w;
        }

        static void Step(World w, float seconds, float dt = 0.05f)
        {
            for (float t = 0f; t < seconds - 1e-4f; t += dt)
            {
                w.RefreshVisionNow();
                foreach (var u in new List<Unit>(w.units)) u.Step(dt);
                foreach (var b in new List<Building>(w.buildings)) b.Step(dt);
            }
        }

        static UnitDef Support(FactionDef f)
        {
            UnitDef found = null;
            foreach (var u in f.units.Values) if (u.IsSupport) { Assert.IsNull(found, f.id + " has one support unit"); found = u; }
            Assert.IsNotNull(found, f.id + " has a support unit");
            return found;
        }

        // ---------- data ----------

        [Test]
        public void EveryFactionHasOneUnarmedSupportUnitAfterItsFighters()
        {
            var expected = new Dictionary<string, (string id, AuraKind aura, AbilityKind ability)>
            {
                { "compact", ("fettler", AuraKind.Mend, AbilityKind.Overhaul) },
                { "drift", ("bosun", AuraKind.Haste, AbilityKind.Rally) },
                { "seamkin", ("chorister", AuraKind.Tempo, AbilityKind.Swell) },
            };
            foreach (var f in Factions.All)
            {
                var u = Support(f);
                var e = expected[f.id];
                Assert.AreEqual(e.id, u.id);
                Assert.AreEqual(e.aura, u.aura, u.id);
                Assert.AreEqual(e.ability, u.ability.kind, u.id);
                Assert.IsFalse(u.CanFight, u.id + " has no weapon");
                Assert.Greater(u.supportValue, 0f, u.id + " counts for something in a fight estimate");
                Assert.Greater(CombatMath.Power(u, u.hp), 0f, u.id);
                Assert.AreEqual(f.foundry, u.requires, u.id + " needs the foundry");
                var trains = f.Building(f.barracks).trains;
                Assert.AreEqual(u.id, trains[trains.Count - 1], u.id + " is listed last at the barracks, after the fighters");
                Assert.IsTrue(ArmyRules.Counts(u), u.id + " counts toward the army cap like any other unit");
            }
            Assert.IsTrue(S.Unit("chorister").auraFieldOnly, "the Chorister works only inside a field");
            Assert.IsFalse(C.Unit("fettler").auraFieldOnly);
        }

        [Test]
        public void ASupportUnitNeedsTheFoundryStanding()
        {
            var w = NewWorld(C, D);
            var me = w.players[0];
            me.ore = me.flux = 10000;
            w.SpawnBuilding(C.Building("bunkhouse"), me, new Vector2Int(4, 4), true);
            var yard = w.SpawnBuilding(C.Building(C.barracks), me, new Vector2Int(20, 20), true);
            w.RecountSupply();
            var fettler = C.Unit("fettler");
            Assert.IsFalse(yard.CanTrain(fettler, out var why));
            StringAssert.Contains("Machine Works", why);
            Assert.IsTrue(yard.CanTrain(C.Unit("picket"), out why), why);
            w.SpawnBuilding(C.Building(C.foundry), me, new Vector2Int(30, 30), true);
            Assert.IsTrue(yard.CanTrain(fettler, out why), why);
        }

        // ---------- auras ----------

        [Test]
        public void TheFettlerMendsHurtFriendsNearItAndNotOnesFarOff()
        {
            var w = NewWorld(C, D);
            var me = w.players[0];
            var f = w.SpawnUnit(C.Unit("fettler"), me, new Vector3(20f, 0f, 20f));
            var near = w.SpawnUnit(C.Unit("picket"), me, new Vector3(22f, 0f, 20f));
            var far = w.SpawnUnit(C.Unit("picket"), me, new Vector3(32f, 0f, 20f));
            near.hp = far.hp = 20f;
            f.hp = 30f;
            Step(w, 2f);
            Assert.AreEqual(20f + 2f * 2f, near.hp, 1.01f, "2 health a second");
            Assert.AreEqual(20f, far.hp, 1e-3f);
            Assert.AreEqual(30f, f.hp, 1e-3f, "it doesn't mend itself");
        }

        [Test]
        public void TheBosunSpeedsUpCraftNearItAndTwoDontAddUp()
        {
            var w = NewWorld(D, C);
            var me = w.players[0];
            w.SpawnUnit(D.Unit("bosun"), me, new Vector3(20f, 0f, 20f));
            w.SpawnUnit(D.Unit("bosun"), me, new Vector3(20f, 0f, 21f));
            var near = w.SpawnUnit(D.Unit("deckhand"), me, new Vector3(22f, 0f, 20f));
            var far = w.SpawnUnit(D.Unit("deckhand"), me, new Vector3(35f, 0f, 20f));
            Step(w, 0.6f);
            Assert.AreEqual(1.1f, near.SupportSpeedFactor, 1e-4f);
            Assert.AreEqual(1f, far.SupportSpeedFactor, 1e-4f);
        }

        [Test]
        public void TheChoristerOnlySpeedsUpFireInsideAField()
        {
            var w = NewWorld(S, C);
            var me = w.players[0];
            w.SpawnUnit(S.Unit("chorister"), me, new Vector3(20f, 0f, 20f));
            var thrum = w.SpawnUnit(S.Unit("thrum"), me, new Vector3(22f, 0f, 20f));
            Step(w, 0.6f);
            Assert.AreEqual(1f, thrum.SupportFireFactor, 1e-4f, "no field, no effect");
            w.SpawnBuilding(S.Building(S.hq), me, new Vector2Int(18, 23), true);
            Step(w, 1.2f);
            Assert.AreEqual(1f / 1.12f, thrum.SupportFireFactor, 1e-4f);
        }

        // ---------- abilities ----------

        [Test]
        public void OverhaulMendsEveryFriendNearOverTime()
        {
            var w = NewWorld(C, D);
            var me = w.players[0];
            var f = w.SpawnUnit(C.Unit("fettler"), me, new Vector3(20f, 0f, 20f));
            var near = w.SpawnUnit(C.Unit("gantry"), me, new Vector3(23f, 0f, 20f));
            near.hp = 100f;
            Assert.IsTrue(f.TryUseAbility(out var why), why);
            Step(w, 8.2f);
            // 50 from Overhaul plus the aura's 2 a second
            Assert.AreEqual(100f + 50f + 2f * 8f, near.hp, 2.5f);
            Assert.IsFalse(f.TryUseAbility(out why), "recharging");
        }

        [Test]
        public void SwellNeedsAFieldAndThenSpeedsUpFire()
        {
            var w = NewWorld(S, C);
            var me = w.players[0];
            var ch = w.SpawnUnit(S.Unit("chorister"), me, new Vector3(20f, 0f, 20f));
            var thrum = w.SpawnUnit(S.Unit("thrum"), me, new Vector3(22f, 0f, 20f));
            Step(w, 0.3f);
            Assert.IsFalse(ch.TryUseAbility(out var why));
            Assert.AreEqual("Only inside a field", why);
            Assert.IsFalse(ch.AbilityReady);
            w.SpawnBuilding(S.Building(S.hq), me, new Vector2Int(18, 23), true);
            Step(w, 1.2f);
            Assert.IsTrue(ch.AbilityReady);
            Assert.IsTrue(ch.TryUseAbility(out why), why);
            Assert.AreEqual(AuraRules.MinFireFactor, thrum.SupportFireFactor, 1e-4f, "aura and Swell together reach the cap");
        }

        [Test]
        public void AllHandsSpeedsUpFriendsForAWhile()
        {
            var w = NewWorld(D, C);
            var me = w.players[0];
            var b = w.SpawnUnit(D.Unit("bosun"), me, new Vector3(20f, 0f, 20f));
            var far = w.SpawnUnit(D.Unit("deckhand"), me, new Vector3(40f, 0f, 40f));
            Step(w, 0.1f);
            Assert.IsTrue(b.TryUseAbility(out var why), why);
            Assert.AreEqual(AuraRules.MaxSpeedFactor, b.SupportSpeedFactor, 1e-4f, "1.3 times the 1.1 aura, capped");
            Assert.AreEqual(1f, far.SupportSpeedFactor, 1e-4f);
            Step(w, 5.6f);
            Assert.AreEqual(1.1f, b.SupportSpeedFactor, 1e-4f, "only its own aura is left");
        }

        // ---------- keeping out of fights ----------

        [Test]
        public void AnUnarmedUnitBacksOffFromAnEnemyCloseByAndTakesNoAttackOrder()
        {
            var w = NewWorld(C, D);
            var f = w.SpawnUnit(C.Unit("fettler"), w.players[0], new Vector3(20f, 0f, 20f));
            var e = w.SpawnUnit(D.Unit("deckhand"), w.players[1], new Vector3(23f, 0f, 20f));
            e.HoldPosition();
            f.Attack(e);
            Assert.AreNotEqual(OrderType.Attack, f.order, "nothing to attack with");
            Step(w, 1.5f);
            Assert.Greater(Unit.Dist2D(f.Pos, e.Pos), 4f, "it moved away");
        }

        [Test]
        public void OnAttackMoveAnUnarmedUnitStopsShortOfTheFight()
        {
            var w = NewWorld(C, D);
            var f = w.SpawnUnit(C.Unit("fettler"), w.players[0], new Vector3(4f, 0f, 20f));
            var e = w.SpawnUnit(D.Unit("deckhand"), w.players[1], new Vector3(24f, 0f, 20f));
            e.HoldPosition();
            f.AttackMoveTo(new Vector3(40f, 0f, 20f));
            Step(w, 10f);
            Assert.IsTrue(f.alive);
            Assert.Greater(Unit.Dist2D(f.Pos, e.Pos), e.Range + 1f, "it waited out of the enemy's reach");
            Assert.Less(f.Pos.x, 24f, "it didn't walk past");
        }

        // ---------- pure rules ----------

        [Test]
        public void BoostsAreCapped()
        {
            Assert.AreEqual(1f, AuraRules.SpeedFactor(0f, 1f), 1e-5f);
            Assert.AreEqual(1.1f, AuraRules.SpeedFactor(0.1f, 1f), 1e-5f);
            Assert.AreEqual(AuraRules.MaxSpeedFactor, AuraRules.SpeedFactor(0.5f, 2f), 1e-5f);
            Assert.AreEqual(1f, AuraRules.FireFactor(0f, 1f), 1e-5f);
            Assert.AreEqual(1f / 1.12f, AuraRules.FireFactor(0.12f, 1f), 1e-5f);
            Assert.AreEqual(AuraRules.MinFireFactor, AuraRules.FireFactor(0.5f, 0.5f), 1e-5f);
            Assert.AreEqual(1f, AuraRules.FireFactor(0f, 0f), 1e-5f, "no Swell reads as none");
        }

        [Test]
        public void TheFleePointIsAwayFromTheThreatAndOnTheMap()
        {
            var p = AuraRules.FleePoint(new Vector3(10f, 0f, 10f), new Vector3(12f, 0f, 10f), 48f, 48f);
            Assert.Less(p.x, 10f);
            var edge = AuraRules.FleePoint(new Vector3(1.5f, 0f, 10f), new Vector3(4f, 0f, 10f), 48f, 48f);
            Assert.GreaterOrEqual(edge.x, 1f);
        }

        [Test]
        public void ShouldBoostRules()
        {
            Assert.IsTrue(AbilityAI.ShouldBoost(AbilityKind.Overhaul, 5, 2, 0, false));
            Assert.IsFalse(AbilityAI.ShouldBoost(AbilityKind.Overhaul, 5, 1, 4, false));
            Assert.IsTrue(AbilityAI.ShouldBoost(AbilityKind.Rally, 3, 0, 0, true), "pulling back");
            Assert.IsFalse(AbilityAI.ShouldBoost(AbilityKind.Rally, 2, 0, 5, false));
            Assert.IsTrue(AbilityAI.ShouldBoost(AbilityKind.Swell, 2, 0, 1, false));
            Assert.IsFalse(AbilityAI.ShouldBoost(AbilityKind.Swell, 1, 0, 3, false), "not for one unit");
            Assert.IsFalse(AbilityAI.ShouldBoost(AbilityKind.Swell, 4, 0, 0, false), "not with no fight");
            Assert.IsFalse(AbilityAI.ShouldBoost(AbilityKind.Swell, 3, 0, 2, true), "no Swell on the way out");
        }
    }
}

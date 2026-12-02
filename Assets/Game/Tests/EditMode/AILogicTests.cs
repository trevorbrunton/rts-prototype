using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace RTS.Tests
{
    /// <summary>Decision rules of the computer opponent. They take plain data, so they run without a scene.</summary>
    public class AILogicTests
    {
        static FactionDef Compact => Factions.Compact;
        static FactionDef Drift => Factions.Drift;

        static ArmyTally Tally(params (UnitDef def, int count)[] units)
        {
            var t = new ArmyTally();
            foreach (var (def, count) in units)
                for (int i = 0; i < count; i++) t.Add(def, def.hp);
            return t;
        }

        // ---------- Profiles ----------

        [Test]
        public void HardThinksFasterAndMacrosHarderThanNormalThanEasy()
        {
            var e = AIProfile.For(Difficulty.Easy);
            var n = AIProfile.For(Difficulty.Normal);
            var h = AIProfile.For(Difficulty.Hard);
            Assert.Less(h.thinkInterval, n.thinkInterval);
            Assert.Less(n.thinkInterval, e.thinkInterval);
            Assert.Greater(h.maxWorkers, n.maxWorkers);
            Assert.Greater(n.maxWorkers, e.maxWorkers);
            Assert.GreaterOrEqual(h.maxBases, n.maxBases);
            Assert.Greater(n.maxBases, e.maxBases - 1);
            // Hard hits bigger rather than earlier: it defends while its economy grows, then attacks with more
            Assert.Greater(h.firstAttackSupply, n.firstAttackSupply);
            Assert.Less(n.firstAttackTime, e.firstAttackTime);
            Assert.Less(h.scoutTime, e.scoutTime);
        }

        [Test]
        public void OnlyHardMicrosAndEasyStaysGentle()
        {
            var e = AIProfile.For(Difficulty.Easy);
            var h = AIProfile.For(Difficulty.Hard);
            Assert.IsTrue(h.focusFire); Assert.IsTrue(h.pullBackHurt); Assert.IsTrue(h.harass);
            Assert.IsFalse(e.focusFire); Assert.IsFalse(e.pullBackHurt); Assert.IsFalse(e.harass);
            Assert.Less(e.gatherMultiplier, 1f);
        }

        [Test]
        public void HardGetsNoResourceBonus()
        {
            Assert.AreEqual(1f, AIProfile.For(Difficulty.Hard).gatherMultiplier, 1e-4);
            Assert.AreEqual(1f, AIProfile.For(Difficulty.Normal).gatherMultiplier, 1e-4);
        }

        // ---------- Strength ----------

        [Test]
        public void DamagePerSecondAppliesBonusAndArmor()
        {
            var r = Compact.Unit("ringrunner");   // bonus damage against light targets
            Assert.IsTrue(r.hasBonus && r.bonusVs == ArmorType.Light);
            Assert.AreEqual((r.damage + r.bonusDamage) / r.cooldown, CombatMath.Dps(r, ArmorType.Light, 0f), 1e-3);
            Assert.AreEqual((r.damage - 2f) / r.cooldown, CombatMath.Dps(r, ArmorType.Armored, 2f), 1e-3);
        }

        [Test]
        public void MoreAndHealthierUnitsAreStronger()
        {
            var picket = Compact.Unit("picket");
            Assert.Greater(Tally((picket, 6)).power, Tally((picket, 3)).power);
            Assert.Greater(CombatMath.Power(picket, picket.hp), CombatMath.Power(picket, picket.hp * 0.3f));
            Assert.AreEqual(0f, CombatMath.Power(picket, 0f), 1e-4);
        }

        [Test]
        public void RangeAddsToPower()
        {
            // same hit points and damage, one fights from range: the ranged one is worth more
            var melee = new UnitDef { hp = 60f, damage = 8f, cooldown = 1f, range = 1.2f };
            var ranged = new UnitDef { hp = 60f, damage = 8f, cooldown = 1f, range = 6f };
            Assert.Greater(CombatMath.Power(ranged, 60f), CombatMath.Power(melee, 60f) * 1.2f);
        }

        [Test]
        public void TallySplitsPowerByArmorType()
        {
            var t = Tally((Compact.Unit("picket"), 4), (Compact.Unit("gantry"), 4));
            Assert.Greater(t.ArmoredShare, 0f);
            Assert.Less(t.ArmoredShare, 1f);
            Assert.AreEqual(1f, Tally((Drift.Unit("rambarge"), 3)).ArmoredShare, 1e-4);
            Assert.AreEqual(0f, Tally((Drift.Unit("deckhand"), 3)).ArmoredShare, 1e-4);
            var empty = new ArmyTally();
            Assert.IsFalse(empty.Known);
            t.Clear();
            Assert.AreEqual(0f, t.power, 1e-4);
        }

        [Test]
        public void TurretsCountAsDefensivePower()
        {
            var redoubt = Compact.Building("redoubt");
            Assert.Greater(CombatMath.TurretPower(redoubt, redoubt.hp, 2f), CombatMath.Power(Compact.Unit("picket"), 45f));
            Assert.AreEqual(0f, CombatMath.TurretPower(Compact.Building("bunkhouse"), 400f, 0f), 1e-4);
        }

        // ---------- Counter-picking ----------

        [Test]
        public void BarracksPicksRaidersAgainstLightArmies()
        {
            var enemy = Tally((Drift.Unit("deckhand"), 10));
            Assert.AreEqual("ringrunner", CounterPicker.Best(Compact, Compact.Building("muster_yard"), enemy).id);
        }

        [Test]
        public void BarracksAvoidsWastedLightBonusAgainstArmoredArmies()
        {
            var enemy = Tally((Drift.Unit("rambarge"), 8));
            Assert.AreEqual("picket", CounterPicker.Best(Compact, Compact.Building("muster_yard"), enemy).id);
        }

        [Test]
        public void MoreHeavyProductionAgainstArmor()
        {
            float vsArmor = CounterPicker.HeavyShare(Tally((Compact.Unit("gantry"), 8)));
            float vsLight = CounterPicker.HeavyShare(Tally((Compact.Unit("picket"), 16)));
            float unknown = CounterPicker.HeavyShare(new ArmyTally());
            Assert.Greater(vsArmor, vsLight);
            Assert.Greater(vsArmor, unknown);
            Assert.That(vsArmor, Is.InRange(0f, 1f));
            Assert.That(vsLight, Is.InRange(0f, 1f));
        }

        [Test]
        public void ExtraFoundryWhenEnemyMassesArmor()
        {
            var h = AIProfile.For(Difficulty.Hard);
            int vsArmor = CounterPicker.DesiredFoundries(Tally((Drift.Unit("rambarge"), 8)), h, 2);
            int vsLight = CounterPicker.DesiredFoundries(Tally((Drift.Unit("deckhand"), 20)), h, 2);
            Assert.Greater(vsArmor, vsLight);
            Assert.GreaterOrEqual(vsLight, 1);
        }

        // ---------- Retreat ----------

        [Test]
        public void RetreatsWhenOutmatchedLocally()
        {
            Assert.IsTrue(RetreatLogic.ShouldRetreat(40f, 100f, 0.7f));
            Assert.IsFalse(RetreatLogic.ShouldRetreat(90f, 100f, 0.7f));
            Assert.IsFalse(RetreatLogic.ShouldRetreat(10f, 0f, 0.7f), "nothing to retreat from");
        }

        [Test]
        public void ReengagingNeedsAClearAdvantage()
        {
            var p = AIProfile.For(Difficulty.Normal);
            Assert.Greater(p.attackPowerRatio, p.retreatRatio, "hysteresis: attack bar above retreat bar");
            Assert.IsFalse(RetreatLogic.ReadyToAttack(100f, 100f, 30, 20, p.attackPowerRatio));
            Assert.IsTrue(RetreatLogic.ReadyToAttack(200f, 100f, 30, 20, p.attackPowerRatio));
            Assert.IsFalse(RetreatLogic.ReadyToAttack(200f, 100f, 10, 20, p.attackPowerRatio), "too few units");
            Assert.IsTrue(RetreatLogic.ReadyToAttack(50f, 0f, 20, 20, p.attackPowerRatio), "nothing seen: supply decides");
        }

        [Test]
        public void AttacksOnlyOnFreshIntel()
        {
            Assert.IsTrue(RetreatLogic.IntelFresh(300f, 260f, -999f, 60f), "saw their army 40 s ago");
            Assert.IsTrue(RetreatLogic.IntelFresh(300f, 100f, 290f, 60f), "looked at their base just now");
            Assert.IsFalse(RetreatLogic.IntelFresh(300f, 100f, 200f, 60f), "both stale");
            Assert.IsFalse(RetreatLogic.IntelFresh(300f, -999f, -999f, 60f), "never seen anything");
        }

        // ---------- Expansion ----------

        [Test]
        public void ExpandsWhenSaturatedAndSafe()
        {
            var p = AIProfile.For(Difficulty.Normal);
            Assert.IsTrue(ExpansionPlanner.ShouldExpand(p.workersPerBase, 1, 0, p, 400f, 450f, false));
            Assert.IsFalse(ExpansionPlanner.ShouldExpand(p.workersPerBase, 1, 0, p, 400f, 450f, true), "under attack");
            Assert.IsFalse(ExpansionPlanner.ShouldExpand(p.workersPerBase, 1, 1, p, 400f, 450f, false), "one already building");
            Assert.IsFalse(ExpansionPlanner.ShouldExpand(6, 1, 0, p, 400f, 100f, false), "not saturated");
            Assert.IsFalse(ExpansionPlanner.ShouldExpand(p.workersPerBase, p.maxBases, 0, p, 400f, 450f, false), "at max bases");
            Assert.IsFalse(ExpansionPlanner.ShouldExpand(p.workersPerBase, 1, 0, p, p.expandAfter - 1f, 450f, false), "too early");
        }

        [Test]
        public void ChoosesNearestFreeSiteOnItsOwnSide()
        {
            var sites = new List<Vector3> { new Vector3(100, 0, 100), new Vector3(16, 0, 58), new Vector3(58, 0, 16), new Vector3(80, 0, 24), new Vector3(16, 0, 16) };
            var free = new List<bool> { true, true, true, true, false };
            Vector3 home = new Vector3(16, 0, 16), enemy = new Vector3(104, 0, 104);
            int pick = ExpansionPlanner.ChooseSite(sites, free, home, enemy);
            Assert.That(pick, Is.EqualTo(1).Or.EqualTo(2));
            free[1] = false; free[2] = false;
            Assert.AreEqual(3, ExpansionPlanner.ChooseSite(sites, free, home, enemy));
            free[3] = false;
            Assert.AreEqual(-1, ExpansionPlanner.ChooseSite(sites, free, home, enemy), "only a site in the enemy's lap is left");
        }

        // ---------- Micro ----------

        [Test]
        public void FocusFirePrefersWoundedTargets()
        {
            var picket = Compact.Unit("picket"); var deckhand = Drift.Unit("deckhand");
            Assert.Less(MicroLogic.FocusScore(picket, deckhand, 8f, 4f), MicroLogic.FocusScore(picket, deckhand, 35f, 4f));
        }

        [Test]
        public void FocusFirePrefersTargetsTheAttackerCounters()
        {
            var gantry = Compact.Unit("gantry");
            Assert.Less(MicroLogic.FocusScore(gantry, Drift.Unit("rambarge"), 160f, 5f),
                        MicroLogic.FocusScore(gantry, Drift.Unit("rambarge"), 320f, 5f));
            // a gantry kills an armored target faster per hit point than its plain damage would suggest
            Assert.Less(MicroLogic.FocusScore(gantry, Drift.Unit("rambarge"), 100f, 5f),
                        MicroLogic.FocusScore(gantry, Drift.Unit("scrapjack"), 100f, 5f) * 1.5f);
        }

        [Test]
        public void PullsBackOnlyHurtUnitsUnderThreat()
        {
            Assert.IsTrue(MicroLogic.ShouldPullBack(20f, 100f, true));
            Assert.IsFalse(MicroLogic.ShouldPullBack(20f, 100f, false));
            Assert.IsFalse(MicroLogic.ShouldPullBack(80f, 100f, true));
        }
    
        [Test]
        public void ARetreatTheEnemyWouldRunDownIsFoughtOut()
        {
            Assert.IsTrue(RetreatLogic.CanEscape(3.0f, 3.1f, 60f), "about as fast");
            Assert.IsFalse(RetreatLogic.CanEscape(3.0f, 3.9f, 60f), "slower and far from home");
            Assert.IsTrue(RetreatLogic.CanEscape(3.0f, 3.9f, RetreatLogic.SafeRetreatDistance), "home is close");
            Assert.IsTrue(RetreatLogic.CanEscape(0f, 3.9f, 60f), "unknown speed never blocks a retreat");
            Assert.IsTrue(RetreatLogic.CanEscape(3.0f, 0f, 60f), "only turrets: they don't chase");
        }

        [Test]
        public void ArmyTallySpeedIsWeightedByPowerAndIgnoresTurrets()
        {
            var slow = new UnitDef { id = "slow", hp = 100, damage = 10, cooldown = 1, range = 5, speed = 2f };
            var fast = new UnitDef { id = "fast", hp = 100, damage = 10, cooldown = 1, range = 5, speed = 4f };
            var t = new ArmyTally();
            Assert.AreEqual(0f, t.Speed);
            t.Add(slow, 100); t.Add(fast, 100);
            Assert.AreEqual(3f, t.Speed, 1e-4f);
            t.AddTurret(new BuildingDef { id = "gun", hp = 400, damage = 10, range = 7, cooldown = 1 }, 400, 0f);
            Assert.AreEqual(3f, t.Speed, 1e-4f);
            var copy = new ArmyTally(); copy.CopyFrom(t);
            Assert.AreEqual(3f, copy.Speed, 1e-4f);
            t.Clear();
            Assert.AreEqual(0f, t.Speed);
        }

        [Test]
        public void OutmatchedDefendersHoldAtTheMainBase()
        {
            Assert.IsTrue(DefenceLogic.ShouldHold(100f, 200f, 300f, 30f, 16f), "a bigger attack still out at an outlying base");
            Assert.IsFalse(DefenceLogic.ShouldHold(100f, 200f, 300f, 8f, 16f), "at the main base: everyone fights");
            Assert.IsFalse(DefenceLogic.ShouldHold(100f, 400f, 300f, 30f, 16f), "strong enough to go out");
            Assert.IsFalse(DefenceLogic.ShouldHold(0f, 200f, 300f, 30f, 16f), "nobody home to hold");
        }
}
}

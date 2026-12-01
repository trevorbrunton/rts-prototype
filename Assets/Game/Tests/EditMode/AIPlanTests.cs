using NUnit.Framework;
using UnityEngine;

namespace RTS.Tests
{
    /// <summary>The AI's state machines: the army's attack and retreat cycle, foundations and losing every base.</summary>
    public class AIPlanTests
    {
        // ---------- Army plan ----------

        static ArmyPlanMachine Attacking(float at = 300f)
        {
            var m = new ArmyPlanMachine(0f);
            Assert.IsTrue(m.TryLaunch(at, true, 60f));
            return m;
        }

        [Test]
        public void LaunchesOnlyWhenReadyAndAllowed()
        {
            var m = new ArmyPlanMachine(240f);
            Assert.IsFalse(m.TryLaunch(200f, true, 60f), "before the first attack time");
            Assert.IsFalse(m.TryLaunch(250f, false, 60f), "not ready");
            Assert.IsTrue(m.TryLaunch(250f, true, 60f));
            Assert.AreEqual(ArmyPlan.Attack, m.Plan);
            Assert.AreEqual(1, m.Attacks);
            Assert.IsFalse(m.TryLaunch(251f, true, 60f), "already attacking");
        }

        [Test]
        public void NoAttackLaunchedWhileDefending()
        {
            var m = new ArmyPlanMachine(0f);
            m.SetThreat(true);
            Assert.IsFalse(m.TryLaunch(100f, true, 60f));
            m.SetThreat(false);
            Assert.IsTrue(m.TryLaunch(100f, true, 60f));
        }

        [Test]
        public void ABaseThreatDoesNotCancelARetreat()
        {
            var m = Attacking();
            Assert.IsTrue(m.StartRetreat(310f, 20f));
            m.SetThreat(true);
            Assert.AreEqual(ArmyPlan.Retreat, m.Plan);
            Assert.IsTrue(m.Defending);
            m.SetThreat(false);
            Assert.AreEqual(ArmyPlan.Retreat, m.Plan, "resumes the retreat");
            Assert.AreEqual(310f, m.RetreatStarted, 1e-4, "with its timer");
            Assert.IsFalse(m.TryLaunch(312f, true, 60f), "and doesn't flip to attacking");
        }

        [Test]
        public void ABaseThreatDoesNotCancelAnAttackElsewhere()
        {
            var m = Attacking();
            m.SetThreat(true);
            Assert.AreEqual(ArmyPlan.Attack, m.Plan);
            Assert.IsTrue(m.StartRetreat(320f, 20f), "the attack force still checks its own fight");
            m.SetThreat(false);
            Assert.AreEqual(ArmyPlan.Retreat, m.Plan);
        }

        [Test]
        public void RetreatLocksOutTheNextAttack()
        {
            var m = Attacking(300f);       // cooldown 60: next allowed at 360
            m.StartRetreat(380f, 20f);     // lock until 400
            Assert.IsTrue(m.FinishRetreat(385f, true, 25f));
            Assert.AreEqual(ArmyPlan.Build, m.Plan);
            Assert.IsFalse(m.TryLaunch(390f, true, 60f));
            Assert.IsTrue(m.TryLaunch(401f, true, 60f));
            Assert.AreEqual(1, m.Retreats);
        }

        [Test]
        public void RetreatEndsOnRegroupOrTimeout()
        {
            var m = Attacking();
            m.StartRetreat(310f, 20f);
            Assert.IsFalse(m.FinishRetreat(320f, false, 25f));
            Assert.IsTrue(m.FinishRetreat(336f, false, 25f));
            Assert.IsFalse(m.StartRetreat(340f, 20f), "only an attack can retreat");
        }

        [Test]
        public void RecallOrLosingTheAttackGoesBackToBuilding()
        {
            var m = Attacking();
            m.Recall();
            Assert.AreEqual(ArmyPlan.Build, m.Plan);
            m = Attacking(300f);
            m.AttackSpent(330f, 60f);
            Assert.AreEqual(ArmyPlan.Build, m.Plan);
            Assert.GreaterOrEqual(m.NextAttackAllowed, 360f);
        }

        [Test]
        public void CountsEachThreatOnce()
        {
            var m = new ArmyPlanMachine(0f);
            m.SetThreat(true); m.SetThreat(true); m.SetThreat(false); m.SetThreat(true);
            Assert.AreEqual(2, m.Defences);
            Assert.AreEqual("defend", m.Label(false));
            m.SetThreat(false);
            Assert.AreEqual("expand", m.Label(true));
            Assert.AreEqual("build", m.Label(false));
        }

        // ---------- Foundations ----------

        [Test]
        public void SendsAWorkerToAnAbandonedFoundation()
        {
            Assert.AreEqual(FoundationAction.SendWorker, ConstructionLogic.ForFoundation(false, true, 3f, 45f));
            Assert.AreEqual(FoundationAction.Wait, ConstructionLogic.ForFoundation(true, true, 3f, 45f), "someone is on it");
            Assert.AreEqual(FoundationAction.Wait, ConstructionLogic.ForFoundation(false, false, 3f, 45f), "nobody free yet");
        }

        [Test]
        public void CancelsAFoundationThatStalls()
        {
            Assert.AreEqual(FoundationAction.Cancel, ConstructionLogic.ForFoundation(true, true, 50f, 45f));
            Assert.AreEqual(FoundationAction.Cancel, ConstructionLogic.ForFoundation(false, false, 50f, 45f));
        }

        // ---------- No base left ----------

        [Test]
        public void RebuildsTheBaseWhenItCan()
        {
            var hq = Factions.Directorate.Building("command_hub");
            Assert.AreEqual(NoBaseAction.RebuildBase, BaseRecovery.WhenNoBase(0, 3, 450f, 0f, hq));
            Assert.AreEqual(NoBaseAction.WaitForBase, BaseRecovery.WhenNoBase(1, 3, 450f, 0f, hq), "one is already going up");
            Assert.AreEqual(NoBaseAction.AllIn, BaseRecovery.WhenNoBase(0, 3, 100f, 0f, hq), "can't afford it");
            Assert.AreEqual(NoBaseAction.AllIn, BaseRecovery.WhenNoBase(0, 0, 900f, 0f, hq), "nobody to build it");
            Assert.AreEqual(NoBaseAction.AllIn, BaseRecovery.WhenNoBase(1, 0, 900f, 0f, hq), "nobody to finish it");
        }

        // ---------- Pulling back ----------

        [Test]
        public void PulledBackUnitsStayHomeUntilHealedOrTheFightEnds()
        {
            Assert.IsTrue(MicroLogic.ShouldPullBack(25f, 100f, true, 0.3f));
            Assert.IsFalse(MicroLogic.ShouldPullBack(35f, 100f, true, 0.3f));
            Assert.IsFalse(MicroLogic.ReleasePulledBack(30f, 100f, 10f, true, 3f), "still hurt, fight still on");
            Assert.IsFalse(MicroLogic.ReleasePulledBack(90f, 100f, 1f, true, 3f), "too soon");
            Assert.IsTrue(MicroLogic.ReleasePulledBack(75f, 100f, 10f, true, 3f), "healed");
            Assert.IsTrue(MicroLogic.ReleasePulledBack(30f, 100f, 10f, false, 3f), "fight over");
        }

        // ---------- Vision ----------

        [Test]
        public void VisionMapSeesOnlyWhatWasRevealed()
        {
            var v = new VisionMap(40, 40);
            v.Reveal(new Vector3(10, 0, 10), 5f);
            Assert.IsTrue(v.IsVisible(new Vector3(12, 0, 11)));
            Assert.IsFalse(v.IsVisible(new Vector3(20, 0, 10)));
            Assert.IsFalse(v.IsVisible(new Vector3(-5, 0, 10)), "off the map");
            Assert.IsTrue(v.SeesRect(new Vector2Int(14, 9), 3), "a footprint counts when any cell is in view");
            Assert.IsFalse(v.SeesRect(new Vector2Int(20, 20), 3));
            v.Clear();
            Assert.IsFalse(v.IsVisible(new Vector3(10, 0, 10)));
        }
    }
}

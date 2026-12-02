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
            var hq = Factions.Compact.Building("gatehouse");
            Assert.AreEqual(NoBaseAction.RebuildBase, BaseRecovery.WhenNoBase(0, 3, 450f, 0f, hq));
            Assert.AreEqual(NoBaseAction.WaitForBase, BaseRecovery.WhenNoBase(1, 3, 450f, 0f, hq), "one is already going up");
            Assert.AreEqual(NoBaseAction.AllIn, BaseRecovery.WhenNoBase(0, 3, 100f, 0f, hq), "can't afford it");
            Assert.AreEqual(NoBaseAction.AllIn, BaseRecovery.WhenNoBase(0, 0, 900f, 0f, hq), "nobody to build it");
            Assert.AreEqual(NoBaseAction.AllIn, BaseRecovery.WhenNoBase(1, 0, 900f, 0f, hq), "nobody to finish it");
        }

        [Test]
        public void ARestoredAIWithoutABaseStillActs()
        {
            // a fresh controller (after loading a save) has never seen a complete base of its own
            Assert.IsFalse(BaseRecovery.Placed(false, 0, 0), "nothing of ours yet: the scenario hasn't placed us");
            Assert.IsTrue(BaseRecovery.Placed(false, 3, 0), "saved after the last base fell: workers left, so act");
            Assert.IsTrue(BaseRecovery.Placed(false, 0, 1), "a foundation left");
            Assert.IsTrue(BaseRecovery.Placed(true, 0, 0));
        }

        [Test]
        public void AWorkerScoutCountsAsABuilderWhenTheBaseIsGone()
        {
            var hq = Factions.Compact.Building("gatehouse");
            int builders = BaseRecovery.Builders(0, false, true);
            Assert.AreEqual(1, builders, "the scout is the last worker");
            Assert.AreEqual(NoBaseAction.RebuildBase, BaseRecovery.WhenNoBase(0, builders, 450f, 0f, hq));
            Assert.AreEqual(2, BaseRecovery.Builders(1, true, false));
            Assert.AreEqual(0, BaseRecovery.Builders(0, false, false));
        }

        // ---------- Recalling the attack ----------

        [Test]
        public void ARetreatIsNeverRecalledToDefend()
        {
            var m = Attacking();
            m.StartRetreat(310f, 20f);
            m.SetThreat(true);
            Assert.IsFalse(m.ShouldRecall(5, 50f, 0f), "no army at home, but the retreating force is not redirected");
            m.Recall();
            Assert.AreEqual(ArmyPlan.Retreat, m.Plan, "a recall leaves a retreat alone");
            Assert.AreEqual(310f, m.RetreatStarted, 1e-4);
        }

        [Test]
        public void AnAttackIsRecalledWhenHomeCannotHold()
        {
            var m = Attacking();
            m.SetThreat(true);
            Assert.IsTrue(m.ShouldRecall(5, 50f, 0f));
            Assert.IsFalse(m.ShouldRecall(5, 50f, 100f), "home holds on its own");
            Assert.IsFalse(m.ShouldRecall(0, 50f, 0f), "nobody out to call back");
            Assert.IsFalse(new ArmyPlanMachine(0f).ShouldRecall(5, 50f, 0f), "not attacking");
        }

        // ---------- Expansion trip ----------

        [Test]
        public void KeepsSavingForTheBaseForTheWholeTrip()
        {
            const float hqOre = 400f;
            bool saving = ExpansionPlanner.SavingForBase(true, false);
            Assert.IsTrue(saving, "builder still walking to the site");
            // the HQ is affordable right now: production must not spend into its price
            Assert.IsFalse(ExpansionPlanner.MaySpend(saving, false, hqOre + 50f, 100f, hqOre));
            Assert.IsTrue(ExpansionPlanner.MaySpend(saving, false, hqOre + 150f, 100f, hqOre), "only the surplus");
            Assert.IsTrue(ExpansionPlanner.MaySpend(saving, true, hqOre + 50f, 100f, hqOre), "defending comes first");
            Assert.IsTrue(ExpansionPlanner.SavingForBase(false, true), "waiting to set off");
            Assert.IsFalse(ExpansionPlanner.SavingForBase(false, false));
            Assert.IsTrue(ExpansionPlanner.MaySpend(false, false, 10f, 5f, hqOre));
        }

        // ---------- Builders ----------

        [Test]
        public void ALoadedWorkerCanStillBuild()
        {
            float loaded = ConstructionLogic.BuilderCost(5f, false, true);
            Assert.Less(loaded, float.PositiveInfinity, "the last worker may be carrying cargo it can't drop off");
            Assert.Less(ConstructionLogic.BuilderCost(30f, false, false), loaded, "an empty-handed worker is preferred");
            Assert.AreEqual(float.PositiveInfinity, ConstructionLogic.BuilderCost(1f, true, false), "already building");
        }

        // ---------- Scouting ----------

        [Test]
        public void AScoutStoppedShortHasFailedNotArrived()
        {
            Assert.AreEqual(ScoutProgress.Arrived, ScoutLogic.Check(3f, false, 5f));
            Assert.AreEqual(ScoutProgress.Arrived, ScoutLogic.Check(3f, true, 5f));
            Assert.AreEqual(ScoutProgress.Travelling, ScoutLogic.Check(20f, false, 5f));
            Assert.AreEqual(ScoutProgress.Failed, ScoutLogic.Check(20f, true, 5f), "idle far from the point: unreachable");
        }

        [Test]
        public void AFailedLookDoesNotHoldTheAttack()
        {
            Assert.IsTrue(ScoutLogic.HoldAttackForLook(false, LookState.NotLooked), "old news: look first");
            Assert.IsFalse(ScoutLogic.HoldAttackForLook(true, LookState.NotLooked));
            Assert.IsFalse(ScoutLogic.HoldAttackForLook(false, LookState.Unreachable), "that look just failed: go on what we know");
        }

        [Test]
        public void ACompletedLookReleasesTheHoldEvenWhenNothingWasThere()
        {
            // review 4753864040: no enemy HQ known, so the look goes to a base site; arriving there and finding it empty
            // refreshes no base sighting, but it is still a finished look and must let the attack go
            Assert.IsFalse(ScoutLogic.HoldAttackForLook(false, LookState.Arrived), "looked, nothing there: attack on what we know");
        }

        [Test]
        public void ALostScoutLetsTheArmyLookForLongerThanAScoutThatStoppedShort()
        {
            // round 3: Normal sides fed single Pickets to the Drift and held the attack for a look that never came
            var home = new Vector3(100f, 0f, 100f);
            var looks = new LookMemory();
            looks.RecordFailed(home, 100f, ScoutLogic.LostLookSeconds);
            Assert.Greater(ScoutLogic.LostLookSeconds, ScoutLogic.FailedLookSeconds);
            Assert.IsFalse(ScoutLogic.HoldAttackForLook(false, looks.At(home, 100f + ScoutLogic.FailedLookSeconds + 1f)),
                "still no hold after a stopped-short look would have expired");
            Assert.IsTrue(ScoutLogic.HoldAttackForLook(false, looks.At(home, 100f + ScoutLogic.LostLookSeconds + 1f)), "forgotten in the end");
        }

        [Test]
        public void TheScoutIsTheCheapestOfTheFastestUnits()
        {
            // three units, any order: only those within 90% of the fastest count, then the cheapest of them
            float[] speed = { 5f, 4.6f, 4.2f }, cost = { 100f, 50f, 30f };
            foreach (var order in new[] { new[] { 0, 1, 2 }, new[] { 2, 1, 0 }, new[] { 1, 2, 0 } })
            {
                float max = 0f; foreach (var i in order) max = Mathf.Max(max, speed[i]);
                int best = -1;
                foreach (var i in order)
                    if (ScoutLogic.FastEnough(speed[i], max) && (best < 0 || ScoutLogic.BetterScout(speed[i], cost[i], speed[best], cost[best]))) best = i;
                Assert.AreEqual(1, best, "4.6 is fast enough and cheaper; 4.2 is too slow whatever the order");
            }
            Assert.IsFalse(ScoutLogic.FastEnough(3f, 4.4f), "a Picket beside a faster unit");
            Assert.IsTrue(ScoutLogic.BetterScout(5f, 50f, 4.8f, 50f), "same cost: the faster");
            Assert.IsFalse(ScoutLogic.BetterScout(4f, 50f, 4f, 50f), "a tie keeps the first");
        }

        [Test]
        public void AScoutKilledNearHomeHoldsTheLookOnlyBriefly()
        {
            Assert.AreEqual(ScoutLogic.LostLookSeconds, ScoutLogic.LostHoldSeconds(60f, 100f), "killed past halfway");
            Assert.AreEqual(ScoutLogic.FailedLookSeconds, ScoutLogic.LostHoldSeconds(10f, 100f), "killed by a raid near home");
            Assert.AreEqual(ScoutLogic.FailedLookSeconds, ScoutLogic.LostHoldSeconds(0f, 0f));
        }

        [Test]
        public void LookMemoryKeepsArrivedUnreachableAndNotLookedApart()
        {
            var site = new Vector3(100f, 0f, 100f);
            var other = new Vector3(20f, 0f, 20f);
            var looks = new LookMemory();
            Assert.AreEqual(LookState.NotLooked, looks.At(site, 10f), "nothing recorded yet");
            Assert.AreEqual(LookState.NotLooked, looks.At(null, 10f));

            looks.RecordArrived(site, 10f, 30f);
            Assert.AreEqual(LookState.Arrived, looks.At(site, 20f));
            Assert.AreEqual(LookState.Arrived, looks.At(site + new Vector3(3f, 0f, 0f), 20f), "the same place, give or take");
            Assert.AreEqual(LookState.NotLooked, looks.At(other, 20f), "somewhere else");
            Assert.AreEqual(LookState.NotLooked, looks.At(site, 41f), "a finished look releases the hold only for a while");

            looks.RecordFailed(other, 50f, ScoutLogic.FailedLookSeconds);
            Assert.AreEqual(LookState.Unreachable, looks.At(other, 60f));
            Assert.AreEqual(LookState.NotLooked, looks.At(other, 50f + ScoutLogic.FailedLookSeconds + 1f));

            // both kinds remembered at once, for different points
            looks.RecordArrived(site, 60f, 30f);
            Assert.AreEqual(LookState.Arrived, looks.At(site, 61f));
            Assert.AreEqual(LookState.Unreachable, looks.At(other, 61f));

            // at the same point the latest outcome counts
            looks.RecordFailed(site, 70f, ScoutLogic.FailedLookSeconds);
            Assert.AreEqual(LookState.Unreachable, looks.At(site, 71f));
            looks.RecordArrived(site, 80f, 30f);
            Assert.AreEqual(LookState.Arrived, looks.At(site, 81f));
        }

        [Test]
        public void StaleIntelHoldsTheAttackUntilTheLookAtTheRequestedPointIsDone()
        {
            // the AI's loop with stale army news and no known HQ: hold and request a look; the scout arrives at an
            // empty site; the attack may go; once that look is old, a new one is wanted
            var site = new Vector3(90f, 0f, 90f);
            var looks = new LookMemory();
            bool fresh = RetreatLogic.IntelFresh(300f, 100f, -999f, 60f);
            Assert.IsFalse(fresh);
            Assert.IsTrue(ScoutLogic.HoldAttackForLook(fresh, looks.At(site, 300f)), "not yet looked: hold");
            looks.RecordArrived(site, 320f, ScoutLogic.LookedHoldSeconds(60f));
            // a look somewhere else (a rescouted expansion, and a failed one) must not erase the enemy-home look
            looks.RecordArrived(new Vector3(30f, 0f, 70f), 320.5f, ScoutLogic.LookedHoldSeconds(60f));
            looks.RecordFailed(new Vector3(60f, 0f, 20f), 320.7f, 45f);
            Assert.AreEqual(LookState.Unreachable, looks.At(new Vector3(60f, 0f, 20f), 321f), "other places keep their own state");
            Assert.IsFalse(ScoutLogic.HoldAttackForLook(fresh, looks.At(site, 321f)), "arrived: go");
            Assert.IsTrue(ScoutLogic.HoldAttackForLook(fresh, looks.At(site, 320f + ScoutLogic.LookedHoldSeconds(60f) + 1f)), "bounded");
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

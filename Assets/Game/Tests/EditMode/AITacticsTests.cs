using NUnit.Framework;

namespace RTS.Tests
{
    /// <summary>
    /// Round 1b AI rules: research, abilities, moving out instead of idling, pushing on after a won defence and
    /// keeping the means to rebuild a lost base. Pure rules, no scene.
    /// </summary>
    public class AITacticsTests
    {
        static FactionDef Dir => Factions.Directorate;
        static FactionDef Thorn => Factions.Thornwild;

        // ---------- Research ----------

        [Test]
        public void ResearchesWeaponsThenArmourThenTheLevelTwos()
        {
            Assert.AreEqual(UpgradeType.Weapons, ResearchPlanner.Next(0, 0, false, false, 2));
            Assert.AreEqual(UpgradeType.Armor, ResearchPlanner.Next(1, 0, false, false, 2));
            Assert.AreEqual(UpgradeType.Weapons, ResearchPlanner.Next(1, 1, false, false, 2));
            Assert.AreEqual(UpgradeType.Armor, ResearchPlanner.Next(2, 1, false, false, 2));
            Assert.IsNull(ResearchPlanner.Next(2, 2, false, false, 2), "all done");
        }

        [Test]
        public void ResearchSkipsALineAlreadyBeingResearchedAndStopsAtTheCap()
        {
            Assert.AreEqual(UpgradeType.Armor, ResearchPlanner.Next(0, 0, true, false, 2), "weapons 1 under way: armour 1 next");
            Assert.IsNull(ResearchPlanner.Next(0, 0, true, true, 2));
            Assert.IsNull(ResearchPlanner.Next(1, 1, false, false, 1), "capped at level 1 (Easy)");
            Assert.AreEqual(UpgradeType.Armor, ResearchPlanner.Next(1, 0, false, false, 1));
        }

        [Test]
        public void ResearchWaitsForCostPlusReserveAndNeverWhileSaving()
        {
            Assert.IsTrue(ResearchPlanner.CanStart(100, 100, 150f, 150f, 50f, false), "cost plus reserve of both");
            Assert.IsFalse(ResearchPlanner.CanStart(100, 100, 149f, 500f, 50f, false), "ore short of cost plus reserve");
            Assert.IsFalse(ResearchPlanner.CanStart(100, 100, 500f, 99f, 0f, false), "flux short");
            Assert.IsFalse(ResearchPlanner.CanStart(100, 100, 900f, 900f, 0f, true), "saving for a base");
        }

        [Test]
        public void HardResearchesFirstNormalResearchesEasyLateOrLittle()
        {
            var e = AIProfile.For(Difficulty.Easy); var n = AIProfile.For(Difficulty.Normal); var h = AIProfile.For(Difficulty.Hard);
            Assert.IsTrue(h.prioritiseResearch);
            Assert.IsFalse(n.prioritiseResearch); Assert.IsFalse(e.prioritiseResearch);
            Assert.AreEqual(2, h.researchMaxLevel); Assert.AreEqual(2, n.researchMaxLevel);
            Assert.LessOrEqual(e.researchMaxLevel, 1);
            Assert.Greater(e.researchAfter, n.researchAfter);
            Assert.LessOrEqual(h.researchReserve, n.researchReserve);
            Assert.Less(n.researchReserve, e.researchReserve);
        }

        [Test]
        public void TheLevelTwoReserveIsLargerThanTheLevelOne()
        {
            var n = AIProfile.For(Difficulty.Normal);
            Assert.Greater(ResearchPlanner.Reserve(n, 2), ResearchPlanner.Reserve(n, 1));
        }

        // ---------- Abilities ----------

        [Test]
        public void OverclocksOnlyInAFightAndWithHealthToSpare()
        {
            Assert.IsTrue(AbilityAI.ShouldOverclock(50f, 50f, 8f, true));
            Assert.IsFalse(AbilityAI.ShouldOverclock(50f, 50f, 8f, false), "nothing in range");
            Assert.IsFalse(AbilityAI.ShouldOverclock(30f, 50f, 8f, true), "too hurt to pay the health");
        }

        [Test]
        public void AnchorsWhileHoldingAgainstEnemiesInReachAndUnanchorsToMove()
        {
            Assert.AreEqual(AnchorAction.Anchor, AbilityAI.Anchor(false, 2, true, false));
            Assert.AreEqual(AnchorAction.Keep, AbilityAI.Anchor(false, 0, true, false), "nobody to shoot");
            Assert.AreEqual(AnchorAction.Keep, AbilityAI.Anchor(false, 3, false, false), "the army is on the move");
            Assert.AreEqual(AnchorAction.Keep, AbilityAI.Anchor(false, 3, true, true), "about to move");
            Assert.AreEqual(AnchorAction.Keep, AbilityAI.Anchor(true, 1, true, false), "the fight goes on");
            Assert.AreEqual(AnchorAction.Unanchor, AbilityAI.Anchor(true, 0, true, false), "the fight moved on");
            Assert.AreEqual(AnchorAction.Unanchor, AbilityAI.Anchor(true, 2, true, true), "the army moves (or retreats)");
        }

        [Test]
        public void StrikesPreferAKillThenAHeavyThenTheWeakest()
        {
            var spiner = Thorn.Unit("spiner"); var behemoth = Thorn.Unit("behemoth"); var trooper = Dir.Unit("trooper"); var bastion = Dir.Unit("bastion");
            float killable = AbilityAI.StrikeScore(trooper, 15f, 22f, 6f);
            float heavy = AbilityAI.StrikeScore(bastion, 200f, 22f, 6f);
            float healthy = AbilityAI.StrikeScore(trooper, 50f, 22f, 2f);
            Assert.Less(killable, heavy);
            Assert.Less(heavy, healthy);
            Assert.Less(AbilityAI.StrikeScore(spiner, 20f, 15f, 3f), AbilityAI.StrikeScore(spiner, 35f, 15f, 3f), "weaker first");
            Assert.Less(AbilityAI.StrikeScore(behemoth, 300f, 15f, 3f), AbilityAI.StrikeScore(spiner, 35f, 15f, 3f));
        }

        [Test]
        public void APounceGoesForLightPreyNotIntoTheHeavies()
        {
            // a Ravager's bonus is against light targets; leaping onto a Bastion in the middle of the enemy army is suicide
            var trooper = Dir.Unit("trooper"); var bastion = Dir.Unit("bastion");
            Assert.Less(AbilityAI.StrikeScore(trooper, 50f, 15f, 5f, false), AbilityAI.StrikeScore(bastion, 200f, 15f, 3f, false));
            Assert.Less(AbilityAI.StrikeScore(bastion, 10f, 15f, 5f, false), AbilityAI.StrikeScore(trooper, 50f, 15f, 3f, false), "a kill is still a kill");
        }

        [Test]
        public void DashesOnlyToCloseAGapItCanCross()
        {
            Assert.IsTrue(AbilityAI.ShouldDash(8f, 3f, 7f));
            Assert.IsFalse(AbilityAI.ShouldDash(3.5f, 3f, 7f), "already in reach");
            Assert.IsFalse(AbilityAI.ShouldDash(14f, 3f, 7f), "too far to matter");
        }

        [Test]
        public void StompsOnlyIntoACrowd()
        {
            Assert.IsTrue(AbilityAI.ShouldStomp(3, 3));
            Assert.IsFalse(AbilityAI.ShouldStomp(2, 3));
        }

        [Test]
        public void HealsOnlyUnitsMissingAGoodShareOfTheirHealth()
        {
            Assert.IsTrue(AbilityAI.NeedsHeal(100f, 220f, 60f));
            Assert.IsFalse(AbilityAI.NeedsHeal(200f, 220f, 60f), "a scratch");
            Assert.IsTrue(AbilityAI.NeedsHeal(20f, 45f, 80f), "small unit, half gone");
        }

        [Test]
        public void HardUsesAbilitiesMostEasyRarely()
        {
            var e = AIProfile.For(Difficulty.Easy); var n = AIProfile.For(Difficulty.Normal); var h = AIProfile.For(Difficulty.Hard);
            Assert.Greater(h.abilityChance, n.abilityChance);
            Assert.Greater(n.abilityChance, e.abilityChance);
            Assert.Greater(e.abilityChance, 0f, "Easy still uses them sometimes");
            Assert.Less(h.abilityInterval, e.abilityInterval);
            Assert.LessOrEqual(h.abilityInterval, n.abilityInterval);
            Assert.GreaterOrEqual(h.abilityInterval, h.thinkInterval, "throttled, never every frame");
            Assert.IsTrue(h.smartAbilityTargets); Assert.IsFalse(e.smartAbilityTargets);
            // round 1b: Easy anchored at the wrong moments (5 s between decisions) and lost Bastions that couldn't follow
            Assert.IsTrue(h.anchors); Assert.IsTrue(n.anchors); Assert.IsFalse(e.anchors);
        }

        // ---------- Moving out ----------

        [Test]
        public void MovesOutOnceTheArmyIsBigEnough()
        {
            Assert.IsTrue(MoveOutLogic.ShouldMoveOut(40, 40, 0f, 75f, 8, 100f, 500f, 0.7f), "big army goes even against a stronger known enemy");
            Assert.IsFalse(MoveOutLogic.ShouldMoveOut(30, 40, 0f, 75f, 8, 100f, 50f, 0.7f), "neither big enough nor idle long");
        }

        [Test]
        public void MovesOutAfterIdlingUnlessHopelesslyOutmatched()
        {
            Assert.IsTrue(MoveOutLogic.ShouldMoveOut(12, 40, 80f, 75f, 8, 100f, 130f, 0.7f));
            Assert.IsTrue(MoveOutLogic.ShouldMoveOut(12, 40, 80f, 75f, 8, 100f, 0f, 0.7f), "nothing known");
            Assert.IsFalse(MoveOutLogic.ShouldMoveOut(12, 40, 80f, 75f, 8, 100f, 200f, 0.7f), "hopeless");
            Assert.IsFalse(MoveOutLogic.ShouldMoveOut(6, 40, 200f, 75f, 8, 100f, 0f, 0.7f), "too few to go anywhere");
        }

        [Test]
        public void TheIdleClockRunsOnlyWhileIdle()
        {
            var c = new IdleClock();
            Assert.AreEqual(0f, c.Update(100f, true), 1e-4);
            Assert.AreEqual(30f, c.Update(130f, true), 1e-4);
            Assert.AreEqual(0f, c.Update(131f, false), 1e-4);
            Assert.AreEqual(0f, c.Update(140f, true), 1e-4, "starts again");
            Assert.AreEqual(5f, c.Update(145f, true), 1e-4);
        }

        [Test]
        public void HardMovesOutSoonestEasyLatest()
        {
            var e = AIProfile.For(Difficulty.Easy); var n = AIProfile.For(Difficulty.Normal); var h = AIProfile.For(Difficulty.Hard);
            Assert.That(h.idleMoveOut, Is.InRange(55f, 95f));
            Assert.That(n.idleMoveOut, Is.InRange(55f, 95f));
            Assert.That(e.idleMoveOut, Is.InRange(55f, 95f));
            Assert.LessOrEqual(h.idleMoveOut, n.idleMoveOut);
            Assert.LessOrEqual(n.idleMoveOut, e.idleMoveOut);
            Assert.Greater(e.moveOutSupply, 0); Assert.Greater(h.moveOutSupply, 0);
        }

        [Test]
        public void PushesOnAfterWinningADefence()
        {
            var m = new ArmyPlanMachine(100f);
            m.SetThreat(true);
            m.SetThreat(false, 300f);
            Assert.AreEqual(300f, m.DefenceEndedAt, 1e-4);
            Assert.IsTrue(MoveOutLogic.PushOn(310f, m.DefenceEndedAt, 20f, 12, 8, 300f, 200f));
            Assert.IsFalse(MoveOutLogic.PushOn(330f, m.DefenceEndedAt, 20f, 12, 8, 300f, 200f), "the window has closed");
            Assert.IsFalse(MoveOutLogic.PushOn(310f, m.DefenceEndedAt, 20f, 4, 8, 300f, 200f), "too few left");
            Assert.IsFalse(MoveOutLogic.PushOn(310f, m.DefenceEndedAt, 20f, 12, 8, 100f, 200f), "they're still stronger");
        }

        [Test]
        public void APushSkipsTheAttackCooldownButNotTheRetreatLockOrTheFirstAttackTime()
        {
            var m = new ArmyPlanMachine(200f);
            Assert.IsFalse(m.TryLaunch(150f, true, 60f, true), "before the first attack time");
            Assert.IsTrue(m.TryLaunch(250f, true, 60f));
            m.StartRetreat(260f, 20f);                      // locked until 280
            Assert.IsTrue(m.FinishRetreat(262f, true, 25f));
            Assert.IsFalse(m.TryLaunch(270f, true, 60f, true), "retreat lock holds");
            Assert.IsFalse(m.TryLaunch(285f, true, 60f), "the normal cooldown still runs to 310");
            Assert.IsTrue(m.TryLaunch(285f, true, 60f, true), "a push skips it");
        }

        // ---------- Scouting ----------

        [Test]
        public void EasyScoutsBeforeTheEnemyHasAnArmyAtHome()
        {
            // round 1: Easy's worker scout left at 150 s and died to the enemy's first units at their rally point
            var e = AIProfile.For(Difficulty.Easy);
            Assert.LessOrEqual(e.scoutTime, 90f);
            Assert.Greater(e.scoutTime, AIProfile.For(Difficulty.Hard).scoutTime, "still later than Hard");
        }

        // ---------- Keeping a way back ----------

        [Test]
        public void KeepsTheRebuildMoneyWhileTheLastBaseIsOverrun()
        {
            Assert.IsTrue(BaseRecovery.KeepRebuildFunds(1, true, 0.5f, 100f, 100f), "badly hurt");
            Assert.IsTrue(BaseRecovery.KeepRebuildFunds(1, true, 0.9f, 500f, 100f), "far outnumbered");
            Assert.IsFalse(BaseRecovery.KeepRebuildFunds(1, true, 0.9f, 100f, 100f), "a fight we can hold");
            Assert.IsFalse(BaseRecovery.KeepRebuildFunds(2, true, 0.3f, 500f, 100f), "another base to fall back on");
            Assert.IsFalse(BaseRecovery.KeepRebuildFunds(1, false, 0.3f, 0f, 100f), "no threat");
        }

        [Test]
        public void StartsANewBaseElsewhereOnceTheLastOneIsOverrun()
        {
            // "overrun" is KeepRebuildFunds: the only base badly hurt or facing more than twice its defenders
            // (round 1b tuning: waiting for the base to drop below 60% left too few workers alive to get away)
            var hq = Dir.Building("command_hub");
            Assert.IsTrue(BaseRecovery.EvacuateNow(0, false, true, 450f, hq, 5));
            Assert.IsFalse(BaseRecovery.EvacuateNow(0, false, false, 450f, hq, 5), "not overrun");
            Assert.IsFalse(BaseRecovery.EvacuateNow(0, false, true, 300f, hq, 5), "can't pay");
            Assert.IsFalse(BaseRecovery.EvacuateNow(1, false, true, 450f, hq, 5), "one going up already");
            Assert.IsFalse(BaseRecovery.EvacuateNow(0, true, true, 450f, hq, 5), "a worker is already walking to a site");
            Assert.IsFalse(BaseRecovery.EvacuateNow(0, false, true, 450f, hq, 0), "nobody to build it");
        }

        [Test]
        public void RaisesTheRebuildMoneyByCancellingQueuedUnits()
        {
            var hq = Dir.Building("command_hub");
            Assert.IsTrue(BaseRecovery.CanRaise(250f, 200f, hq), "250 banked + 200 queued >= 400");
            Assert.IsFalse(BaseRecovery.CanRaise(100f, 200f, hq));
        }
    }
}

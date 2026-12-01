using NUnit.Framework;

namespace RTS.Tests
{
    /// <summary>
    /// Round 1b AI rules: research, abilities, moving out instead of idling, pushing on after a won defence and
    /// keeping the means to rebuild a lost base. Pure rules, no scene.
    /// </summary>
    public class AITacticsTests
    {
        static FactionDef Compact => Factions.Compact;
        static FactionDef Drift => Factions.Drift;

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
            var deckhand = Drift.Unit("deckhand"); var rambarge = Drift.Unit("rambarge"); var picket = Compact.Unit("picket"); var gantry = Compact.Unit("gantry");
            float killable = AbilityAI.StrikeScore(picket, 15f, 22f, 6f);
            float heavy = AbilityAI.StrikeScore(gantry, 200f, 22f, 6f);
            float healthy = AbilityAI.StrikeScore(picket, 50f, 22f, 2f);
            Assert.Less(killable, heavy);
            Assert.Less(heavy, healthy);
            Assert.Less(AbilityAI.StrikeScore(deckhand, 20f, 15f, 3f), AbilityAI.StrikeScore(deckhand, 35f, 15f, 3f), "weaker first");
            Assert.Less(AbilityAI.StrikeScore(rambarge, 300f, 15f, 3f), AbilityAI.StrikeScore(deckhand, 35f, 15f, 3f));
        }

        [Test]
        public void APounceGoesForLightPreyNotIntoTheHeavies()
        {
            // a Scrapjack's bonus is against light targets; leaping onto a Gantry in the middle of the enemy army is suicide
            var picket = Compact.Unit("picket"); var gantry = Compact.Unit("gantry");
            Assert.Less(AbilityAI.StrikeScore(picket, 50f, 15f, 5f, false), AbilityAI.StrikeScore(gantry, 200f, 15f, 3f, false));
            Assert.Less(AbilityAI.StrikeScore(gantry, 10f, 15f, 5f, false), AbilityAI.StrikeScore(picket, 50f, 15f, 3f, false), "a kill is still a kill");
        }

        [Test]
        public void AWorkerScoutDoesNotKeepAGantryBraced()
        {
            // PR #4 review: a lone worker scout near home counted as an enemy in reach and held Gantries anchored
            Assert.IsTrue(AbilityAI.InAnchorReach(false, 5f, 6.5f));
            Assert.IsFalse(AbilityAI.InAnchorReach(true, 5f, 6.5f), "a worker");
            Assert.IsFalse(AbilityAI.InAnchorReach(false, 7f, 6.5f), "out of reach");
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
        public void HealsTheWorstPatientThatIsWorthAHealNotJustTheWorstOverall()
        {
            // Field Repair heals 60: a Gantry-sized unit missing 30 of 220 isn't worth it, a Picket-sized one missing 21 of 45 is
            var hurt = new System.Collections.Generic.List<UnityEngine.Vector2> { new(190f, 220f), new(24f, 45f) };
            Assert.AreEqual(1, AbilityAI.BestPatient(hurt, 60f), "the smaller deficit that passes the threshold");
            hurt.Add(new(100f, 220f));
            Assert.AreEqual(2, AbilityAI.BestPatient(hurt, 60f), "the largest deficit among those that pass");
            Assert.AreEqual(-1, AbilityAI.BestPatient(new System.Collections.Generic.List<UnityEngine.Vector2> { new(200f, 220f) }, 60f), "only scratches");
            Assert.AreEqual(-1, AbilityAI.BestPatient(new System.Collections.Generic.List<UnityEngine.Vector2>(), 60f));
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
            // round 1b: Easy anchored at the wrong moments (5 s between decisions) and lost Gantries that couldn't follow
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
            m.SetThreat(true, 290f, ThreatLogic.RealSupply);
            m.SetThreat(false, 300f);
            Assert.AreEqual(300f, m.DefenceEndedAt, 1e-4);
            Assert.IsTrue(MoveOutLogic.PushOn(310f, m.DefenceEndedAt, 20f, 12, 8, 300f, 200f));
            Assert.IsFalse(MoveOutLogic.PushOn(330f, m.DefenceEndedAt, 20f, 12, 8, 300f, 200f), "the window has closed");
            Assert.IsFalse(MoveOutLogic.PushOn(310f, m.DefenceEndedAt, 20f, 4, 8, 300f, 200f), "too few left");
            Assert.IsFalse(MoveOutLogic.PushOn(310f, m.DefenceEndedAt, 20f, 12, 8, 100f, 200f), "they're still stronger");
        }

        [Test]
        public void APassingFighterIsNoDefenceToPushOnFrom()
        {
            // PR #4 review: any threat ending opened the cooldown-free push window, even one passing fighter
            var m = new ArmyPlanMachine(100f);
            m.SetThreat(true, 290f, 1);
            m.SetThreat(false, 300f);
            Assert.AreEqual(-1f, m.DefenceEndedAt, 1e-4, "one fighter: no push window");
            Assert.AreEqual(1, m.Defences, "still counted as a defence");
            // a real attack counts by its peak, even after it thinned out
            m.SetThreat(true, 400f, ThreatLogic.RealSupply + 2);
            m.SetThreat(true, 405f, 1);
            m.SetThreat(false, 410f);
            Assert.AreEqual(410f, m.DefenceEndedAt, 1e-4);
            // the peak starts again with each defence: a later small scare doesn't reopen the window
            m.SetThreat(true, 500f, 1);
            m.SetThreat(false, 505f);
            Assert.AreEqual(410f, m.DefenceEndedAt, 1e-4);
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

        // Launch(locked, ready, cooldownOver, moveOut, push, needLook)

        [Test]
        public void APushAfterARealDefenceSkipsTheCooldownEvenWhenAlreadyReady()
        {
            // CodeRabbit 4755209566: push was only checked when not ready, so a ready army waited out the cooldown
            Assert.AreEqual(LaunchKind.Push, MoveOutLogic.Launch(false, false, false, false, true, false));
            Assert.AreEqual(LaunchKind.Push, MoveOutLogic.Launch(false, true, false, false, true, false), "ready, cooldown running, push window open");
            Assert.AreEqual(LaunchKind.None, MoveOutLogic.Launch(false, true, false, false, false, false), "ready but the cooldown runs");
            Assert.AreEqual(LaunchKind.Attack, MoveOutLogic.Launch(false, true, true, true, true, false), "an ordinary attack when allowed anyway");
            Assert.AreEqual(LaunchKind.MoveOut, MoveOutLogic.Launch(false, false, false, true, false, false));
            Assert.AreEqual(LaunchKind.None, MoveOutLogic.Launch(true, true, true, true, true, false), "locked: first attack time, retreat lock or defending");
        }

        [Test]
        public void EveryKindOfLaunchWaitsForALookOnStaleNews()
        {
            // CodeRabbit 4755209555: moving out skipped the intel check that ordinary attacks make
            Assert.AreEqual(LaunchKind.HoldForLook, MoveOutLogic.Launch(false, false, false, true, false, true), "move-out on old news");
            Assert.AreEqual(LaunchKind.HoldForLook, MoveOutLogic.Launch(false, true, true, false, false, true));
            Assert.AreEqual(LaunchKind.HoldForLook, MoveOutLogic.Launch(false, true, false, false, true, true));
            Assert.AreEqual(LaunchKind.None, MoveOutLogic.Launch(false, false, false, false, false, true), "nothing to launch: no look either");
            Assert.AreEqual(LaunchKind.None, MoveOutLogic.Launch(true, false, false, true, false, true), "locked: no look either");
        }

        [Test]
        public void LaunchesAreLockedBeforeTheFirstAttackDuringARetreatLockAndWhileDefending()
        {
            var m = new ArmyPlanMachine(200f);
            Assert.IsTrue(m.Locked(150f), "before the first attack time");
            Assert.IsFalse(m.Locked(250f));
            m.SetThreat(true, 250f, 8);
            Assert.IsTrue(m.Locked(251f), "defending");
            m.SetThreat(false, 252f);
            Assert.IsTrue(m.TryLaunch(260f, true, 60f));
            Assert.IsTrue(m.Locked(261f), "already attacking");
            m.StartRetreat(270f, 20f);
            m.FinishRetreat(275f, true, 25f);
            Assert.IsTrue(m.Locked(280f), "retreat lock to 290");
            Assert.IsFalse(m.Locked(291f));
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
        public void TheLastBaseIsOverrunWhenBadlyHurtOrFarOutnumbered()
        {
            int real = ThreatLogic.RealSupply;
            Assert.IsTrue(BaseRecovery.Overrun(1, true, 0.5f, 100f, real, 100f), "badly hurt");
            Assert.IsTrue(BaseRecovery.Overrun(1, true, 0.9f, 500f, real, 100f), "far outnumbered");
            Assert.IsFalse(BaseRecovery.Overrun(1, true, 0.9f, 100f, real, 100f), "a fight we can hold");
            Assert.IsFalse(BaseRecovery.Overrun(2, true, 0.3f, 500f, real, 100f), "another base to fall back on");
            Assert.IsFalse(BaseRecovery.Overrun(1, false, 0.3f, 0f, 0, 100f), "no threat");
        }

        [Test]
        public void ALoneFighterIsNoOverrunWhileTheArmyIsAway()
        {
            // PR #4 review: with the army out attacking, home power was 0, so one fighter near any building tripped
            // "overrun", froze production and sent a worker off to build a second main base
            Assert.IsFalse(BaseRecovery.Overrun(1, true, 0.9f, 40f, 1, 0f), "one fighter, nobody home");
            Assert.IsFalse(BaseRecovery.Overrun(1, true, 0.5f, 40f, 1, 0f), "one fighter at a base hurt in an earlier fight");
            Assert.IsTrue(BaseRecovery.Overrun(1, true, 0.9f, 400f, ThreatLogic.RealSupply, 0f), "a real attack with nobody home");
        }

        [Test]
        public void TurretsCountAmongTheDefenders()
        {
            var redoubt = Compact.Building("redoubt"); var scrapjack = Drift.Unit("scrapjack");
            var attack = new ArmyTally();
            for (int i = 0; i < 4; i++) attack.Add(scrapjack, scrapjack.hp);
            var defence = new ArmyTally();
            Assert.IsTrue(BaseRecovery.Overrun(1, true, 0.9f, attack.power, attack.supply, defence.power), "no army, no turrets");
            defence.AddTurret(redoubt, redoubt.hp, 0f); defence.AddTurret(redoubt, redoubt.hp, 0f);
            Assert.IsFalse(BaseRecovery.Overrun(1, true, 0.9f, attack.power, attack.supply, defence.power), "two Redoubts hold four Scrapjacks");
        }

        [Test]
        public void TheAllInTakesIdleUnitsAndUnanchoredOnesLeftOnHold()
        {
            Assert.IsTrue(BaseRecovery.AllInTakes(OrderType.Idle, false));
            Assert.IsTrue(BaseRecovery.AllInTakes(OrderType.Hold, false), "a Hold left over from an anchor or an old save");
            Assert.IsFalse(BaseRecovery.AllInTakes(OrderType.Hold, true), "still anchored: ReleaseAnchors frees it first");
            Assert.IsFalse(BaseRecovery.AllInTakes(OrderType.AttackMove, false), "already on its way");
            Assert.IsFalse(BaseRecovery.AllInTakes(OrderType.Attack, false), "fighting");
        }

        [Test]
        public void KeepsTheRebuildMoneyUntilTheNewFoundationIsDown()
        {
            Assert.IsTrue(BaseRecovery.KeepRebuildFunds(true, 0));
            Assert.IsFalse(BaseRecovery.KeepRebuildFunds(false, 0), "not overrun");
            Assert.IsFalse(BaseRecovery.KeepRebuildFunds(true, 1), "the evacuation's foundation is down: spend again");
            // defenders came back mid-trip, so the base no longer counts as overrun: the trip still needs the HQ's price
            Assert.IsTrue(BaseRecovery.KeepRebuildFunds(false, 0, evacuating: true), "an evacuation trip under way");
            Assert.IsFalse(BaseRecovery.KeepRebuildFunds(false, 1, evacuating: true), "its foundation is down");
            Assert.IsFalse(BaseRecovery.KeepRebuildFunds(false, 0, evacuating: false), "an ordinary expansion: unchanged");
            // while the worker walks, the trip's own saving doesn't hold the ore: under attack production may spend it,
            // so the hoard has to last until the foundation is placed (round 1b re-run: with it lifted, 0 rebuilds)
            Assert.IsTrue(ExpansionPlanner.MaySpend(true, true, 450f, 100f, 400f), "saving gives way under attack");
        }

        [Test]
        public void StartsANewBaseElsewhereOnceTheLastOneIsOverrun()
        {
            // "overrun" is BaseRecovery.Overrun: the only base badly hurt or facing more than twice its defenders
            // (round 1b tuning: waiting for the base to drop below 60% left too few workers alive to get away)
            var hq = Compact.Building("gatehouse");
            Assert.IsTrue(BaseRecovery.EvacuateNow(0, true, 450f, hq, 5));
            Assert.IsFalse(BaseRecovery.EvacuateNow(0, false, 450f, hq, 5), "not overrun");
            Assert.IsFalse(BaseRecovery.EvacuateNow(0, true, 300f, hq, 5), "can't pay");
            Assert.IsFalse(BaseRecovery.EvacuateNow(1, true, 450f, hq, 5), "one going up already");
            Assert.IsFalse(BaseRecovery.EvacuateNow(0, true, 450f, hq, 0), "nobody to build it");
        }

        [Test]
        public void OnlyALostBaseFallsBackToRuledOutSites()
        {
            // PR #4 review: the evacuation used the relaxed pass too, feeding workers to blocked or occupied sites
            int relaxedCalls = 0;
            System.Func<int> relaxed = () => { relaxedCalls++; return 3; };
            Assert.AreEqual(2, BaseRecovery.RebuildSite(2, true, relaxed));
            Assert.AreEqual(0, relaxedCalls, "a good site needs no fallback");
            Assert.AreEqual(3, BaseRecovery.RebuildSite(-1, true, relaxed), "no base left: any site with ore");
            Assert.AreEqual(-1, BaseRecovery.RebuildSite(-1, false, relaxed), "evacuating: never a ruled-out site");
        }

        [Test]
        public void RaisesTheRebuildMoneyByCancellingQueuedUnits()
        {
            var hq = Compact.Building("gatehouse");
            Assert.IsTrue(BaseRecovery.CanRaise(250f, 200f, hq), "250 banked + 200 queued >= 400");
            Assert.IsFalse(BaseRecovery.CanRaise(100f, 200f, hq));
        }

        [Test]
        public void CancelsTheQueueOnlyWhenThereIsSomewhereToRebuild()
        {
            // PR #4 review: units and research were cancelled before anyone checked a site existed
            var hq = Compact.Building("gatehouse");
            Assert.IsTrue(BaseRecovery.ShouldRaiseFunds(3, false, 250f, 200f, hq, true));
            Assert.IsFalse(BaseRecovery.ShouldRaiseFunds(3, false, 250f, 200f, hq, false), "nowhere to build: keep the queue");
            Assert.IsFalse(BaseRecovery.ShouldRaiseFunds(0, false, 250f, 200f, hq, true), "nobody to build it");
            Assert.IsFalse(BaseRecovery.ShouldRaiseFunds(3, true, 250f, 200f, hq, true), "a new base is already underway");
            Assert.IsFalse(BaseRecovery.ShouldRaiseFunds(3, false, 450f, 200f, hq, true), "already paid for");
            Assert.IsFalse(BaseRecovery.ShouldRaiseFunds(3, false, 100f, 200f, hq, true), "cancelling wouldn't cover it");
        }
    }
}

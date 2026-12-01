using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace RTS.Tests
{
    /// <summary>
    /// Rival commanders (ML report phase 2): response curves, compensated utility scores, soft picks, the launch,
    /// unit and target choices each rival makes, and that no rival means the classic AI. Pure rules, plus one scene test.
    /// </summary>
    public class RivalTests
    {
        // ---------- Curves and scores ----------

        [Test]
        public void LinearAndSmoothCurvesRiseFromZeroToOneAndClamp()
        {
            var lin = UtilityCurve.Linear(1f, 3f);
            Assert.AreEqual(0f, lin.Eval(0f), 1e-5f);
            Assert.AreEqual(0f, lin.Eval(1f), 1e-5f);
            Assert.AreEqual(0.5f, lin.Eval(2f), 1e-5f);
            Assert.AreEqual(1f, lin.Eval(3f), 1e-5f);
            Assert.AreEqual(1f, lin.Eval(9f), 1e-5f);
            var smooth = UtilityCurve.Smooth(0f, 1f);
            Assert.AreEqual(0.5f, smooth.Eval(0.5f), 1e-5f);
            Assert.Less(smooth.Eval(0.25f), lin.Eval(1.5f), "eases in");
        }

        [Test]
        public void ALogisticCurveIsAnSWithItsMiddleHalfwayAndAFallingCurveFalls()
        {
            var s = UtilityCurve.Logistic(0f, 2f);
            Assert.AreEqual(0.5f, s.Eval(1f), 1e-4f);
            Assert.Less(s.Eval(0f), 0.05f);
            Assert.Greater(s.Eval(2f), 0.95f);
            float prev = -1f;
            for (float x = -1f; x <= 3f; x += 0.25f) { Assert.GreaterOrEqual(s.Eval(x), prev); prev = s.Eval(x); }
            var falling = UtilityCurve.Linear(1f, 0f);
            Assert.AreEqual(1f, falling.Eval(0f), 1e-5f);
            Assert.AreEqual(0f, falling.Eval(1f), 1e-5f);
        }

        [Test]
        public void ACurveWithNoWidthIsAStep()
        {
            var step = UtilityCurve.Linear(1f, 1f);
            Assert.AreEqual(0f, step.Eval(0.99f));
            Assert.AreEqual(1f, step.Eval(1f));
        }

        [Test]
        public void CombiningCompensatesForTheNumberOfFactorsButAZeroStillVetoes()
        {
            Assert.AreEqual(0f, Utility.Combine(0f, 1f), 1e-6f);
            Assert.AreEqual(1f, Utility.Combine(1f, 1f), 1e-6f);
            float two = Utility.Combine(0.5f, 0.5f);
            Assert.Greater(two, 0.25f, "made up from the raw product");
            Assert.LessOrEqual(two, 0.5f);
            Assert.Greater(Utility.Combine(0.8f, 0.8f, 0.8f), 0.8f * 0.8f * 0.8f);
            Assert.AreEqual(0.7f, Utility.Compensate(0.7f, 1), 1e-6f, "one factor is left alone");
        }

        [Test]
        public void SoftPickAtZeroTemperatureTakesTheBestAndDrawsNothing()
        {
            var scores = new[] { 0.2f, 0.9f, 0.9f, 0.1f };
            var rng = new System.Random(5);
            Assert.AreEqual(1, Utility.SoftPick(scores, 4, 0f, rng), "first of a tie");
            Assert.AreEqual(new System.Random(5).NextDouble(), rng.NextDouble(), "no random number used");
            Assert.AreEqual(0, Utility.SoftPick(scores, 1, 0.5f, rng), "only the first counts");
            Assert.AreEqual(-1, Utility.SoftPick(scores, 0, 0.5f, rng));
        }

        [Test]
        public void SoftPickFavoursTheBestButMixesInTheOthers()
        {
            var scores = new[] { 0.5f, 1f, 0.6f };
            var rng = new System.Random(11);
            var counts = new int[3];
            for (int i = 0; i < 2000; i++) counts[Utility.SoftPick(scores, 3, 0.2f, rng)]++;
            Assert.Greater(counts[1], counts[0]);
            Assert.Greater(counts[1], counts[2]);
            Assert.Greater(counts[0], 0); Assert.Greater(counts[2], 0);
            Assert.Greater(counts[2], counts[0], "a better score is picked more often");
        }

        // ---------- Rivals ----------

        [Test]
        public void ClassicMeansNoRivalAndUnknownRivalsAreRefused()
        {
            Assert.IsNull(Rivals.ById(null));
            Assert.IsNull(Rivals.ById(""));
            Assert.IsNull(Rivals.ById("classic"));
            Assert.AreSame(Rivals.Dane, Rivals.ById("dane"));
            Assert.Throws<System.ArgumentException>(() => Rivals.ById("zerg"));
            foreach (var d in new[] { Difficulty.Easy, Difficulty.Normal, Difficulty.Hard }) Assert.IsNull(AIProfile.For(d).rival);
        }

        [Test]
        public void EveryRivalHasAUniqueIdANameAndAHabitToTellThePlayer()
        {
            var ids = new System.Collections.Generic.HashSet<string>();
            foreach (var r in Rivals.All)
            {
                Assert.IsTrue(ids.Add(r.id), r.id);
                Assert.IsFalse(string.IsNullOrEmpty(r.name));
                Assert.IsFalse(string.IsNullOrEmpty(r.habit));
                Assert.AreNotEqual("classic", r.id);
            }
            Assert.AreEqual(3, Rivals.All.Length);
        }

        [Test]
        public void TheRusherAttacksSoonerAndTheFortressLaterThanTheDifficultyAlone()
        {
            foreach (var d in new[] { Difficulty.Easy, Difficulty.Normal, Difficulty.Hard })
            {
                var basis = AIProfile.For(d);
                var rush = AIProfile.For(d); Rivals.Unsung.Apply(rush);
                var fort = AIProfile.For(d); Rivals.Dane.Apply(fort);
                Assert.AreSame(Rivals.Unsung, rush.rival);
                Assert.Less(rush.firstAttackTime, basis.firstAttackTime, d.ToString());
                Assert.LessOrEqual(rush.firstAttackSupply, basis.firstAttackSupply);
                Assert.Less(rush.retreatRatio, basis.retreatRatio, "rarely retreats");
                Assert.Greater(fort.firstAttackTime, basis.firstAttackTime, d.ToString());
                Assert.Greater(fort.turretsPerBase, basis.turretsPerBase);
                Assert.AreEqual(0f, fort.pushWindow);
                Assert.GreaterOrEqual(fort.maxAttackSupply, fort.firstAttackSupply, "its first attack can still happen");
                Assert.AreEqual(basis.gatherMultiplier, rush.gatherMultiplier, "no rival mines faster");
                Assert.AreEqual(2, rush.maxBases, "the rusher still takes its natural expansion, and no more");
                Assert.AreEqual(basis.gatherMultiplier, fort.gatherMultiplier);
            }
        }

        [Test]
        public void TheRaiderHarassesOnEveryDifficultyWithATimeAndAnInterval()
        {
            foreach (var d in new[] { Difficulty.Easy, Difficulty.Normal, Difficulty.Hard })
            {
                var p = AIProfile.For(d); Rivals.Rhee.Apply(p);
                Assert.IsTrue(p.harass, d.ToString());
                Assert.Greater(p.harassTime, 0f);
                Assert.Greater(p.harassInterval, 0f);
                Assert.LessOrEqual(p.maxBases, 3);
                Assert.Greater(p.retreatRatio, AIProfile.For(d).retreatRatio, "backs off sooner");
            }
        }

        static LaunchScores Scores(RivalDef r, float edge, float size, float idle = 0f, bool big = false, bool canMoveOut = true, bool push = false) =>
            RivalLogic.Score(r, edge, size, idle, big, canMoveOut, push, 0.6f);

        [Test]
        public void OnTheSameOddsTheRusherGoesAndTheFortressWaits()
        {
            var rush = Scores(Rivals.Unsung, 0.9f, 0.7f);
            var fort = Scores(Rivals.Dane, 0.9f, 0.7f);
            Assert.Greater(rush.attack, rush.hold, "a fair fight with most of an army: the rusher goes");
            Assert.Less(fort.attack, fort.hold, "the fortress waits for better odds and a bigger army");
            var fortReady = Scores(Rivals.Dane, 1.5f, 1.25f);
            Assert.Greater(fortReady.attack, fortReady.hold, "and goes once it has them");
        }

        [Test]
        public void ABigArmyMovesOutWhateverTheOddsAndASmallOneNeverMovesOut()
        {
            foreach (var r in Rivals.All)
            {
                Assert.GreaterOrEqual(Scores(r, 0.1f, 0.2f, big: true).moveOut, 0.95f, r.id);
                Assert.AreEqual(0f, Scores(r, 2f, 2f, idle: 5f, canMoveOut: false).moveOut, r.id);
                Assert.AreEqual(0f, Scores(r, 2f, 2f).push, "no push outside the window");
            }
            Assert.Greater(Scores(Rivals.Unsung, 0.6f, 0.3f, idle: 1f).moveOut, Scores(Rivals.Unsung, 0.6f, 0.3f, idle: 0f).moveOut, "boredom builds");
        }

        [Test]
        public void JitterMovesScoresByAtMostTheRivalsJitter()
        {
            var r = Rivals.Rhee;
            var calm = RivalLogic.Score(r, 1f, 0.8f, 0.5f, false, true, true, 0.6f);
            var hi = RivalLogic.Score(r, 1f, 0.8f, 0.5f, false, true, true, 0.6f, 1f, 1f, 1f);
            var lo = RivalLogic.Score(r, 1f, 0.8f, 0.5f, false, true, true, 0.6f, -1f, -1f, -1f);
            Assert.LessOrEqual(hi.attack - calm.attack, r.jitter + 1e-5f);
            Assert.LessOrEqual(calm.attack - lo.attack, r.jitter + 1e-5f);
            Assert.Greater(hi.moveOut, lo.moveOut);
            Assert.Greater(hi.push, lo.push);
        }

        [Test]
        public void TheDecisionKeepsTheClassicLocksCooldownAndLookFirstRule()
        {
            var s = new LaunchScores { attack = 0.9f, moveOut = 0.2f, push = 0f, hold = 0.5f };
            Assert.AreEqual(LaunchKind.None, RivalLogic.Decide(s, true, true, false, false), "locked");
            Assert.AreEqual(LaunchKind.Attack, RivalLogic.Decide(s, false, true, false, false));
            Assert.AreEqual(LaunchKind.None, RivalLogic.Decide(s, false, false, false, false), "cooldown not over, nothing else beats the bar");
            Assert.AreEqual(LaunchKind.HoldForLook, RivalLogic.Decide(s, false, true, false, true), "old news: look first");
            var bored = new LaunchScores { attack = 0.9f, moveOut = 0.7f, hold = 0.5f };
            Assert.AreEqual(LaunchKind.MoveOut, RivalLogic.Decide(bored, false, false, false, false), "a move-out skips the cooldown");
            var pushing = new LaunchScores { attack = 0.6f, moveOut = 0.1f, push = 0.8f, hold = 0.5f };
            Assert.AreEqual(LaunchKind.Push, RivalLogic.Decide(pushing, false, true, false, false));
            var weak = new LaunchScores { attack = 0.1f, hold = 0.5f };
            Assert.AreEqual(LaunchKind.Attack, RivalLogic.Decide(weak, false, true, true, false), "maxed out: always attack");
            Assert.AreEqual(LaunchKind.None, RivalLogic.Decide(weak, false, false, true, false), "...once the cooldown is over");
        }

        [Test]
        public void EachRivalLeansTowardItsOwnUnitsWhenCountersAreEven()
        {
            float Light(RivalDef r) => RivalLogic.UnitScore(r, UnitRole.Light, 1f);
            float Raider(RivalDef r) => RivalLogic.UnitScore(r, UnitRole.Raider, 1f);
            float Heavy(RivalDef r) => RivalLogic.UnitScore(r, UnitRole.Heavy, 1f);
            Assert.Greater(Heavy(Rivals.Dane), Light(Rivals.Dane));
            Assert.Greater(Raider(Rivals.Rhee), Light(Rivals.Rhee));
            Assert.Greater(Raider(Rivals.Rhee), Heavy(Rivals.Rhee));
            Assert.Greater(Light(Rivals.Unsung), Heavy(Rivals.Unsung));
            Assert.AreEqual(0f, RivalLogic.UnitScore(Rivals.Dane, UnitRole.Heavy, 0f), "a useless unit scores nothing");
            Assert.Greater(RivalLogic.UnitScore(Rivals.Dane, UnitRole.Light, 1f), RivalLogic.UnitScore(Rivals.Dane, UnitRole.Light, 0.5f), "counters still count");
        }

        [Test]
        public void TheRaiderGoesForOutlyingBasesAndEveryoneAvoidsGuardedTargets()
        {
            float main = RivalLogic.TargetScore(Rivals.Rhee, true, false, false, 40f, 0f, 100f, false);
            float outlying = RivalLogic.TargetScore(Rivals.Rhee, true, true, false, 40f, 0f, 100f, false);
            Assert.Greater(outlying, main);
            Assert.AreEqual(RivalLogic.TargetScore(Rivals.Dane, true, false, false, 40f, 0f, 100f, false),
                            RivalLogic.TargetScore(Rivals.Dane, true, true, false, 40f, 0f, 100f, false), 1e-5f, "the fortress has no economy bias");
            foreach (var r in Rivals.All)
            {
                float open = RivalLogic.TargetScore(r, false, false, false, 30f, 0f, 100f, false);
                float guarded = RivalLogic.TargetScore(r, false, false, false, 30f, 150f, 100f, false);
                Assert.Greater(open, guarded, r.id);
                Assert.Greater(RivalLogic.TargetScore(r, false, false, false, 10f, 0f, 100f, false), open, "nearer is better");
                Assert.Greater(RivalLogic.TargetScore(r, false, false, false, 30f, 0f, 100f, true), open, "the current target is sticky");
                Assert.Greater(open, RivalLogic.TargetScore(r, false, false, true, 30f, 0f, 100f, false), "turrets come last");
            }
            Assert.Greater(RivalLogic.TargetScore(Rivals.Unsung, false, false, false, 30f, 150f, 100f, false),
                           RivalLogic.TargetScore(Rivals.Rhee, false, false, false, 30f, 150f, 100f, false), "the rusher minds defences least");
        }

        [Test]
        public void RivalsKnowTheirFactionsTricksAndHaveDialsAndSignatureUnits()
        {
            foreach (var r in Rivals.All)
            {
                var p = AIProfile.For(Difficulty.Normal); r.Apply(p);
                Assert.IsTrue(p.gateOffense && p.fieldFighting && p.salvageTrades, r.id);
                Assert.AreEqual(r.greed, p.greed); Assert.AreEqual(r.grudge, p.grudge); Assert.AreEqual(r.moodSwing, p.moodSwing);
                Assert.IsNotEmpty(r.signatureUnits, r.id);
                foreach (var id in r.signatureUnits)
                {
                    bool found = false;
                    foreach (var f in Factions.All) if (f.units.ContainsKey(id)) found = true;
                    Assert.IsTrue(found, r.id + " signature unit " + id + " exists");
                }
            }
            Assert.Greater(Rivals.Rhee.greed, Rivals.Unsung.greed, "the raider is the greedy one");
            Assert.Greater(Rivals.Dane.patience, Rivals.Unsung.patience);
            Assert.Greater(Rivals.Unsung.aggression, Rivals.Dane.aggression);
        }

        [Test]
        public void ASignatureUnitScoresHigherThanTheSameRoleWithout()
        {
            var r = Rivals.Dane;
            Assert.Greater(RivalLogic.UnitScore(r, UnitRole.Heavy, 1f, "gantry"), RivalLogic.UnitScore(r, UnitRole.Heavy, 1f, "someone_else"));
            Assert.AreEqual(RivalLogic.UnitScore(r, UnitRole.Heavy, 1f), RivalLogic.UnitScore(r, UnitRole.Heavy, 1f, "someone_else"), 1e-6f);
        }

        [Test]
        public void TargetValuesComeFromTheRival()
        {
            Assert.Greater(RivalLogic.TargetScore(Rivals.Dane, false, false, true, 30f, 0f, 100f, false),
                           RivalLogic.TargetScore(Rivals.Rhee, false, false, true, 30f, 0f, 100f, false), "the fortress values turrets more than the raider");
        }

        // ---------- In a world ----------

        [TearDown]
        public void CleanUp()
        {
            if (World.I != null) Object.DestroyImmediate(World.I.gameObject);
            LogAssert.ignoreFailingMessages = false;
        }

        [Test]
        public void ARivalControllerThinksAndReportsItsRival()
        {
            LogAssert.ignoreFailingMessages = true;
            if (World.I != null) Object.DestroyImmediate(World.I.gameObject);
            var w = World.Create(80, 80);
            var me = w.AddPlayer("AI", Factions.Compact, Color.yellow, false);
            var foe = w.AddPlayer("Foe", Factions.Drift, Color.blue, false);
            w.elapsed = 400f;
            var home = new Vector2Int(8, 8);
            w.expansionSites.Add(home);
            w.expansionSites.Add(new Vector2Int(64, 64));
            var c = Factions.Compact;
            w.SpawnBuilding(c.Building(c.hq), me, home, true);
            w.SpawnBuilding(c.Building(c.barracks), me, new Vector2Int(16, 8), true);
            ResourceNode.Create(ResourceType.Ore, home + new Vector2Int(6, 0), 1000);
            for (int i = 0; i < 4; i++) w.SpawnUnit(c.WorkerDef, me, new Vector3(5f + i, 0, 15f)).Stop();
            for (int i = 0; i < 6; i++) w.SpawnUnit(c.Unit("picket"), me, new Vector3(20f + i, 0, 20f)).Stop();
            me.ore = 2000; me.flux = 500;
            var p = AIProfile.For(Difficulty.Normal);
            Rivals.Rhee.Apply(p);
            var ai = new AIController(w, me, foe, p, 3);
            for (int i = 0; i < 6; i++) { w.RefreshVisionNow(); w.RecountSupply(); ai.Tick(3f); }
            StringAssert.Contains("rival=rhee", ai.stats.ToString());
            Assert.AreNotEqual("opening", ai.stats.plan, "it thought");
            Assert.AreEqual("classic", new AIStats().rival);
            Assert.AreEqual(-1f, new AIStats().firstAttackAt);
        }
    }
}

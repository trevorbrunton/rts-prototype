using NUnit.Framework;

namespace RTS.Tests
{
    /// <summary>H2: the strategy layer's filters, scores, presets, anti-dither rules and confidence.</summary>
    public class StrategyLayerTests
    {
        static StrategyInputs Calm() => new StrategyInputs
        {
            edge = 1f, winChance = -1f, armyFill = 0.5f, idle = 0f, armySupply = 12, minArmySupply = 10,
            attackOpen = true, saturation = 0.6f, bank = 0.3f, canExpand = true, canResearch = true, canRaid = false, raidLock = "doesn't raid",
        };

        static float[] Scores(StrategyInputs s, StrategyPreset p, string[] why = null)
        {
            var scores = new float[StrategyLayer.Count];
            StrategyLayer.Score(s, p, scores, why ?? new string[StrategyLayer.Count]);
            return scores;
        }

        [Test]
        public void ImpossibleStancesScoreZeroWithAReason()
        {
            var s = Calm();
            s.attackOpen = false; s.attackLock = "first attack at 5:00";
            s.canExpand = false; s.expandLock = "at the base cap";
            var why = new string[StrategyLayer.Count];
            var sc = Scores(s, StrategyPreset.Classic, why);
            Assert.AreEqual(0f, sc[(int)Stance.Attack]);
            Assert.AreEqual("first attack at 5:00", why[(int)Stance.Attack]);
            Assert.AreEqual(0f, sc[(int)Stance.Expand]);
            Assert.AreEqual("at the base cap", why[(int)Stance.Expand]);
            Assert.AreEqual(0f, sc[(int)Stance.Raid]);
            Assert.AreEqual(0f, sc[(int)Stance.Defend], "no threat");
            Assert.Greater(sc[(int)Stance.BuildUp], 0f, "building up is always open");
        }

        [Test]
        public void TooSmallAnArmyNeverAttacks()
        {
            var s = Calm(); s.edge = 3f; s.armySupply = 6;
            Assert.AreEqual(0f, Scores(s, StrategyPreset.Classic)[(int)Stance.Attack]);
        }

        [Test]
        public void AStrongFullArmyWantsToAttackAndAWeakOneToBuildUp()
        {
            var s = Calm(); s.edge = 2f; s.armyFill = 1.2f;
            var strong = Scores(s, StrategyPreset.Classic);
            Assert.Greater(strong[(int)Stance.Attack], strong[(int)Stance.BuildUp]);
            Assert.Greater(strong[(int)Stance.Attack], 0.75f);
            s.edge = 0.5f;
            var weak = Scores(s, StrategyPreset.Classic);
            Assert.Greater(weak[(int)Stance.BuildUp], weak[(int)Stance.Attack]);
        }

        [Test]
        public void TheFightPredictorsOddsReplaceTheEdgeWhenGiven()
        {
            var s = Calm(); s.edge = 2f; s.armyFill = 1f; s.winChance = 0.3f;
            Assert.AreEqual(0f, Scores(s, StrategyPreset.Classic)[(int)Stance.Attack], 0.001f, "30% odds: no attack whatever the ratio says");
        }

        [Test]
        public void ASaturatedSafeEconomyWantsToExpand()
        {
            var s = Calm(); s.saturation = 1f; s.edge = 1.2f; s.armyFill = 0.2f;
            var sc = Scores(s, StrategyPreset.Classic);
            Assert.Greater(sc[(int)Stance.Expand], sc[(int)Stance.Attack]);
            Assert.Greater(sc[(int)Stance.Expand], sc[(int)Stance.BuildUp]);
        }

        [Test]
        public void DefendingWinsWhenAttackedAtHome()
        {
            var s = Calm(); s.threat = true; s.threatShare = 0.2f; s.saturation = 1f; s.edge = 2f; s.armyFill = 1.5f;
            var sc = Scores(s, StrategyPreset.Classic);
            for (int i = 0; i < StrategyLayer.Count; i++)
                if (i != (int)Stance.Defend) Assert.Greater(sc[(int)Stance.Defend], sc[i], ((Stance)i).ToString());
        }

        [Test]
        public void DefendingWinsUnderEveryPreset()
        {
            var s = Calm(); s.threat = true; s.threatShare = 0f; s.edge = 0.3f; s.bank = 2f;
            foreach (var id in new[] { "classic", "unsung", "dane", "rhee" })
            {
                var sc = Scores(s, StrategyPreset.For(id));
                for (int i = 0; i < StrategyLayer.Count; i++)
                    if (i != (int)Stance.Defend) Assert.Greater(sc[(int)Stance.Defend], sc[i], id + " " + (Stance)i);
            }
        }

        [Test]
        public void AMaxedArmyGoesWhateverTheOdds()
        {
            var s = Calm(); s.edge = 0.5f; s.armyFill = 1.5f;
            var sc = Scores(s, StrategyPreset.Classic);
            Assert.Greater(sc[(int)Stance.BuildUp], sc[(int)Stance.Attack], "outmatched: build up");
            s.mustMoveOut = true;
            sc = Scores(s, StrategyPreset.Classic);
            Assert.Greater(sc[(int)Stance.Attack], sc[(int)Stance.BuildUp], "maxed out: go anyway");
        }

        [Test]
        public void ABoredArmyAtEvenOddsGoesOnlyWhenTheProfileSaysSo()
        {
            // even odds: the attack's odds term is low, so build up wins and the army sits (the Normal idle rise, 12 Dec)
            var s = Calm(); s.winChance = 0.5f; s.armyFill = 1f; s.idle = 1.2f; s.edge = 0.8f;
            var sc = Scores(s, StrategyPreset.Classic);
            Assert.Greater(sc[(int)Stance.BuildUp], sc[(int)Stance.Attack], "boredom alone doesn't move an even army");
            s.boredOut = true;
            var why = new string[StrategyLayer.Count];
            sc = Scores(s, StrategyPreset.Classic, why);
            Assert.Greater(sc[(int)Stance.Attack], sc[(int)Stance.BuildUp], "boredMoveOut: idled too long, go");
            StringAssert.Contains("idled", why[(int)Stance.Attack]);
        }

        [Test]
        public void BoredMoveOutIsOffByDefault()
        {
            foreach (var d in new[] { Difficulty.Easy, Difficulty.Normal, Difficulty.Hard })
                Assert.IsFalse(AIProfile.For(d).boredMoveOut, d.ToString());
        }

        [Test]
        public void PresetsTiltTheSameSituation()
        {
            var s = Calm(); s.edge = 1.1f; s.armyFill = 0.8f; s.saturation = 0.9f;
            var unsung = Scores(s, StrategyPreset.For("unsung"));
            var dane = Scores(s, StrategyPreset.For("dane"));
            Assert.Greater(unsung[(int)Stance.Attack], dane[(int)Stance.Attack]);
            Assert.Greater(dane[(int)Stance.Tech], unsung[(int)Stance.Tech]);
            Assert.AreSame(StrategyPreset.Classic, StrategyPreset.For("classic"));
            Assert.AreSame(StrategyPreset.Classic, StrategyPreset.For(null));
        }

        [Test]
        public void ConfidenceFollowsTopScoreAndGap()
        {
            Assert.AreEqual("high", StrategyLayer.Confidence(0.8f, 0.6f));
            Assert.AreEqual("medium", StrategyLayer.Confidence(0.8f, 0.75f), "too close to the second");
            Assert.AreEqual("medium", StrategyLayer.Confidence(0.6f, 0.1f));
            Assert.AreEqual("low", StrategyLayer.Confidence(0.45f, 0f));
        }

        static float[] With(Stance s, float score, float rest = 0.3f)
        {
            var a = new float[StrategyLayer.Count];
            for (int i = 0; i < a.Length; i++) a[i] = rest;
            a[(int)s] = score;
            return a;
        }

        [Test]
        public void KeeperNeedsAClearMarginAndHoldsForTheCommitment()
        {
            var k = new StanceKeeper { switchMargin = 0.1f, commitSeconds = 15f };
            var a = With(Stance.Attack, 0.8f); a[(int)Stance.BuildUp] = 0.5f;
            Assert.IsFalse(k.Choose(a, 5f), "inside the first commitment window");
            Assert.IsTrue(k.Choose(a, 20f));
            Assert.AreEqual(Stance.Attack, k.Current);
            var b = With(Stance.Expand, 0.85f); b[(int)Stance.Attack] = 0.8f;
            Assert.IsFalse(k.Choose(b, 40f), "0.85 doesn't beat the held 0.8 by the margin");
            b[(int)Stance.Expand] = 0.95f;
            Assert.IsFalse(k.Choose(b, 30f), "clearly better, but the attack stance was taken 10 s ago");
            Assert.IsTrue(k.Choose(b, 36f));
            Assert.AreEqual(Stance.Expand, k.Current);
            Assert.AreEqual(2, k.Switches);
        }

        [Test]
        public void KeeperLeavesAStanceThatIsNoLongerPossibleAndNeverDelaysDefence()
        {
            var k = new StanceKeeper();
            Assert.IsTrue(k.Choose(With(Stance.Attack, 0.9f), 100f));
            var gone = With(Stance.Expand, 0.35f); gone[(int)Stance.Attack] = 0f;
            Assert.IsTrue(k.Choose(gone, 101f), "the attack went out: its stance scores 0, so it is left at once");
            Assert.AreEqual(Stance.Expand, k.Current);
            var def = With(Stance.Defend, 0.4f); def[(int)Stance.Expand] = 0.35f;
            Assert.IsTrue(k.Choose(def, 102f), "defending skips the margin and the commitment");
            Assert.AreEqual(Stance.Defend, k.Current);
        }

        [Test]
        public void AProfileWithNoStanceTiltKeepsThePresetAsIs()
        {
            var normal = AIProfile.For(Difficulty.Normal);
            Assert.AreSame(StrategyPreset.Classic, StrategyPreset.Classic.Tilted(normal), "default tilts are 1: nothing changes");
            Assert.AreSame(StrategyPreset.For("dane"), StrategyPreset.For("dane").Tilted(normal));
        }

        [Test]
        public void AStanceTiltMultipliesThePresetsWeight()
        {
            var p = AIProfile.For(Difficulty.Normal);
            p.stanceAttack = 1.3f; p.stanceTech = 0.7f;
            var dane = StrategyPreset.For("dane");
            var t = dane.Tilted(p);
            Assert.AreNotSame(dane, t);
            Assert.AreEqual(dane.attack * 1.3f, t.attack, 1e-5f);
            Assert.AreEqual(dane.tech * 0.7f, t.tech, 1e-5f);
            Assert.AreEqual(dane.buildUp, t.buildUp, 1e-5f);
            Assert.AreEqual(dane.defend, t.defend, 1e-5f, "defending is never tilted");
            Assert.AreEqual(0.8f, dane.attack, 1e-5f, "the shared preset is unchanged");
            var s = Calm(); s.edge = 1.1f; s.armyFill = 0.8f;
            Assert.AreEqual(Scores(s, dane)[(int)Stance.Attack] * 1.3f, Scores(s, t)[(int)Stance.Attack], 1e-4f);
        }

        [Test]
        public void StanceTiltsAreInTheTuningCatalogue()
        {
            var cat = TuningOverrides.Catalog();
            foreach (var f in new[] { "stanceBuildUp", "stanceAttack", "stanceExpand", "stanceTech", "stanceRaid" })
                CollectionAssert.Contains(cat, "ai.normal." + f + "=1.0  # float");
            Assert.IsFalse(cat.Exists(l => l.StartsWith("ai.normal.stanceDefend")), "defending must win when attacked: not tunable");
        }
    }
}

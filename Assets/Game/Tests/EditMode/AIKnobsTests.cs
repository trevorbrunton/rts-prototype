using NUnit.Framework;

namespace RTS.Tests
{
    /// <summary>
    /// The extra AI knobs (docs/ai/rivals.md): each rule leaves the classic AI alone at its default, and does what its
    /// name says when set. Pure rules, no scene.
    /// </summary>
    public class AIKnobsTests
    {
        static readonly Difficulty[] All = { Difficulty.Easy, Difficulty.Normal, Difficulty.Hard };

        [Test]
        public void EveryNewKnobDefaultsToTodaysBehaviour()
        {
            foreach (var d in All)
            {
                var p = AIProfile.For(d);
                Assert.AreEqual(0f, p.greed); Assert.AreEqual(0f, p.grudge); Assert.AreEqual(0f, p.moodSwing);
                Assert.AreEqual(0f, p.reactionDelay); Assert.AreEqual(0f, p.mistakeRate); Assert.AreEqual(0f, p.adaptDelay);
                Assert.AreEqual(4, p.raidSize, "the old fixed raid size"); Assert.AreEqual(3, p.raidMin);
                Assert.AreEqual(0f, p.flankShare); Assert.AreEqual(0f, p.homeGuardShare); Assert.AreEqual(0f, p.mapControl);
                Assert.IsFalse(p.armorFirst);
                Assert.IsFalse(p.gateOffense); Assert.IsFalse(p.fieldFighting); Assert.IsFalse(p.salvageTrades);
            }
        }

        [Test]
        public void EachRuleIsTheIdentityAtItsDefault()
        {
            Assert.AreEqual(9f, AIKnobs.RallyDistance(0f, 100f), "the rally point stays 9 out");
            Assert.AreEqual(0.7f, AIKnobs.RetreatRatio(0.7f, false, 0.1f));
            Assert.AreEqual(50f, AIKnobs.FieldPower(50f, false, true, 0.25f));
            Assert.AreEqual(1f, AIKnobs.GrudgeFactor(0f, 0f, 1f));
            Assert.AreEqual(0f, AIKnobs.MoodHoldDrop(-1f, 0f));
            Assert.AreEqual(0, AIKnobs.ShareOf(20, 0f));
            Assert.IsTrue(AIKnobs.Responds(true, 100f, 100f, 0f), "no delay: answers at once");
            Assert.IsFalse(AIKnobs.Responds(false, 0f, 100f, 0f));
            var p = AIProfile.For(Difficulty.Normal); var q = AIProfile.For(Difficulty.Normal);
            AIKnobs.ApplyGreed(q, 0f);
            Assert.AreEqual(p.expandAfter, q.expandAfter); Assert.AreEqual(p.maxBases, q.maxBases); Assert.AreEqual(p.maxWorkers, q.maxWorkers);
        }

        [Test]
        public void GreedExpandsSoonerAndWiderAndCautionTheReverse()
        {
            var basis = AIProfile.For(Difficulty.Normal);
            var greedy = AIProfile.For(Difficulty.Normal); AIKnobs.ApplyGreed(greedy, 1f);
            var careful = AIProfile.For(Difficulty.Normal); AIKnobs.ApplyGreed(careful, -1f);
            Assert.Less(greedy.expandAfter, basis.expandAfter);
            Assert.AreEqual(basis.maxBases + 1, greedy.maxBases);
            Assert.Greater(greedy.maxWorkers, basis.maxWorkers);
            Assert.Greater(careful.expandAfter, basis.expandAfter);
            Assert.AreEqual(basis.maxBases - 1, careful.maxBases);
            var easy = AIProfile.For(Difficulty.Easy); easy.maxBases = 1; AIKnobs.ApplyGreed(easy, -1f);
            Assert.AreEqual(1, easy.maxBases, "never below one base");
            Assert.AreEqual(1f, greedy.greed); Assert.AreEqual(-1f, careful.greed);
        }

        [Test]
        public void MoodReadsArmiesAndBasesAndOnlyAnExtremeMoodLowersTheBar()
        {
            Assert.AreEqual(0f, AIKnobs.Mood(20, 20, 2, 2), 1e-6f);
            Assert.Less(AIKnobs.Mood(5, 40, 1, 3), -0.5f);
            Assert.Greater(AIKnobs.Mood(40, 5, 3, 1), 0.5f);
            Assert.AreEqual("desperate", AIKnobs.MoodName(-0.8f));
            Assert.AreEqual("cocky", AIKnobs.MoodName(0.8f));
            Assert.AreEqual("steady", AIKnobs.MoodName(0.2f));
            Assert.AreEqual(0f, AIKnobs.MoodHoldDrop(0.4f, 1f), "steady: no change");
            Assert.AreEqual(0.2f, AIKnobs.MoodHoldDrop(-1f, 1f), 1e-5f);
            Assert.AreEqual(0.12f, AIKnobs.MoodHoldDrop(1f, 1f), 1e-5f);
            Assert.Greater(AIKnobs.MoodHoldDrop(-1f, 1f), AIKnobs.MoodHoldDrop(1f, 1f), "despair moves it more than confidence");
        }

        [Test]
        public void AReactionDelayHoldsTheResponseForThatLong()
        {
            Assert.IsFalse(AIKnobs.Responds(true, 100f, 101f, 3f));
            Assert.IsTrue(AIKnobs.Responds(true, 100f, 103f, 3f));
            Assert.IsFalse(AIKnobs.Responds(false, 100f, 200f, 3f));
        }

        [Test]
        public void SharesRoundDownAndNeverPassHalf()
        {
            Assert.AreEqual(2, AIKnobs.ShareOf(10, 0.25f));
            Assert.AreEqual(5, AIKnobs.ShareOf(10, 0.9f), "capped at half");
            Assert.AreEqual(0, AIKnobs.ShareOf(3, 0.2f));
            Assert.AreEqual(0, AIKnobs.ShareOf(0, 0.5f));
        }

        [Test]
        public void MapControlMovesTheRallyTowardTheCentre()
        {
            Assert.AreEqual(9f + 0.5f * (40f - 9f), AIKnobs.RallyDistance(0.5f, 80f), 1e-4f);
            Assert.AreEqual(40f, AIKnobs.RallyDistance(1f, 80f), 1e-4f, "halfway to the centre at most");
            Assert.AreEqual(9f, AIKnobs.RallyDistance(1f, 10f), "a small map keeps the old distance");
        }

        [Test]
        public void FactionKnowHowChangesTheOddsOnlyWhereItApplies()
        {
            Assert.AreEqual(0.63f, AIKnobs.RetreatRatio(0.7f, true, 0.1f), 1e-5f, "Drift salvage 10%: stays a little longer");
            Assert.AreEqual(0.7f, AIKnobs.RetreatRatio(0.7f, true, 0f), 1e-5f, "no salvage, no change");
            Assert.AreEqual(100f * UnityEngine.Mathf.Sqrt(1.25f), AIKnobs.FieldPower(100f, true, true, 0.25f), 1e-3f);
            Assert.AreEqual(100f, AIKnobs.FieldPower(100f, true, false, 0.25f), "outside the field");
            Assert.AreEqual(100f, AIKnobs.FieldPower(100f, true, true, 0f), "a faction without fields");
        }

        [Test]
        public void AGrudgeFadesWithTimeAndDistance()
        {
            Assert.AreEqual(2f, AIKnobs.GrudgeFactor(1f, 0f, 0f), 1e-5f);
            Assert.Less(AIKnobs.GrudgeFactor(1f, 0f, 90f), 2f);
            Assert.Less(AIKnobs.GrudgeFactor(1f, 6f, 0f), 2f);
            Assert.AreEqual(1f, AIKnobs.GrudgeFactor(1f, 0f, AIKnobs.GrudgeMemory + 1f), "forgotten");
            Assert.AreEqual(1f, AIKnobs.GrudgeFactor(1f, 13f, 0f), "somewhere else");
            Assert.AreEqual(1f, AIKnobs.GrudgeFactor(1f, 0f, -5f), "no hurt yet (time not set)");
        }

        [Test]
        public void ArmourFirstSwapsTheResearchOrder()
        {
            Assert.AreEqual(UpgradeType.Armor, ResearchPlanner.Next(0, 0, false, false, 2, true));
            Assert.AreEqual(UpgradeType.Weapons, ResearchPlanner.Next(0, 1, false, false, 2, true));
            Assert.AreEqual(UpgradeType.Armor, ResearchPlanner.Next(1, 1, false, false, 2, true));
            Assert.AreEqual(UpgradeType.Weapons, ResearchPlanner.Next(0, 0, false, true, 2, true), "armour busy: weapons");
            Assert.IsNull(ResearchPlanner.Next(2, 2, false, false, 2, true));
            Assert.AreEqual(UpgradeType.Weapons, ResearchPlanner.Next(0, 0, false, false, 2, false), "off: weapons first, as before");
        }

        [Test]
        public void ACopiedTallyMatchesItsSource()
        {
            var a = new ArmyTally();
            a.Add(Factions.Compact.Unit("gantry"), 200f);
            a.Add(Factions.Compact.Unit("picket"), 50f);
            var b = new ArmyTally();
            b.CopyFrom(a);
            Assert.AreEqual(a.power, b.power); Assert.AreEqual(a.supply, b.supply); Assert.AreEqual(a.count, b.count);
            Assert.AreEqual(a.ArmoredShare, b.ArmoredShare); Assert.AreEqual(a.LightArmor, b.LightArmor); Assert.AreEqual(a.ArmoredArmor, b.ArmoredArmor);
        }
    }
}

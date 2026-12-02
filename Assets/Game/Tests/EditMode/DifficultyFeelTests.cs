using NUnit.Framework;

namespace RTS.Tests
{
    /// <summary>ML phase 4: the difficulty feel and the skill estimate. Pure rules, no scene.</summary>
    public class DifficultyFeelTests
    {
        [Test]
        public void EasyIsSlowerAndMoreForgetfulThanNormalAndNormalThanHard()
        {
            var e = DifficultyFeel.For(Difficulty.Easy); var n = DifficultyFeel.For(Difficulty.Normal); var h = DifficultyFeel.For(Difficulty.Hard);
            Assert.Greater(e.reactionDelay, n.reactionDelay); Assert.Greater(n.reactionDelay, h.reactionDelay);
            Assert.Greater(e.mistakeRate, n.mistakeRate); Assert.Greater(n.mistakeRate, h.mistakeRate);
            Assert.Greater(e.adaptDelay, n.adaptDelay); Assert.Greater(n.adaptDelay, h.adaptDelay);
            Assert.GreaterOrEqual(e.scoutDelay, n.scoutDelay); Assert.GreaterOrEqual(n.scoutDelay, h.scoutDelay);
        }

        [Test]
        public void ApplyingAFeelSetsTheKnobsAndDelaysTheFirstScout()
        {
            foreach (var d in new[] { Difficulty.Easy, Difficulty.Normal, Difficulty.Hard })
            {
                var basis = AIProfile.For(d);
                var p = AIProfile.For(d);
                var f = DifficultyFeel.For(d);
                f.Apply(p);
                Assert.AreEqual(f.reactionDelay, p.reactionDelay);
                Assert.AreEqual(f.mistakeRate, p.mistakeRate);
                Assert.AreEqual(f.adaptDelay, p.adaptDelay);
                Assert.AreEqual(basis.scoutTime + f.scoutDelay, p.scoutTime, 1e-4f);
                Assert.AreEqual(basis.gatherMultiplier, p.gatherMultiplier, "no resource cheats either way");
            }
        }

        [Test]
        public void TheClassicDifficultiesHaveNoFeelUntilOneIsApplied()
        {
            foreach (var d in new[] { Difficulty.Easy, Difficulty.Normal, Difficulty.Hard })
            {
                var p = AIProfile.For(d);
                Assert.AreEqual(0f, p.reactionDelay); Assert.AreEqual(0f, p.mistakeRate); Assert.AreEqual(0f, p.adaptDelay);
            }
        }

        [Test]
        public void WinChanceFollowsTheRatingGap()
        {
            Assert.AreEqual(0.5f, SkillEstimate.WinChance(1000f, Difficulty.Normal), 1e-4f);
            Assert.Greater(SkillEstimate.WinChance(1000f, Difficulty.Easy), 0.5f);
            Assert.Less(SkillEstimate.WinChance(1000f, Difficulty.Hard), 0.5f);
            Assert.AreEqual(1f / 11f, SkillEstimate.WinChance(800f, Difficulty.Hard), 1e-4f, "400 points behind: 1 in 11");
        }

        [Test]
        public void WinsRaiseTheRatingAndLossesLowerItFasterAtFirst()
        {
            float won = SkillEstimate.Update(1000f, Difficulty.Normal, true, 0);
            float lost = SkillEstimate.Update(1000f, Difficulty.Normal, false, 0);
            Assert.AreEqual(1032f, won, 1e-3f, "64 x (1 - 0.5)");
            Assert.AreEqual(968f, lost, 1e-3f);
            Assert.AreEqual(1016f, SkillEstimate.Update(1000f, Difficulty.Normal, true, 5), 1e-3f, "after 5 missions: 32");
            Assert.Less(SkillEstimate.Update(1000f, Difficulty.Easy, true, 9) - 1000f, SkillEstimate.Update(1000f, Difficulty.Hard, true, 9) - 1000f,
                "beating Hard counts for more than beating Easy");
        }

        [Test]
        public void TheSuggestionClimbsWithTheRating()
        {
            Assert.AreEqual(Difficulty.Easy, SkillEstimate.Suggest(800f));
            Assert.AreEqual(Difficulty.Normal, SkillEstimate.Suggest(1080f));
            Assert.AreEqual(Difficulty.Hard, SkillEstimate.Suggest(1300f));
            var last = Difficulty.Easy;
            for (float r = 600f; r <= 1600f; r += 10f)
            {
                var d = SkillEstimate.Suggest(r);
                Assert.GreaterOrEqual((int)d, (int)last, "never steps down as the rating rises (" + r + ")");
                last = d;
            }
        }
    }
}

using NUnit.Framework;

namespace RTS.Tests
{
    /// <summary>H5: Lanchester-style fight odds and the commit, hold or retreat call.</summary>
    public class FightPredictorTests
    {
        [Test]
        public void EvenFightsAreACoinFlipAndOddsAreSymmetric()
        {
            Assert.AreEqual(0.5f, FightPredictor.WinChance(100f, 100f), 0.001f);
            float p = FightPredictor.WinChance(120f, 100f);
            Assert.AreEqual(1f, p + FightPredictor.WinChance(100f, 120f), 0.001f);
            Assert.AreEqual(0.67f, p, 0.02f, "1.2x power");
            Assert.AreEqual(0.83f, FightPredictor.WinChance(150f, 100f), 0.02f, "1.5x");
            Assert.AreEqual(0.94f, FightPredictor.WinChance(200f, 100f), 0.02f, "2x");
        }

        [Test]
        public void EmptySidesAreDecided()
        {
            Assert.AreEqual(1f, FightPredictor.WinChance(50f, 0f));
            Assert.AreEqual(0f, FightPredictor.WinChance(0f, 50f));
            Assert.AreEqual(0.5f, FightPredictor.WinChance(0f, 0f));
        }

        [Test]
        public void StaleNewsMakesTheEnemyLookStronger()
        {
            Assert.AreEqual(0f, FightPredictor.Uncertainty(0f, 60f));
            Assert.AreEqual(FightPredictor.MaxUncertainty, FightPredictor.Uncertainty(500f, 60f));
            Assert.AreEqual(0f, FightPredictor.Uncertainty(500f, 0f), "Easy doesn't track freshness");
            Assert.Less(FightPredictor.WinChance(120f, 100f, 0.2f), FightPredictor.WinChance(120f, 100f));
        }

        [Test]
        public void SurvivorsFollowTheSquareLaw()
        {
            Assert.AreEqual(0.8f, FightPredictor.Survivors(100f, 60f), 0.001f, "sqrt(1 - 0.36)");
            Assert.AreEqual(0f, FightPredictor.Survivors(60f, 100f));
            Assert.AreEqual(1f, FightPredictor.Survivors(60f, 0f));
        }

        [Test]
        public void CallsCommitHoldOrRetreat()
        {
            Assert.AreEqual(FightCall.Commit, FightPredictor.Call(0.7f, 0.6f, 0.25f));
            Assert.AreEqual(FightCall.Hold, FightPredictor.Call(0.4f, 0.6f, 0.25f));
            Assert.AreEqual(FightCall.Retreat, FightPredictor.Call(0.2f, 0.6f, 0.25f));
            Assert.AreEqual(0.15f, FightPredictor.RetreatBar(0.25f, true, 0.4f), 0.001f, "salvage keeps the Drift in longer");
            Assert.AreEqual(0.25f, FightPredictor.RetreatBar(0.25f, false, 0.4f));
        }
    }
}

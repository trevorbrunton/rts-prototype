using NUnit.Framework;

namespace RTS.Tests
{
    /// <summary>Tactical pause and slow motion: the speed the match runs at while orders can still be given.</summary>
    public class GameSpeedTests
    {
        [Test]
        public void StartsAtFullSpeedAndNotHeld()
        {
            var s = new GameSpeed();
            Assert.AreEqual(1f, s.Scale);
            Assert.IsFalse(s.Held);
            Assert.AreEqual("", s.Label);
        }

        [Test]
        public void TogglePauseFreezesTimeAndToggleAgainRestoresTheChosenSpeed()
        {
            var s = new GameSpeed();
            s.Slower();
            s.TogglePause();
            Assert.IsTrue(s.Held);
            Assert.AreEqual(0f, s.Scale);
            s.TogglePause();
            Assert.AreEqual(0.5f, s.Scale);
        }

        [Test]
        public void SlowerStepsDownToAQuarterAndStops()
        {
            var s = new GameSpeed();
            s.Slower(); Assert.AreEqual(0.5f, s.Scale);
            s.Slower(); Assert.AreEqual(0.25f, s.Scale);
            s.Slower(); Assert.AreEqual(0.25f, s.Scale);
            s.Faster(); Assert.AreEqual(0.5f, s.Scale);
            s.Faster(); s.Faster(); Assert.AreEqual(1f, s.Scale);
        }

        [Test]
        public void CycleWrapsFromSlowestBackToFull()
        {
            var s = new GameSpeed();
            s.Cycle(); s.Cycle();
            Assert.AreEqual(0.25f, s.Scale);
            s.Cycle();
            Assert.AreEqual(1f, s.Scale);
        }

        [Test]
        public void ChangingSpeedWhileHeldKeepsTheMatchHeld()
        {
            var s = new GameSpeed();
            s.TogglePause();
            s.Slower();
            Assert.AreEqual(0f, s.Scale, "still paused");
            s.TogglePause();
            Assert.AreEqual(0.5f, s.Scale, "resumes at the speed picked while paused");
        }

        [Test]
        public void ResetGoesBackToFullSpeed()
        {
            var s = new GameSpeed();
            s.Slower(); s.TogglePause();
            s.Reset();
            Assert.AreEqual(1f, s.Scale);
            Assert.IsFalse(s.Held);
        }

        [Test]
        public void LabelsSayWhatIsHappening()
        {
            var s = new GameSpeed();
            s.Slower();
            StringAssert.Contains("1/2", s.Label);
            s.TogglePause();
            StringAssert.Contains("Paused", s.Label);
        }

        [Test]
        public void AvailableAtEveryDifficulty()
        {
            foreach (Difficulty d in System.Enum.GetValues(typeof(Difficulty)))
                Assert.IsTrue(GameSpeed.AllowedAt(d), d + " allows pause and slow motion");
        }
    }
}

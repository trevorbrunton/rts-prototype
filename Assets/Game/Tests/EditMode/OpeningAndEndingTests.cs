using NUnit.Framework;

namespace RTS.Tests
{
    /// <summary>Civ report: generous first minutes (feature B) and decisive-moment endings (feature G).</summary>
    public class OpeningAndEndingTests
    {
        [Test]
        public void MilestonesPayOnceEachInTheOpeningOnly()
        {
            var m = new OpeningMilestones();
            Assert.Greater(m.Reach(Milestone.FirstSupply, 60f), 0);
            Assert.AreEqual(0, m.Reach(Milestone.FirstSupply, 70f), "once a match");
            Assert.AreEqual(0, m.Reach(Milestone.FirstBarracks, OpeningMilestones.Window + 1f), "only in the opening");
        }

        [Test]
        public void EveryMilestoneHasAModestRewardAndAName()
        {
            foreach (Milestone x in System.Enum.GetValues(typeof(Milestone)))
            {
                Assert.That(OpeningMilestones.Reward(x), Is.InRange(20, 100), x.ToString());
                Assert.IsFalse(string.IsNullOrEmpty(OpeningMilestones.Name(x)), x.ToString());
            }
            Assert.GreaterOrEqual(System.Enum.GetValues(typeof(Milestone)).Length, 5, "a reward every minute or two");
        }

        [Test]
        public void TheWinIsOfferedOnlyWhenTheEnemyIsClearlyBroken()
        {
            var d = new DecisiveMoment();
            Assert.IsFalse(d.Update(1f, enemyHasBase: true, enemyPower: 10f, myPower: 500f), "a base still stands");
            Assert.IsFalse(d.Update(1f, enemyHasBase: false, enemyPower: 200f, myPower: 500f), "their army is still a threat");
            Assert.IsFalse(d.Update(DecisiveMoment.Hold - 1f, false, 20f, 500f), "broken, but not for long enough yet");
            Assert.IsTrue(d.Update(2f, false, 20f, 500f), "broken for long enough");
        }

        [Test]
        public void NoArmyOnEitherSideIsNoWinToClaim()
        {
            var d = new DecisiveMoment();
            Assert.IsFalse(d.Update(DecisiveMoment.Hold + 5f, enemyHasBase: false, enemyPower: 0f, myPower: 0f));
        }

        [Test]
        public void AMarkedMilestoneNeverPays()
        {
            var m = new OpeningMilestones();
            m.MarkReached(Milestone.SecondBase);
            Assert.AreEqual(0, m.Reach(Milestone.SecondBase, 10f));
            Assert.IsTrue(m.Has(Milestone.SecondBase));
        }

        [Test]
        public void ARecoveryResetsTheClockAndAnOfferIsMadeOnce()
        {
            var d = new DecisiveMoment();
            d.Update(DecisiveMoment.Hold - 1f, false, 20f, 500f);
            Assert.IsFalse(d.Update(1f, true, 20f, 500f), "they rebuilt a base");
            Assert.IsFalse(d.Update(DecisiveMoment.Hold - 1f, false, 20f, 500f), "the clock starts over");
            Assert.IsTrue(d.Update(1.5f, false, 20f, 500f));
            d.Answered();
            Assert.IsFalse(d.Update(100f, false, 0f, 500f), "never offered twice");
        }
    }
}

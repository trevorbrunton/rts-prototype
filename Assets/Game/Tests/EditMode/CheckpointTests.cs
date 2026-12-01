using NUnit.Framework;

namespace RTS.Tests
{
    /// <summary>Retry from a checkpoint (SC2-lessons report): a defeat restarts from the last step reached, not the start.</summary>
    public class CheckpointTests
    {
        [Test]
        public void NothingIsMarkedAtTheStart()
        {
            var c = new CheckpointClock();
            Assert.IsFalse(c.Advanced(0), "the starting step is not a checkpoint: Retry mission covers it");
        }

        [Test]
        public void EachNewStepIsMarkedOnce()
        {
            var c = new CheckpointClock();
            c.Advanced(0);
            Assert.IsTrue(c.Advanced(1));
            Assert.IsFalse(c.Advanced(1));
            Assert.IsTrue(c.Advanced(2));
        }

        [Test]
        public void GoingBackIsNotAProgressStep()
        {
            var c = new CheckpointClock();
            c.Advanced(0); c.Advanced(3);
            Assert.IsFalse(c.Advanced(2));
        }

        [Test]
        public void ResumingFromACheckpointStartsAtItsStep()
        {
            var c = new CheckpointClock(startAt: 2);
            Assert.IsFalse(c.Advanced(2), "the restored step is already the checkpoint");
            Assert.IsTrue(c.Advanced(3));
        }

        [Test]
        public void LabelsNameTheStep()
        {
            StringAssert.Contains("wave 4", CheckpointClock.HoldoutLabel(4));
            StringAssert.Contains("Build a Bunkhouse", CheckpointClock.MissionLabel("Build a Bunkhouse"));
        }
    }
}

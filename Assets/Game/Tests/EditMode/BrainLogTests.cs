using NUnit.Framework;

namespace RTS.Tests
{
    /// <summary>H1: the brain log keeps the last decisions with the options they beat, and does nothing while off.</summary>
    public class BrainLogTests
    {
        [Test]
        public void RecordsNothingWhileOff()
        {
            var log = new BrainLog(4);
            log.Record(10f, "launch", "attack");
            log.Board("launch", "hold");
            Assert.AreEqual(0, log.Total);
            Assert.IsNull(log.Recent(0));
            Assert.IsEmpty(log.BoardLines);
            Assert.AreEqual("off", log.Summary());
        }

        [Test]
        public void KeepsTheLatestDecisionsInARing()
        {
            var log = new BrainLog(3) { Enabled = true };
            for (int i = 0; i < 5; i++) log.Record(i * 10f, i % 2 == 0 ? "launch" : "retreat", "d" + i);
            Assert.AreEqual(5, log.Total);
            Assert.AreEqual(3, log.Count);
            Assert.AreEqual("d4", log.Recent(0).chosen);
            Assert.AreEqual("d2", log.Recent(2).chosen);
            Assert.IsNull(log.Recent(3), "older decisions have been overwritten");
            Assert.AreEqual(3, log.CountOf("launch"), "counts by topic cover every decision, not only those still held");
            Assert.AreEqual(2, log.CountOf("retreat"));
            Assert.AreEqual("d3", log.Latest("retreat").chosen);
        }

        [Test]
        public void ADecisionReadsWithItsReasonAndTheOptionsItBeat()
        {
            var log = new BrainLog { Enabled = true };
            log.Record(125f, "strategy", "expand", 0.8f, "saturated",
                       new[] { new BrainOption("attack", 0.42f, "power 80 < 120"), new BrainOption("tech", 0f, "nothing left to research") }, "high");
            Assert.AreEqual("2:05 strategy: expand (saturated) [high]; beat attack 0.42 (power 80 < 120), tech 0.00 (nothing left to research)", log.Recent(0).ToString());
        }

        [Test]
        public void BoardKeepsOneLinePerTopic()
        {
            var log = new BrainLog { Enabled = true };
            log.Board("launch", "hold: supply 8/16");
            log.Board("launch", "attack: ready");
            log.Board("target", "Hub");
            int n = 0;
            foreach (var kv in log.BoardLines) { n++; if (kv.Key == "launch") Assert.AreEqual("attack: ready", kv.Value); }
            Assert.AreEqual(2, n);
        }

        [Test]
        public void SummaryCountsTopicsAndNamesTheLastDecision()
        {
            var log = new BrainLog { Enabled = true };
            log.Record(61f, "launch", "attack at Hub");
            log.Record(200f, "retreat", "pull back");
            Assert.AreEqual("decisions=2 launch:1 retreat:1 last=3:20_retreat:_pull_back", log.Summary());
        }
    }
}

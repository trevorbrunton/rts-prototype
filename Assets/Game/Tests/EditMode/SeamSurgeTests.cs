using NUnit.Framework;

namespace RTS.Tests
{
    /// <summary>The Seam Surge comeback node (arXiv build plan item C): when it opens, how it is captured, what it pays.</summary>
    public class SeamSurgeTests
    {
        static SeamSurgeRules Rules() => new SeamSurgeRules { seamSurge = true };

        /// <summary>Steps the node at 1 s a step from <paramref name="from"/> to <paramref name="to"/>; returns the last capture (-1 none).</summary>
        static int Run(SeamSurgeNode n, float from, float to, int lost, int near0, int near1, float lead0, out float burst)
        {
            int got = -1; burst = 0f;
            for (float t = from; t < to; t += 1f)
            {
                int side = n.Step(t, 1f, lost, near0, near1, lead0, out float b);
                if (side >= 0) { got = side; burst = b; }
            }
            return got;
        }

        [Test]
        public void TheRuleIsOffByDefault()
        {
            Assert.IsFalse(new SeamSurgeRules().seamSurge);
            Assert.IsFalse(SeamSurgeRules.Current.seamSurge, "a normal skirmish never builds the node");
        }

        [Test]
        public void ItOpensAfterTheFirstClashButNotTooEarly()
        {
            var r = Rules();
            var n = new SeamSurgeNode(r);
            n.Step(60f, 1f, 1, 0, 0, 0f, out _);   // a scout falls at 60 s
            Assert.AreEqual(60f, n.ClashAt);
            n.Step(100f, 1f, 1, 0, 0, 0f, out _);
            Assert.IsFalse(n.Open, "60 s + 20 s has passed, but not the earliest time");
            n.Step(r.earliest, 1f, 1, 0, 0, 0f, out _);
            Assert.IsTrue(n.Open);

            var late = new SeamSurgeNode(r);
            late.Step(250f, 1f, 2, 0, 0, 0f, out _);
            late.Step(250f + r.afterClash - 1f, 1f, 2, 0, 0, 0f, out _);
            Assert.IsFalse(late.Open, "opens afterClash seconds after the clash");
            late.Step(250f + r.afterClash, 1f, 2, 0, 0, 0f, out _);
            Assert.IsTrue(late.Open);
            Assert.AreEqual(250f + r.afterClash, late.firstOpenAt);
        }

        [Test]
        public void ItOpensByTheFallbackEvenWithoutAFight()
        {
            var r = Rules();
            var n = new SeamSurgeNode(r);
            n.Step(r.fallback - 1f, 1f, 0, 0, 0, 0f, out _);
            Assert.IsFalse(n.Open);
            n.Step(r.fallback, 1f, 0, 0, 0, 0f, out _);
            Assert.IsTrue(n.Open);
        }

        [Test]
        public void HoldingItAloneCapturesItThenItClosesForTheRespawn()
        {
            var r = Rules();
            var n = new SeamSurgeNode(r);
            n.Step(r.fallback, 1f, 0, 0, 0, 0f, out _);
            float t = r.fallback + 1f;
            int side = Run(n, t, t + r.holdSeconds, 0, 3, 0, 0f, out float burst);
            Assert.AreEqual(0, side);
            Assert.AreEqual(r.baseOre, burst, 1e-4f, "even sides: the base alone");
            Assert.AreEqual(1, n.captures[0]);
            Assert.AreEqual(SeamSurgeNode.Phase.Closed, n.State);
            t += r.holdSeconds;
            Assert.AreEqual(-1, Run(n, t, t + r.respawn - 1f, 0, 3, 0, 0f, out _), "closed: no capture");
            Assert.IsTrue(n.OpensAt > t);
            n.Step(n.OpensAt, 1f, 0, 0, 0, 0f, out _);
            Assert.IsTrue(n.Open, "open again after the respawn");
        }

        [Test]
        public void AContestedNodePausesAndAnEmptyOneStartsAgain()
        {
            var r = Rules();
            var n = new SeamSurgeNode(r);
            n.Step(r.fallback, 1f, 0, 0, 0, 0f, out _);
            float t = r.fallback + 1f;
            Run(n, t, t + 3f, 0, 2, 0, 0f, out _);
            Assert.AreEqual(0, n.Holder);
            Assert.AreEqual(3f, n.Progress, 1e-4f);
            t += 3f;
            Assert.AreEqual(-1, Run(n, t, t + 20f, 0, 2, 2, 0f, out _), "both there: nobody captures");
            Assert.AreEqual(3f, n.Progress, 1e-4f, "the holder's progress waits");
            t += 20f;
            n.Step(t, 1f, 0, 0, 0, 0f, out _);
            Assert.AreEqual(-1, n.Holder);
            Assert.AreEqual(0f, n.Progress, "left empty: start again");
            t += 1f;
            Run(n, t, t + 2f, 0, 0, 4, 0f, out _);
            Assert.AreEqual(1, n.Holder, "the other side takes over from nothing");
            Assert.AreEqual(2f, n.Progress, 1e-4f);
        }

        [Test]
        public void TheSideBehindGetsMoreAndTheSideAheadOnlyTheBase()
        {
            var r = Rules();
            Assert.AreEqual(r.baseOre, r.Burst(0f), 1e-4f);
            Assert.AreEqual(r.baseOre, r.Burst(0.8f), 1e-4f, "ahead: the base alone, so the node never widens a lead by more than that");
            Assert.AreEqual(r.baseOre + r.gapOre * 0.4f, r.Burst(-0.4f), 1e-4f);
            Assert.AreEqual(r.baseOre + r.gapOre, r.Burst(-3f), 1e-4f, "the gap is capped at 1");

            // slot 1 captures while slot 0's army leads by 0.5: slot 1 is behind by 0.5
            var n = new SeamSurgeNode(r);
            n.Step(r.fallback, 1f, 0, 0, 0, 0f, out _);
            int side = Run(n, r.fallback + 1f, r.fallback + 1f + r.holdSeconds, 0, 0, 5, 0.5f, out float burst);
            Assert.AreEqual(1, side);
            Assert.AreEqual(r.baseOre + r.gapOre * 0.5f, burst, 1e-3f);
            Assert.AreEqual(1, n.capturesBehind);
            Assert.AreEqual(burst, n.ore[1], 1e-3f);
            StringAssert.Contains("captures1=1", n.Summary());
            StringAssert.Contains("behind=1", n.Summary());
        }

        [Test]
        public void TheAIContestsWhenSafeAndNeitherOutgunnedNorClearlyAhead()
        {
            var r = Rules();
            Assert.IsTrue(r.Contest(true, false, 10, 100f, 150f));
            Assert.IsFalse(r.Contest(false, false, 10, 100f, 150f), "closed");
            Assert.IsFalse(r.Contest(true, true, 10, 100f, 150f), "attacked at home");
            Assert.IsFalse(r.Contest(true, false, r.contestMinSupply - 1, 100f, 10f), "too small an army");
            Assert.IsFalse(r.Contest(true, false, 10, 40f, 100f), "outgunned more than 2 to 1");
            Assert.IsTrue(r.Contest(true, false, 10, 40f, 0f), "nothing known: go");
            Assert.IsFalse(r.Contest(true, false, 10, 200f, 100f), "clearly ahead: the leader keeps to its attack plan");
            Assert.IsTrue(r.Contest(true, false, 10, 120f, 100f), "a little ahead still holds it");
        }

        [Test]
        public void ObjectiveLinesTuneTheRuleAndPutItBack()
        {
            var cur = SeamSurgeRules.Current;
            float gap = cur.gapOre;
            var t = TuningOverrides.Parse("objective.seamSurge = 1\nobjective.gapOre *= 2\nobjective.contestMinSupply = 4");
            Assert.DoesNotThrow(() => TuningOverrides.Validate(t));
            var undo = TuningOverrides.ApplyToDefs(t);
            try
            {
                Assert.IsTrue(cur.seamSurge);
                Assert.AreEqual(gap * 2f, cur.gapOre, 1e-4f);
                Assert.AreEqual(4, cur.contestMinSupply);
            }
            finally { undo.Restore(); }
            Assert.IsFalse(cur.seamSurge);
            Assert.AreEqual(gap, cur.gapOre, 1e-4f);
            Assert.Throws<System.ArgumentException>(() => TuningOverrides.Validate(TuningOverrides.Parse("objective.nonsense = 1")));
            Assert.Throws<System.ArgumentException>(() => TuningOverrides.Validate(TuningOverrides.Parse("objective.seamSurge.x = 1")));
            Assert.Throws<System.ArgumentException>(() => TuningOverrides.Validate(TuningOverrides.Parse("objective.seamSurge = 2")), "a switch is 0 or 1");
            var keys = string.Join("\n", TuningOverrides.Catalog());
            StringAssert.Contains("objective.seamSurge=0", keys);
            StringAssert.Contains("objective.gapOre=", keys);
        }
    }
}

using NUnit.Framework;

namespace RTS.Tests
{
    /// <summary>The self-play fun proxies (ML report phase 1): lead, lead changes, comebacks and close matches.</summary>
    public class FunMeterTests
    {
        static FunMeter Played(params float[] leads)
        {
            // one lead every 10 s from the end of the warm-up
            var m = new FunMeter();
            for (int i = 0; i < leads.Length; i++) m.Sample(FunMeter.Warmup + i * FunMeter.SampleEvery, leads[i]);
            return m;
        }

        [Test]
        public void TheLeadIsTheScoreDifferenceOverTheTotal()
        {
            Assert.AreEqual(0f, FunMeter.Lead(100f, 100f), 1e-6f);
            Assert.AreEqual(0.5f, FunMeter.Lead(300f, 100f), 1e-6f);
            Assert.AreEqual(-1f, FunMeter.Lead(0f, 50f), 1e-6f);
            Assert.AreEqual(0f, FunMeter.Lead(0f, 0f), 1e-6f, "nothing on the map yet");
        }

        [Test]
        public void SamplesComeEveryTenSecondsAndTheWarmUpDoesNotCount()
        {
            var m = new FunMeter();
            Assert.IsTrue(m.Due(0f));
            m.Sample(0f, 0.6f);
            Assert.IsFalse(m.Due(9.9f));
            Assert.IsTrue(m.Due(10f));
            m.Sample(10f, -0.6f);
            Assert.AreEqual(0, m.LeadChanges, "swings in the warm-up are noise");
            Assert.AreEqual(0f, m.PeakLead0);
            Assert.AreEqual(2, m.Samples);
        }

        [Test]
        public void ALeadChangeNeedsTheLeadToCrossTheDeadBand()
        {
            var m = Played(0.2f, 0.05f, -0.05f, -0.2f, 0.15f, 0.09f, -0.09f);
            Assert.AreEqual(2, m.LeadChanges, "p0 -> p1 -> p0; the small wobbles don't count");
            Assert.AreEqual(0.2f, m.PeakLead0, 1e-6f);
            Assert.AreEqual(0.2f, m.PeakLead1, 1e-6f);
        }

        [Test]
        public void AWinnerWhoWasWellBehindMadeAComeback()
        {
            var m = Played(-0.1f, -0.3f, -0.1f, 0.2f, 0.6f, 0.9f);
            float end = FunMeter.Warmup + 5 * FunMeter.SampleEvery;
            var s = m.Summarise("p0", end);
            Assert.IsTrue(s.comeback);
            Assert.AreEqual(-0.3f, s.winnerLowest, 1e-6f);
            var wire = Played(0.1f, 0.3f, 0.15f, 0.5f).Summarise("p0", FunMeter.Warmup + 3 * FunMeter.SampleEvery);
            Assert.IsFalse(wire.comeback, "led from start to finish");
            Assert.AreEqual(0f, wire.winnerLowest, 1e-6f);
            Assert.IsFalse(Played(-0.15f, 0.4f).Summarise("p0", 200f).comeback, "a small deficit is not a comeback");
        }

        [Test]
        public void AMatchStillOpenThreeQuartersInIsClose()
        {
            // 0..1000 s, the lead flat at 0.1 until 800 s, then a collapse
            var m = new FunMeter();
            for (float t = 0f; t <= 1000f; t += FunMeter.SampleEvery) m.Sample(t, t < 800f ? 0.1f : 0.8f);
            var s = m.Summarise("p0", 1000f);
            Assert.IsTrue(s.close);
            Assert.AreEqual(0.1f, s.lead75, 1e-6f);
            Assert.IsFalse(s.comeback);
            var stomp = new FunMeter();
            for (float t = 0f; t <= 1000f; t += FunMeter.SampleEvery) stomp.Sample(t, t < 300f ? 0f : 0.6f);
            Assert.IsFalse(stomp.Summarise("p0", 1000f).close);
        }

        [Test]
        public void ADrawIsCloseAndNeverAComeback()
        {
            var s = Played(-0.5f, 0.5f).Summarise("draw", 400f);
            Assert.IsTrue(s.close);
            Assert.IsFalse(s.comeback);
            Assert.AreEqual(0f, s.winnerLowest);
        }

        [Test]
        public void TheFirstLossIsRecordedOnce()
        {
            var m = new FunMeter();
            m.NoteLosses(50f, 0);
            Assert.AreEqual(-1f, m.FirstLossAt);
            m.NoteLosses(61f, 1);
            m.NoteLosses(90f, 5);
            Assert.AreEqual(61f, m.FirstLossAt);
            StringAssert.Contains("firstLoss=61", m.Summarise("p0", 100f).ToString());
            StringAssert.Contains("firstLoss=none", new FunMeter().Summarise("p0", 100f).ToString());
        }

        [Test]
        public void TheLogLineHasEveryFieldTheReportReads()
        {
            var line = Played(0.3f, -0.3f).Summarise("p1", 300f).ToString();
            foreach (var k in new[] { "leadChanges=1", "close=", "comeback=", "winnerLowest=", "lead75=", "peak0=0.30", "peak1=0.30", "firstLoss=" })
                StringAssert.Contains(k, line);
        }

        static FunMeter PlayedArmy(params float[] armyLeads)
        {
            var m = new FunMeter();
            for (int i = 0; i < armyLeads.Length; i++) m.Sample(FunMeter.Warmup + i * FunMeter.SampleEvery, 0f, 0f, 1f + armyLeads[i], 1f - armyLeads[i]);
            return m;
        }

        [Test]
        public void AnArmyComebackNeedsALastingDeficit()
        {
            // slot 0 wins after its army was outgunned for three samples in a row
            var s = PlayedArmy(0f, -0.5f, -0.6f, -0.45f, 0.2f, 0.7f).Summarise("p0", 200f);
            Assert.IsTrue(s.army);
            Assert.IsTrue(s.armyComeback);
            Assert.AreEqual(-0.45f, s.armyWinnerLowest, 1e-4f, "the best moment of the worst stretch");
            Assert.AreEqual(1, s.armyLeadChanges);
            // one bad sample in the middle of a fight is not a comeback
            var blip = PlayedArmy(0f, -0.8f, 0.1f, -0.8f, 0.6f).Summarise("p0", 200f);
            Assert.IsFalse(blip.armyComeback);
            Assert.AreEqual(0f, blip.armyWinnerLowest, 1e-4f);
            // seen from slot 1 winning: the same army leads, mirrored
            Assert.IsTrue(PlayedArmy(0f, 0.5f, 0.6f, 0.45f, -0.7f).Summarise("p1", 200f).armyComeback);
            Assert.IsFalse(PlayedArmy(0f, -0.5f, -0.6f, -0.45f).Summarise("draw", 200f).armyComeback, "a draw is never a comeback");
        }

        [Test]
        public void TheArmyLeadIsOnlyReportedWhenSampled()
        {
            var s = Played(0.1f, 0.2f).Summarise("p0", 200f);
            Assert.IsFalse(s.army);
            StringAssert.DoesNotContain("armyComeback", s.ToString());
            StringAssert.Contains("armyComeback=1", PlayedArmy(0f, -0.5f, -0.6f, -0.45f, 0.7f).Summarise("p0", 200f).ToString());
        }
    }
}

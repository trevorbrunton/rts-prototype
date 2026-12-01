using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace RTS.Tests
{
    /// <summary>Weekly mutations (SC2-lessons report): a short holdout with two twists, the same for everyone in a week.</summary>
    public class MutationTests
    {
        [Test]
        public void TheSameWeekAlwaysGivesTheSameMutation()
        {
            var a = WeeklyMutations.ForDate(new DateTime(2026, 12, 2));
            var b = WeeklyMutations.ForDate(new DateTime(2026, 12, 6));
            Assert.AreEqual(a.id, b.id);
            Assert.AreEqual(WeeklyMutations.WeekId(new DateTime(2026, 12, 2)), WeeklyMutations.WeekId(new DateTime(2026, 12, 6)));
        }

        [Test]
        public void NextWeekBringsADifferentOne()
        {
            var a = WeeklyMutations.ForDate(new DateTime(2026, 12, 2));
            var b = WeeklyMutations.ForDate(new DateTime(2026, 12, 9));
            Assert.AreNotEqual(a.id, b.id);
        }

        [Test]
        public void WeekIdsAreIsoWeeks()
        {
            Assert.AreEqual("2026-W49", WeeklyMutations.WeekId(new DateTime(2026, 12, 2)));
            Assert.AreEqual("2026-W53", WeeklyMutations.WeekId(new DateTime(2027, 1, 1)), "1 Jan 2027 is in ISO week 53 of 2026");
        }

        [Test]
        public void EveryMutationIsShortAndHasTwoTwists()
        {
            var ids = new HashSet<string>();
            foreach (var m in WeeklyMutations.Rotation)
            {
                Assert.IsTrue(ids.Add(m.id), m.id + " unique");
                Assert.AreEqual(2, m.mutators.Length, m.id);
                Assert.AreNotEqual(m.mutators[0], m.mutators[1], m.id);
                float minutes = WeeklyMutations.ExpectedMinutes(m);
                Assert.That(minutes, Is.InRange(10f, 15f), m.id + " runs " + minutes + " minutes");
                Assert.IsFalse(string.IsNullOrEmpty(m.name));
            }
            Assert.GreaterOrEqual(WeeklyMutations.Rotation.Count, 4);
        }

        [Test]
        public void MutatorsChangeWhatTheySay()
        {
            Assert.AreEqual(0.7f, Mutators.VisionScale(new[] { Mutator.ThinAir }), 1e-4);
            Assert.AreEqual(1f, Mutators.VisionScale(new[] { Mutator.RichSeams }), 1e-4);
            Assert.AreEqual(0.7f, Mutators.HealthScale(new[] { Mutator.GlassHulls }), 1e-4);
            Assert.AreEqual(1.5f, Mutators.GatherScale(new[] { Mutator.RichSeams }), 1e-4);
            Assert.AreEqual(1.4f, Mutators.WaveSizeScale(new[] { Mutator.SwarmTide }), 1e-4);
            Assert.AreEqual(0.8f, Mutators.WaveIntervalScale(new[] { Mutator.ShortFuse }), 1e-4);
            foreach (Mutator m in Enum.GetValues(typeof(Mutator))) Assert.IsFalse(string.IsNullOrEmpty(Mutators.Describe(m)), m.ToString());
        }

        [Test]
        public void ScoresRewardSurvivalThenSpeedThenKills()
        {
            Assert.Greater(WeeklyMutations.Score(true, 600f, 10), WeeklyMutations.Score(false, 700f, 300), "a win beats any loss");
            Assert.Greater(WeeklyMutations.Score(true, 600f, 10), WeeklyMutations.Score(true, 650f, 10), "a faster win is better");
            Assert.Greater(WeeklyMutations.Score(false, 500f, 10), WeeklyMutations.Score(false, 400f, 10), "a longer stand is better");
            Assert.Greater(WeeklyMutations.Score(false, 500f, 0), WeeklyMutations.Score(false, 499f, 500), "kills never outweigh a second");
            Assert.Greater(WeeklyMutations.Score(true, 50000f, 0), WeeklyMutations.Score(false, 50000f, 999), "even a very slow win beats a loss");
        }
    }
}

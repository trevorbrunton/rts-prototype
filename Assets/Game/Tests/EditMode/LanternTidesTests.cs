using System;
using NUnit.Framework;

namespace RTS.Tests
{
    /// <summary>Lantern Tides: monthly ring events on the real calendar that return each year (Stardew report, feature F).</summary>
    public class LanternTidesTests
    {
        static DateTime Month(int year, int month) => new DateTime(year, month, 15, 12, 0, 0, DateTimeKind.Utc);

        static ShipLog WithKeepsakes(int n)
        {
            var log = new ShipLog();
            foreach (var k in Crew.Keepsakes) log.Add(k, n);
            return log;
        }

        [Test]
        public void EachMonthHasATideAndEachTideComesBackTheSameMonthNextYear()
        {
            for (int m = 1; m <= 12; m++)
            {
                var t = LanternTides.For(Month(2027, m));
                Assert.IsFalse(string.IsNullOrEmpty(t.name), "month " + m);
                Assert.AreEqual(t.id, LanternTides.For(Month(2028, m)).id, "month " + m + " returns next year");
            }
            Assert.AreNotEqual(LanternTides.For(Month(2027, 1)).id, LanternTides.For(Month(2027, 2)).id, "the tide changes month to month");
        }

        [Test]
        public void EveryTideComesRoundAtLeastTwiceAYear()
        {
            foreach (var t in LanternTides.All)
            {
                int months = 0;
                for (int m = 1; m <= 12; m++) if (LanternTides.For(Month(2027, m)).id == t.id) months++;
                Assert.That(months, Is.GreaterThanOrEqualTo(2), t.id + ": missing one costs nothing");
            }
        }

        [Test]
        public void TheMonthIsReadInUtc()
        {
            var lastHourOfJanuary = new DateTime(2027, 1, 31, 23, 30, 0, DateTimeKind.Utc);
            Assert.AreEqual(LanternTides.For(Month(2027, 1)).id, LanternTides.For(lastHourOfJanuary).id);
            Assert.AreEqual(LanternTides.For(Month(2027, 2)).id, LanternTides.For(lastHourOfJanuary.AddHours(1)).id);
            // the same instant seen from Sydney (UTC+11) is already 1 February locally, but the tide still reads January
            var sydney = new DateTimeOffset(2027, 2, 1, 10, 30, 0, TimeSpan.FromHours(11));
            Assert.AreEqual(LanternTides.For(Month(2027, 1)).id, LanternTides.For(sydney.UtcDateTime).id);
        }

        [Test]
        public void ATideAddsOneBondPointForItsCrewOnly()
        {
            var tide = Array.Find(LanternTides.All, t => t.crew == "mbeki");
            var mbeki = Array.Find(Crew.All, c => c.id == "mbeki");
            var pike = Array.Find(Crew.All, c => c.id == "pike");
            var log = WithKeepsakes(3);
            Assert.IsTrue(Crew.Give(log, mbeki.id, mbeki.loves, tide, out var reaction));
            Assert.AreEqual(Crew.LovedPoints + LanternTides.BonusPoints, Crew.Bond(log, mbeki.id).points);
            StringAssert.Contains(tide.name, reaction);
            Assert.IsTrue(Crew.Give(log, pike.id, pike.loves, tide, out reaction));
            Assert.AreEqual(Crew.LovedPoints, Crew.Bond(log, pike.id).points, "another crew member's tide adds nothing");
            StringAssert.DoesNotContain(tide.name, reaction);
        }

        [Test]
        public void ATideForEveryoneAddsToAnyGiftButNeverLiftsTheGiftCap()
        {
            var tide = Array.Find(LanternTides.All, t => t.crew == null);
            var c = Crew.All[1];
            var log = WithKeepsakes(5);
            string k = Crew.Keepsakes[0];
            Assert.IsTrue(Crew.Give(log, c.id, k, tide, out _));
            Assert.IsTrue(Crew.Give(log, c.id, k, tide, out _));
            Assert.IsFalse(Crew.Give(log, c.id, k, tide, out _), "still two gifts per stretch of missions");
            int each = (k == c.loves ? Crew.LovedPoints : k == c.likes ? Crew.LikedPoints : Crew.OtherPoints) + LanternTides.BonusPoints;
            Assert.AreEqual(2 * each, Crew.Bond(log, c.id).points);
        }

        [Test]
        public void WithoutATideAGiftIsUnchanged()
        {
            var c = Crew.All[0];
            var log = WithKeepsakes(1);
            Assert.IsTrue(Crew.Give(log, c.id, c.loves, null, out _));
            Assert.AreEqual(Crew.LovedPoints, Crew.Bond(log, c.id).points);
        }

        [Test]
        public void EveryTideHasALineAndNamesItsCrew()
        {
            var ids = new System.Collections.Generic.HashSet<string>();
            foreach (var t in LanternTides.All)
            {
                Assert.IsTrue(ids.Add(t.id), t.id + " is unique");
                Assert.IsFalse(string.IsNullOrEmpty(t.blurb), t.id);
                if (t.crew != null) Assert.IsTrue(Array.Exists(Crew.All, c => c.id == t.crew), t.id + " names a real crew member");
                StringAssert.Contains(t.name, LanternTides.Line(t));
                StringAssert.DoesNotContain("The ", LanternTides.Line(t), "crew names read mid-sentence");
            }
        }
    }
}

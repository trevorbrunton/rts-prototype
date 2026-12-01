using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace RTS.Tests
{
    /// <summary>Teaching in the game (tips shown once) and playtest return tracking (SC2-lessons report).</summary>
    public class TipsAndPlaytestTests
    {
        sealed class MemoryFlags : ITipStore
        {
            public readonly HashSet<string> seen = new HashSet<string>();
            public bool Seen(string key) => seen.Contains(key);
            public void MarkSeen(string key) => seen.Add(key);
        }

        [Test]
        public void ATipShowsOnceAndIsRemembered()
        {
            var store = new MemoryFlags();
            var book = new TipBook(store);
            Assert.IsNotNull(book.Take(Tip.SupplyBlocked));
            Assert.IsNull(book.Take(Tip.SupplyBlocked), "already shown");
            Assert.IsNull(new TipBook(store).Take(Tip.SupplyBlocked), "remembered between sessions");
        }

        [Test]
        public void EveryTipHasPlainText()
        {
            foreach (Tip t in Enum.GetValues(typeof(Tip)))
            {
                var text = TipBook.Text(t, "Bunkhouse", "Muster Yard");
                Assert.IsFalse(string.IsNullOrEmpty(text), t.ToString());
                Assert.Less(text.Length, 120, t + " fits one HUD line");
            }
        }

        [Test]
        public void TheDefeatTipNamesTheBiggestProblem()
        {
            Assert.AreEqual(Tip.MoreWorkers, TipBook.ForDefeat(workers: 6, unspentOre: 100, supplyBlockedSeconds: 0));
            Assert.AreEqual(Tip.SpendResources, TipBook.ForDefeat(workers: 18, unspentOre: 900, supplyBlockedSeconds: 0));
            Assert.AreEqual(Tip.SupplyBlocked, TipBook.ForDefeat(workers: 18, unspentOre: 100, supplyBlockedSeconds: 60));
            Assert.AreEqual(Tip.UsePause, TipBook.ForDefeat(workers: 18, unspentOre: 100, supplyBlockedSeconds: 0));
        }

        [Test]
        public void ReturnDaysCountFromTheFirstLaunch()
        {
            var first = new DateTime(2026, 12, 1, 22, 0, 0);
            var sessions = new List<DateTime> { first, new DateTime(2026, 12, 2, 9, 0, 0), new DateTime(2026, 12, 8, 20, 0, 0) };
            var r = PlaytestStats.Returns(sessions);
            Assert.IsTrue(r.day1, "played again the next calendar day");
            Assert.IsTrue(r.day7, "played on day 7");
            var once = PlaytestStats.Returns(new List<DateTime> { first, first.AddHours(1) });
            Assert.IsFalse(once.day1); Assert.IsFalse(once.day7);
        }

        [Test]
        public void Day7AllowsADayEitherSide()
        {
            var first = new DateTime(2026, 12, 1, 10, 0, 0);
            Assert.IsTrue(PlaytestStats.Returns(new List<DateTime> { first, first.AddDays(6) }).day7);
            Assert.IsTrue(PlaytestStats.Returns(new List<DateTime> { first, first.AddDays(8) }).day7);
            Assert.IsFalse(PlaytestStats.Returns(new List<DateTime> { first, first.AddDays(10) }).day7);
        }

        [Test]
        public void LogLinesAreOneJsonObjectEach()
        {
            string line = PlaytestLog.Line("match_end", new DateTime(2026, 12, 2, 8, 0, 0, DateTimeKind.Utc), ("result", "defeat"), ("seconds", "312"));
            StringAssert.StartsWith("{", line);
            StringAssert.Contains("\"event\":\"match_end\"", line);
            StringAssert.Contains("\"result\":\"defeat\"", line);
            Assert.IsFalse(line.Contains("\n"));
        }
    }
}

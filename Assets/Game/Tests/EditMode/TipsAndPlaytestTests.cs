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
            Assert.AreEqual(Tip.MoreWorkers, TipBook.ForDefeat(peakWorkers: 6, unspentOre: 100, supplyBlockedSeconds: 0));
            Assert.AreEqual(Tip.SpendResources, TipBook.ForDefeat(peakWorkers: 18, unspentOre: 900, supplyBlockedSeconds: 0));
            Assert.AreEqual(Tip.SupplyBlocked, TipBook.ForDefeat(peakWorkers: 18, unspentOre: 100, supplyBlockedSeconds: 60));
            Assert.AreEqual(Tip.UsePause, TipBook.ForDefeat(peakWorkers: 18, unspentOre: 100, supplyBlockedSeconds: 0));
            Assert.AreEqual(Tip.SpendResources, TipBook.ForDefeat(peakWorkers: -1, unspentOre: 900, supplyBlockedSeconds: 0), "no workers to train there: never the worker tip");
            Assert.AreEqual(Tip.MoreWorkers, TipBook.ForDefeat(TipBook.WorkerTarget - 1, 0, 0), "the threshold is the number the tip names");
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

        [Test]
        public void LogLinesIgnoreTheCultureAndEscapeControlCharacters()
        {
            var keep = System.Threading.Thread.CurrentThread.CurrentCulture;
            try
            {
                System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("th-TH");
                string line = PlaytestLog.Line("e", new DateTime(2026, 12, 2, 8, 5, 9, DateTimeKind.Utc), ("note", "tab\there"), ("empty", null));
                StringAssert.Contains("\"utc\":\"2026-12-02T08:05:09Z\"", line, "Gregorian, colons, whatever the culture");
                StringAssert.Contains("tab\\u0009here", line);
                Assert.IsFalse(line.Contains("\t"));
            }
            finally { System.Threading.Thread.CurrentThread.CurrentCulture = keep; }
        }
    }
}

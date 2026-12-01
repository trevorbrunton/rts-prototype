using System.IO;
using NUnit.Framework;

namespace RTS.Tests
{
    /// <summary>
    /// The per-process save folders the campaign and save tests use: removed on exit, and at start only those whose
    /// process is confirmed gone (no such PID, or the PID now belongs to a process started at another time).
    /// </summary>
    public class TempSaveFoldersTests
    {
        const string P = TempSaveFolders.Prefix;
        const long T200 = 638_000_000_000_000_000L;   // when process 200 started, in UTC ticks
        const long Sec = System.TimeSpan.TicksPerSecond;

        // 200 is running (started at T200), 400 is running but its start time can't be read, anything else has gone
        static long? Start(int pid) => pid == 200 ? T200 : pid == 400 ? TempSaveFolders.StartUnknown : (long?)null;

        [Test]
        public void AFolderIsStaleOnlyOnceItsProcessIsConfirmedGone()
        {
            Assert.IsTrue(TempSaveFolders.IsStale(P + "300", 100, Start, T200), "its process has gone");
            Assert.IsTrue(TempSaveFolders.IsStale(P + "300", 100, Start, null), "gone, even without a marker");
            Assert.IsFalse(TempSaveFolders.IsStale(P + "200", 100, Start, T200), "another live test run, however long idle");
            Assert.IsFalse(TempSaveFolders.IsStale(P + "200", 100, Start, T200 + Sec / 2), "start times read a little apart");
            Assert.IsTrue(TempSaveFolders.IsStale(P + "200", 100, Start, T200 - 3600 * Sec), "the PID now belongs to a later process");
            Assert.IsFalse(TempSaveFolders.IsStale(P + "200", 100, Start, null), "no marker: can't tell, keep it");
            Assert.IsFalse(TempSaveFolders.IsStale(P + "400", 100, Start, T200), "start time unreadable: can't tell, keep it");
            Assert.IsFalse(TempSaveFolders.IsStale(P + "100", 100, Start, null), "our own folder");
            Assert.IsFalse(TempSaveFolders.IsStale("rts-other-300", 100, Start, null), "not one of ours");
            Assert.IsFalse(TempSaveFolders.IsStale(P + "x", 100, Start, null), "no PID: no owner to check");
        }

        [Test]
        public void PruneRemovesOnlyFoldersWhoseProcessHasGone()
        {
            string root = Path.Combine(Path.GetTempPath(), "rts-prune-test-" + System.Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(root);
                string gone = Path.Combine(root, P + "300"), live = Path.Combine(root, P + "200");
                string mine = Path.Combine(root, P + "100"), other = Path.Combine(root, "keep-me");
                TempSaveFolders.Claim(gone, T200);
                TempSaveFolders.Claim(live, T200);
                Directory.SetLastWriteTimeUtc(live, System.DateTime.UtcNow.AddDays(-2));   // idle for days: still kept
                TempSaveFolders.Claim(mine, T200);
                Directory.CreateDirectory(other);
                File.WriteAllText(Path.Combine(gone, "slot.json"), "{}");
                Assert.AreEqual(T200, TempSaveFolders.ReadOwner(live), "the marker records the start time");
                Assert.AreEqual(1, TempSaveFolders.Prune(root, 100, Start));
                Assert.IsFalse(Directory.Exists(gone));
                Assert.IsTrue(Directory.Exists(live) && Directory.Exists(mine) && Directory.Exists(other));

                // the same PID, now a different process: its folder goes
                string reusedPid = Path.Combine(root, P + "200");
                Directory.Delete(reusedPid, true);
                TempSaveFolders.Claim(reusedPid, T200 - 3600 * Sec);
                Assert.AreEqual(1, TempSaveFolders.Prune(root, 100, Start));
                Assert.IsFalse(Directory.Exists(reusedPid));

                TempSaveFolders.Delete(mine);
                Assert.IsFalse(Directory.Exists(mine), "removed on exit");
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

        [Test]
        public void ThisProcessCanReadItsOwnStartTime()
        {
            int pid = System.Diagnostics.Process.GetCurrentProcess().Id;
            long? start = TempSaveFolders.ProcessStartTicks(pid);
            Assert.IsNotNull(start, "we are running");
        }
    }
}

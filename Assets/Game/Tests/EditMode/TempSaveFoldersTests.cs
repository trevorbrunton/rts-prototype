using System.IO;
using NUnit.Framework;

namespace RTS.Tests
{
    /// <summary>The per-process save folders the campaign and save tests use: removed on exit, stale ones pruned at start.</summary>
    public class TempSaveFoldersTests
    {
        const string P = TempSaveFolders.Prefix;

        [Test]
        public void AFolderIsStaleOnceItsProcessHasGoneOrItIsOverAnHourOld()
        {
            System.Func<int, bool> running = pid => pid == 200;
            Assert.IsTrue(TempSaveFolders.IsStale(P + "300", 100, running, 0.1), "its process has gone");
            Assert.IsFalse(TempSaveFolders.IsStale(P + "200", 100, running, 0.5), "another live test run");
            Assert.IsTrue(TempSaveFolders.IsStale(P + "200", 100, running, 1.5), "over an hour old (the PID may be reused)");
            Assert.IsFalse(TempSaveFolders.IsStale(P + "100", 100, running, 5.0), "our own folder");
            Assert.IsFalse(TempSaveFolders.IsStale("rts-other-300", 100, running, 5.0), "not one of ours");
            Assert.IsFalse(TempSaveFolders.IsStale(P + "x", 100, running, 0.5), "no PID: only by age");
            Assert.IsTrue(TempSaveFolders.IsStale(P + "x", 100, running, 1.5));
        }

        [Test]
        public void PruneRemovesOnlyStaleTestFolders()
        {
            string root = Path.Combine(Path.GetTempPath(), "rts-prune-test-" + System.Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(root);
                string gone = Path.Combine(root, P + "300"), live = Path.Combine(root, P + "200"), mine = Path.Combine(root, P + "100"), other = Path.Combine(root, "keep-me");
                foreach (var d in new[] { gone, live, mine, other }) Directory.CreateDirectory(d);
                File.WriteAllText(Path.Combine(gone, "slot.json"), "{}");
                int removed = TempSaveFolders.Prune(root, 100, pid => pid == 200);
                Assert.AreEqual(1, removed);
                Assert.IsFalse(Directory.Exists(gone));
                Assert.IsTrue(Directory.Exists(live) && Directory.Exists(mine) && Directory.Exists(other));
                TempSaveFolders.Delete(mine);
                Assert.IsFalse(Directory.Exists(mine), "removed on exit");
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }
    }
}

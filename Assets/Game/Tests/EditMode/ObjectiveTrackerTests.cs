using System.Collections.Generic;
using NUnit.Framework;

namespace RTS.Tests
{
    /// <summary>The objective state machine: primary objectives one at a time, bonus objectives against a deadline.</summary>
    public class ObjectiveTrackerTests
    {
        static List<ObjectiveDef> Defs() => new List<ObjectiveDef>
        {
            new ObjectiveDef { id = "a", text = "A" },
            new ObjectiveDef { id = "b", text = "B" },
            new ObjectiveDef { id = "c", text = "C" },
            new ObjectiveDef { id = "x", text = "X", bonus = true, timeLimit = 100f },
        };

        [Test]
        public void FirstPrimaryAndBonusesStartActive()
        {
            var t = new ObjectiveTracker(Defs());
            Assert.AreEqual(ObjectiveState.Active, t.StateOf("a"));
            Assert.AreEqual(ObjectiveState.Locked, t.StateOf("b"));
            Assert.AreEqual(ObjectiveState.Locked, t.StateOf("c"));
            Assert.AreEqual(ObjectiveState.Active, t.StateOf("x"));
            Assert.AreEqual("a", t.Current.id);
        }

        [Test]
        public void OnlyActiveObjectivesAreChecked()
        {
            var t = new ObjectiveTracker(Defs());
            t.Update(1f, id => id == "b");
            Assert.AreEqual(ObjectiveState.Locked, t.StateOf("b"));
            Assert.AreEqual(ObjectiveState.Active, t.StateOf("a"));
        }

        [Test]
        public void CompletingTheCurrentObjectiveActivatesTheNext()
        {
            var t = new ObjectiveTracker(Defs());
            var changes = new List<string>();
            t.Changed += (d, s) => changes.Add(d.id + ":" + s);
            t.Update(2f, id => id == "a");
            Assert.AreEqual(ObjectiveState.Done, t.StateOf("a"));
            Assert.AreEqual(ObjectiveState.Active, t.StateOf("b"));
            Assert.AreEqual("b", t.Current.id);
            CollectionAssert.AreEqual(new[] { "a:Done", "b:Active" }, changes);
        }

        [Test]
        public void CompleteIgnoresLockedAndUnknownObjectives()
        {
            var t = new ObjectiveTracker(Defs());
            Assert.IsFalse(t.Complete("c"));
            Assert.AreEqual(ObjectiveState.Locked, t.StateOf("c"));
            Assert.IsFalse(t.Complete("missing"));
            Assert.IsTrue(t.Complete("a"));
        }

        [Test]
        public void AllPrimaryDoneAfterTheLastOne()
        {
            var t = new ObjectiveTracker(Defs());
            Assert.IsFalse(t.AllPrimaryDone);
            t.Complete("a"); t.Complete("b");
            Assert.IsFalse(t.AllPrimaryDone);
            t.Complete("c");
            Assert.IsTrue(t.AllPrimaryDone);
            Assert.IsNull(t.Current);
            Assert.AreEqual(3, t.PrimaryDoneCount);
            Assert.AreEqual(3, t.PrimaryCount);
        }

        [Test]
        public void BonusFailsAfterItsDeadline()
        {
            var t = new ObjectiveTracker(Defs());
            t.Update(99f, _ => false);
            Assert.AreEqual(ObjectiveState.Active, t.StateOf("x"));
            t.Update(100.5f, _ => false);
            Assert.AreEqual(ObjectiveState.Failed, t.StateOf("x"));
            t.Update(101f, id => id == "x");
            Assert.AreEqual(ObjectiveState.Failed, t.StateOf("x"), "a failed bonus stays failed");
        }

        [Test]
        public void BonusCompletesBeforeItsDeadline()
        {
            var t = new ObjectiveTracker(Defs());
            t.Update(50f, id => id == "x");
            Assert.AreEqual(ObjectiveState.Done, t.StateOf("x"));
        }

        [Test]
        public void TimeLeftCountsDown()
        {
            var t = new ObjectiveTracker(Defs());
            Assert.AreEqual(70f, t.TimeLeft("x", 30f), 1e-4);
            Assert.AreEqual(0f, t.TimeLeft("x", 130f), 1e-4);
            Assert.AreEqual(0f, t.TimeLeft("a", 10f), 1e-4, "untimed objectives report no time");
        }

        [Test]
        public void FinishFailsBonusesStillOpen()
        {
            var t = new ObjectiveTracker(Defs());
            t.Finish();
            Assert.AreEqual(ObjectiveState.Failed, t.StateOf("x"));
        }

        [Test]
        public void SnapshotRestoresStates()
        {
            var t = new ObjectiveTracker(Defs());
            t.Complete("a");
            t.Update(120f, _ => false);
            var snap = t.Snapshot();
            var u = new ObjectiveTracker(Defs());
            Assert.IsTrue(u.Restore(snap));
            Assert.AreEqual(ObjectiveState.Done, u.StateOf("a"));
            Assert.AreEqual(ObjectiveState.Active, u.StateOf("b"));
            Assert.AreEqual(ObjectiveState.Failed, u.StateOf("x"));
            Assert.AreEqual("b", u.Current.id);
        }

        [Test]
        public void RestoreRejectsMismatchedSnapshots()
        {
            var t = new ObjectiveTracker(Defs());
            Assert.IsFalse(t.Restore(new List<int> { 2, 2 }));
            Assert.IsFalse(t.Restore(null));
            Assert.IsFalse(t.Restore(new List<int> { 2, 1, 0, 77 }), "unknown state value");
            Assert.AreEqual(ObjectiveState.Active, t.StateOf("a"), "unchanged after a bad restore");
        }
    }
}

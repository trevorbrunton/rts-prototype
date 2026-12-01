using System.Collections.Generic;
using NUnit.Framework;

namespace RTS.Tests
{
    /// <summary>Worker automation (SC2-lessons report): idle workers go back to work on their own, spread over the nodes.</summary>
    public class WorkerPlanTests
    {
        static WorkerPlan.Node Ore(float d, int g) => new WorkerPlan.Node { type = ResourceType.Ore, distToBase = d, gatherers = g };
        static WorkerPlan.Node Flux(float d, int g) => new WorkerPlan.Node { type = ResourceType.Flux, distToBase = d, gatherers = g };

        [Test]
        public void PicksTheClosestUnsaturatedOre()
        {
            var nodes = new List<WorkerPlan.Node> { Ore(8, 2), Ore(5, 0), Ore(6, 1) };
            Assert.AreEqual(1, WorkerPlan.Choose(nodes, oreWorkers: 3, fluxWorkers: 0, wantFlux: false));
        }

        [Test]
        public void KeepsToItsOwnBaseWhileThatHasRoom()
        {
            var far = Ore(3, 0); far.home = false;
            var near = Ore(9, 1); near.home = true;
            Assert.AreEqual(1, WorkerPlan.Choose(new List<WorkerPlan.Node> { far, near }, 5, 0, false), "a free crystal at home beats an empty one at another base");
            near.gatherers = WorkerPlan.PerCrystal;
            Assert.AreEqual(0, WorkerPlan.Choose(new List<WorkerPlan.Node> { far, near }, 5, 0, false), "home is busy: the other base");
        }

        [Test]
        public void APlayerParkedWorkerWaitsMuchLonger()
        {
            Assert.IsFalse(WorkerPlan.ShouldResume(WorkerPlan.IdleGrace + 1f, parked: true));
            Assert.IsTrue(WorkerPlan.ShouldResume(WorkerPlan.ParkedGrace, parked: true));
        }

        [Test]
        public void SpreadsBeforeDoublingUp()
        {
            var nodes = new List<WorkerPlan.Node> { Ore(5, 1), Ore(9, 0) };
            Assert.AreEqual(1, WorkerPlan.Choose(nodes, 1, 0, false), "an empty node beats a closer one already mined");
        }

        [Test]
        public void SendsAShareToFluxOnceFluxIsWanted()
        {
            var nodes = new List<WorkerPlan.Node> { Ore(5, 0), Flux(7, 0) };
            Assert.AreEqual(0, WorkerPlan.Choose(nodes, 2, 0, wantFlux: false), "no flux before it's needed");
            Assert.AreEqual(1, WorkerPlan.Choose(nodes, 6, 0, wantFlux: true), "one in three on flux");
            Assert.AreEqual(0, WorkerPlan.Choose(nodes, 6, 3, wantFlux: true), "flux has its share");
        }

        [Test]
        public void AFullVentIsSkipped()
        {
            var nodes = new List<WorkerPlan.Node> { Ore(5, 2), Flux(6, WorkerPlan.PerVent) };
            Assert.AreEqual(0, WorkerPlan.Choose(nodes, 9, 0, true));
        }

        [Test]
        public void OversaturatedOreIsStillBetterThanNothing()
        {
            var nodes = new List<WorkerPlan.Node> { Ore(5, 4), Ore(6, 3) };
            Assert.AreEqual(1, WorkerPlan.Choose(nodes, 7, 0, false), "the least crowded");
        }

        [Test]
        public void NothingToMineReturnsMinusOne()
        {
            Assert.AreEqual(-1, WorkerPlan.Choose(new List<WorkerPlan.Node>(), 0, 0, true));
            Assert.AreEqual(-1, WorkerPlan.Choose(new List<WorkerPlan.Node> { Flux(5, WorkerPlan.PerVent) }, 0, 3, true));
        }

        [Test]
        public void IdleClockWaitsBeforeTakingOver()
        {
            Assert.IsFalse(WorkerPlan.ShouldResume(WorkerPlan.IdleGrace - 0.1f));
            Assert.IsTrue(WorkerPlan.ShouldResume(WorkerPlan.IdleGrace));
            Assert.That(WorkerPlan.IdleGrace, Is.InRange(1f, 6f), "long enough for the player to give an order, short enough to matter");
        }
    }
}

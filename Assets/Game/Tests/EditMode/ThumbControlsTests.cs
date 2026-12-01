using System.Collections.Generic;
using NUnit.Framework;

namespace RTS.Tests
{
    /// <summary>Thumb-first controls (SC2-lessons report): hold-and-drag box select and one select button per unit type.</summary>
    public class ThumbControlsTests
    {
        [Test]
        public void AQuickDragPansAndAHeldDragBoxes()
        {
            Assert.AreEqual(TouchGestures.Drag.Pan, TouchGestures.OnDragStart(0.1f, false));
            Assert.AreEqual(TouchGestures.Drag.Box, TouchGestures.OnDragStart(TouchGestures.HoldToBox, false));
        }

        [Test]
        public void TheBoxButtonStillBoxesAQuickDrag()
        {
            Assert.AreEqual(TouchGestures.Drag.Box, TouchGestures.OnDragStart(0.05f, true));
        }

        [Test]
        public void ALongPressIsDecidedOnLiftSoHoldingToBoxNeverAttackMoves()
        {
            Assert.AreEqual(TouchGestures.Lift.None, TouchGestures.OnLift(0.8f, dragged: true), "held, then dragged: a box, nothing on lift");
            Assert.AreEqual(TouchGestures.Lift.LongPress, TouchGestures.OnLift(0.8f, dragged: false));
            Assert.AreEqual(TouchGestures.Lift.Tap, TouchGestures.OnLift(0.2f, dragged: false));
        }

        [Test]
        public void HoldToBoxComesBeforeTheLongPress()
        {
            Assert.Less(TouchGestures.HoldToBox, TouchGestures.LongPress);
            Assert.GreaterOrEqual(TouchGestures.HoldToBox, 0.2f, "a normal pan starts moving sooner than this");
        }

        [Test]
        public void TypeButtonsListCombatTypesInRoleOrderWithCounts()
        {
            var f = Factions.Compact;
            var have = new List<UnitDef> { f.Unit("gantry"), f.Unit("picket"), f.Unit("picket"), f.WorkerDef, f.Unit("ringrunner") };
            var row = UnitTypeRow.Build(have, 4);
            Assert.AreEqual(3, row.Count, "workers have their own button");
            Assert.AreEqual("picket", row[0].def.id); Assert.AreEqual(2, row[0].count);
            Assert.AreEqual("ringrunner", row[1].def.id);
            Assert.AreEqual("gantry", row[2].def.id);
        }

        [Test]
        public void TypeButtonsStopAtTheRoomThereIs()
        {
            var f = Factions.Compact;
            var have = new List<UnitDef> { f.Unit("gantry"), f.Unit("picket"), f.Unit("ringrunner") };
            Assert.AreEqual(2, UnitTypeRow.Build(have, 2).Count);
        }
    }
}

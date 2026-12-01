using NUnit.Framework;
using UnityEngine;

namespace RTS.Tests
{
    /// <summary>The self-play mirrored-start option (-rts-mirror-starts) swaps Ridgeline's two start positions and nothing else.</summary>
    public class MirrorStartsTests
    {
        [Test]
        public void NormalStartsPutSlot0InTheNearCornerAndSlot1InTheFarOne()
        {
            Assert.AreEqual(new Vector2Int(14, 14), Scenarios.RidgelineStart(0, 128, 128, false).cell);
            Assert.AreEqual(new Vector2Int(110, 110), Scenarios.RidgelineStart(1, 128, 128, false).cell);
        }

        [Test]
        public void MirroredStartsSwapTheTwoPositionsAndTheirOreDirections()
        {
            for (int slot = 0; slot < 2; slot++)
            {
                var normal = Scenarios.RidgelineStart(1 - slot, 128, 128, false);
                var mirrored = Scenarios.RidgelineStart(slot, 128, 128, true);
                Assert.AreEqual(normal.cell, mirrored.cell, "slot " + slot);
                Assert.AreEqual(normal.resourceDir, mirrored.resourceDir, "slot " + slot);
            }
        }

        [Test]
        public void TheTwoStartsArePointMirrorsOfEachOther()
        {
            // a 4x4 HQ at (x, y) mirrored through the centre of a W x H map sits at (W - x - 4, H - y - 4)
            var a = Scenarios.RidgelineStart(0, 128, 128, false); var b = Scenarios.RidgelineStart(1, 128, 128, false);
            Assert.AreEqual(new Vector2Int(128 - a.cell.x - 4, 128 - a.cell.y - 4), b.cell);
            Assert.AreEqual(-a.resourceDir, b.resourceDir);
        }
    }
}

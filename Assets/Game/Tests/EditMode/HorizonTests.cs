using System.Collections.Generic;
using NUnit.Framework;

namespace RTS.Tests
{
    /// <summary>The horizon tray (Civ report, feature A): the next few things about to finish, soonest first.</summary>
    public class HorizonTests
    {
        static HorizonItem I(string what, float left, float total = 30f) => new HorizonItem { what = what, secondsLeft = left, total = total };

        [Test]
        public void ShowsTheSoonestThree()
        {
            var items = new List<HorizonItem> { I("Gantry", 20), I("Picket", 4), I("Weapons 1", 33), I("Bunkhouse", 9) };
            var tray = Horizon.Pick(items, 3);
            Assert.AreEqual(3, tray.Count);
            Assert.AreEqual("Picket", tray[0].what);
            Assert.AreEqual("Bunkhouse", tray[1].what);
            Assert.AreEqual("Gantry", tray[2].what);
        }

        [Test]
        public void FinishedAndEndlessItemsAreLeftOut()
        {
            var tray = Horizon.Pick(new List<HorizonItem> { I("Done", 0), I("Never", float.PositiveInfinity), I("Soon", 2) }, 3);
            Assert.AreEqual(1, tray.Count);
            Assert.AreEqual("Soon", tray[0].what);
        }

        [Test]
        public void ItemsReadAsAShortLineWithSeconds()
        {
            Assert.AreEqual("Picket  4s", Horizon.Line(I("Picket", 3.2f)));
            Assert.AreEqual("Wave 3  1:05", Horizon.Line(I("Wave 3", 64.1f)));
        }

        [Test]
        public void ItemsCloseToDonePulse()
        {
            Assert.IsTrue(Horizon.Pulses(I("x", 1.5f)));
            Assert.IsFalse(Horizon.Pulses(I("x", 6f)));
        }

        [Test]
        public void ProgressIsTheShareDone()
        {
            Assert.AreEqual(0.75f, I("x", 5f, 20f).Done, 1e-4);
            Assert.AreEqual(1f, I("x", 0f, 0f).Done, 1e-4, "no total: shown as done");
        }
    }
}

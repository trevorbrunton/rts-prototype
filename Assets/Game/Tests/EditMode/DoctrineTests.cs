using System;
using NUnit.Framework;

namespace RTS.Tests
{
    /// <summary>The opening doctrine (Civ report, feature E): one of three cards before a match, each right some times.</summary>
    public class DoctrineTests
    {
        [Test]
        public void ThreeDistinctCardsEachWithAModestEffect()
        {
            var all = (Doctrine[])Enum.GetValues(typeof(Doctrine));
            Assert.AreEqual(4, all.Length, "None plus three cards");
            foreach (var d in all)
            {
                if (d == Doctrine.None) continue;
                Assert.IsFalse(string.IsNullOrEmpty(Doctrines.Name(d)));
                Assert.IsFalse(string.IsNullOrEmpty(Doctrines.Describe(d)));
                foreach (var x in new[] { Doctrines.GatherScale(d), Doctrines.VisionScale(d), Doctrines.StructureHealthScale(d) })
                    Assert.That(x, Is.InRange(1f, 1.1f), d + " stays within 10%");
            }
        }

        [Test]
        public void EachCardChangesOneThing()
        {
            foreach (Doctrine d in Enum.GetValues(typeof(Doctrine)))
            {
                int changed = (Doctrines.GatherScale(d) != 1f ? 1 : 0) + (Doctrines.VisionScale(d) != 1f ? 1 : 0) + (Doctrines.StructureHealthScale(d) != 1f ? 1 : 0);
                Assert.AreEqual(d == Doctrine.None ? 0 : 1, changed, d.ToString());
            }
        }

        [Test]
        public void SavesReadUnknownNamesAsNone()
        {
            Assert.AreEqual(Doctrine.SteadyHands, Doctrines.Parse("SteadyHands"));
            Assert.AreEqual(Doctrine.None, Doctrines.Parse("SomethingNew"));
            Assert.AreEqual(Doctrine.None, Doctrines.Parse(null));
        }
    }
}

using NUnit.Framework;
using UnityEngine;

namespace RTS.Tests
{
    /// <summary>Keystones (AoE report, idea 1): at each tier, one of two faction choices, each pushing the match a different way.</summary>
    public class KeystoneTests
    {
        [Test]
        public void EveryFactionHasTwoChoicesAtTiersTwoAndThree()
        {
            foreach (var f in Factions.All)
            {
                Assert.AreEqual(4, f.keystones.Length, f.id);
                foreach (int tier in new[] { 2, 3 })
                    Assert.AreEqual(2, System.Array.FindAll(f.keystones, k => k.tier == tier).Length, f.id + " tier " + tier);
                foreach (var k in f.keystones)
                {
                    Assert.IsFalse(string.IsNullOrEmpty(k.name)); Assert.IsFalse(string.IsNullOrEmpty(k.description));
                    Assert.AreNotEqual(KeystoneEffect.None, k.effect);
                    Assert.IsNotNull(Keystones.TierBuilding(f, k.tier), "a structure dedicates it");
                }
            }
        }

        [Test]
        public void ChoosingOneClosesTheOtherAtThatTier()
        {
            var p = new Player(0, "A", Factions.Compact, Color.blue, true) { ore = 1000, flux = 1000 };
            var t2 = System.Array.FindAll(Factions.Compact.keystones, k => k.tier == 2);
            Assert.IsTrue(Keystones.CanChoose(p, t2[0], out _));
            Keystones.Complete(p, t2[0]);
            Assert.IsFalse(Keystones.CanChoose(p, t2[1], out var why), "the other tier 2 keystone is closed");
            StringAssert.Contains(t2[0].name, why);
            Assert.IsFalse(Keystones.CanChoose(p, t2[0], out _), "and the same one isn't built twice");
            var t3 = System.Array.Find(Factions.Compact.keystones, k => k.tier == 3);
            Assert.IsTrue(Keystones.CanChoose(p, t3, out _), "tier 3 is still open");
        }

        [Test]
        public void EffectsAreModestAndOnlyForTheirOwner()
        {
            // each effect, one player per keystone (a player holds one per tier), and a second player who never gets it
            foreach (var k in Factions.Drift.keystones)
            {
                var p = new Player(0, "A", Factions.Drift, Color.blue, true);
                var other = new Player(1, "B", Factions.Drift, Color.red, false);
                Assert.AreEqual(1f, p.KeystoneGather); Assert.AreEqual(1f, p.KeystoneDamage); Assert.AreEqual(1f, p.KeystoneSpeed); Assert.AreEqual(0f, p.KeystoneTurretRange);
                Keystones.Complete(p, k);
                foreach (var x in new[] { p.KeystoneGather, p.KeystoneDamage, p.KeystoneSpeed }) Assert.That(x, Is.InRange(1f, 1.1f));
                Assert.That(p.KeystoneTurretRange, Is.InRange(0f, 2f));
                Assert.AreEqual(1f, other.KeystoneDamage); Assert.AreEqual(1f, other.KeystoneGather); Assert.AreEqual(0f, other.KeystoneTurretRange);
            }
        }

        [Test]
        public void CompletingASecondKeystoneAtATierIsIgnored()
        {
            var p = new Player(0, "A", Factions.Compact, Color.blue, true);
            var t2 = System.Array.FindAll(Factions.Compact.keystones, k => k.tier == 2);
            Keystones.Complete(p, t2[0]);
            Keystones.Complete(p, t2[1]);
            Assert.AreEqual(1, p.keystones.Count, "one per tier, always");
        }

        [Test]
        public void TheComputerPicksByItsOwnRandomNumbers()
        {
            var a = Keystones.AIPick(Factions.Seamkin, 2, new System.Random(1));
            var b = Keystones.AIPick(Factions.Seamkin, 2, new System.Random(1));
            Assert.AreEqual(a.id, b.id, "same seed, same pick (repeatable self-play)");
            bool sawBoth = false;
            var first = Keystones.AIPick(Factions.Seamkin, 2, new System.Random(0)).id;
            for (int s = 1; s < 40 && !sawBoth; s++) sawBoth = Keystones.AIPick(Factions.Seamkin, 2, new System.Random(s)).id != first;
            Assert.IsTrue(sawBoth, "both picks happen across seeds");
        }
    }
}

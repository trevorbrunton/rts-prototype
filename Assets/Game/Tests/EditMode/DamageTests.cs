using NUnit.Framework;
using UnityEngine;

namespace RTS.Tests
{
    /// <summary>Pure rules that need no scene. New gameplay rules get tests here first.</summary>
    public class DamageTests
    {
        static Unit Target(ArmorType type, float armor)
        {
            var go = new GameObject("target");
            var u = go.AddComponent<Unit>();
            u.armorType = type; u.armor = armor;
            return u;
        }

        [Test]
        public void ArmorReducesDamage()
        {
            var t = Target(ArmorType.Light, 2f);
            Assert.AreEqual(8f, Entity.ComputeDamage(10f, false, 0f, ArmorType.Armored, t), 1e-4);
            Object.DestroyImmediate(t.gameObject);
        }

        [Test]
        public void BonusAppliesOnlyAgainstMatchingArmor()
        {
            var light = Target(ArmorType.Light, 0f);
            var armored = Target(ArmorType.Armored, 0f);
            Assert.AreEqual(16f, Entity.ComputeDamage(10f, true, 6f, ArmorType.Light, light), 1e-4);
            Assert.AreEqual(10f, Entity.ComputeDamage(10f, true, 6f, ArmorType.Light, armored), 1e-4);
            Object.DestroyImmediate(light.gameObject); Object.DestroyImmediate(armored.gameObject);
        }

        [Test]
        public void DamageNeverDropsBelowHalfAPoint()
        {
            var t = Target(ArmorType.Armored, 50f);
            Assert.AreEqual(0.5f, Entity.ComputeDamage(3f, false, 0f, ArmorType.Light, t), 1e-4);
            Object.DestroyImmediate(t.gameObject);
        }

        [Test]
        public void EveryFactionDefinesItsCoreUnitsAndBuildings()
        {
            foreach (var f in Factions.All)
            {
                Assert.IsTrue(f.units.ContainsKey(f.worker), f.name + " worker");
                foreach (var b in new[] { f.hq, f.supply, f.barracks, f.foundry, f.turret })
                    Assert.IsTrue(f.buildings.ContainsKey(b), f.name + " " + b);
                foreach (var b in f.buildings.Values)
                    foreach (var t in b.trains) Assert.IsTrue(f.units.ContainsKey(t), b.name + " trains " + t);
            }
        }
    }
}

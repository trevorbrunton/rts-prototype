using NUnit.Framework;

namespace RTS.Tests
{
    /// <summary>Rules for weapon and armour research: costs, levels, requirements and the bonuses they give.</summary>
    public class UpgradeTests
    {
        static Player Rich(FactionDef f) => new Player(0, "p", f, UnityEngine.Color.white, true) { ore = 10000, flux = 10000 };

        [Test]
        public void EachFactionResearchesAtAStructureItOwns()
        {
            foreach (var f in Factions.All)
            {
                Assert.IsTrue(f.buildings.ContainsKey(f.researchAt), f.name + " research building");
                Assert.IsNotNull(f.Upgrade(UpgradeType.Weapons), f.name + " weapons");
                Assert.IsNotNull(f.Upgrade(UpgradeType.Armor), f.name + " armour");
                Assert.AreEqual(2, f.Upgrade(UpgradeType.Weapons).MaxLevel);
                Assert.AreEqual(2, f.Upgrade(UpgradeType.Armor).MaxLevel);
            }
        }

        [Test]
        public void UpgradeHotkeysAvoidReservedKeys()
        {
            var reserved = new[] { "A", "S", "H", "C", "Q", "W", "E", "R", "T" };
            foreach (var f in Factions.All)
                foreach (var t in new[] { UpgradeType.Weapons, UpgradeType.Armor })
                    CollectionAssert.DoesNotContain(reserved, f.Upgrade(t).hotkey);
        }

        [Test]
        public void WeaponLevelsAddDamagePerLevel()
        {
            var trooper = Factions.Directorate.Unit("trooper");
            var behemoth = Factions.Thornwild.Unit("behemoth");
            Assert.AreEqual(trooper.damage, UpgradeRules.Damage(trooper, 0), 1e-4);
            Assert.AreEqual(trooper.damage + trooper.weaponBonus, UpgradeRules.Damage(trooper, 1), 1e-4);
            Assert.AreEqual(behemoth.damage + 2 * behemoth.weaponBonus, UpgradeRules.Damage(behemoth, 2), 1e-4);
            Assert.Greater(behemoth.weaponBonus, trooper.weaponBonus, "heavies gain more per level");
        }

        [Test]
        public void ArmourLevelsAddArmourToCombatUnitsOnly()
        {
            var f = Factions.Thornwild;
            var up = f.Upgrade(UpgradeType.Armor);
            var ravager = f.Unit("ravager");
            Assert.AreEqual(ravager.armor + 2 * up.perLevel, UpgradeRules.Armor(ravager, up, 2), 1e-4);
            Assert.AreEqual(f.WorkerDef.armor, UpgradeRules.Armor(f.WorkerDef, up, 2), 1e-4);
            Assert.AreEqual(0f, f.WorkerDef.weaponBonus);
        }

        [Test]
        public void SecondLevelCostsMoreAndTakesLonger()
        {
            var up = Factions.Directorate.Upgrade(UpgradeType.Weapons);
            UpgradeRules.Cost(up, 1, out int o1, out int f1, out float t1);
            UpgradeRules.Cost(up, 2, out int o2, out int f2, out float t2);
            Assert.Greater(o2, o1); Assert.Greater(f2, f1); Assert.Greater(t2, t1);
            Assert.Greater(o1, 0); Assert.Greater(f1, 0);
        }

        [Test]
        public void ResearchIsAllowedWhenAffordableAndIdle()
        {
            var p = Rich(Factions.Directorate);
            Assert.IsNull(UpgradeRules.CheckResearch(p, UpgradeType.Weapons, true, false));
        }

        [Test]
        public void ResearchNeedsAFinishedIdleStructure()
        {
            var p = Rich(Factions.Directorate);
            Assert.AreEqual("Still under construction", UpgradeRules.CheckResearch(p, UpgradeType.Weapons, false, false));
            Assert.AreEqual("Already researching here", UpgradeRules.CheckResearch(p, UpgradeType.Weapons, true, true));
        }

        [Test]
        public void ResearchNeedsResources()
        {
            var p = Rich(Factions.Thornwild);
            p.ore = 0;
            Assert.AreEqual("Not enough ore", UpgradeRules.CheckResearch(p, UpgradeType.Armor, true, false));
            p.ore = 10000; p.flux = 0;
            Assert.AreEqual("Not enough flux", UpgradeRules.CheckResearch(p, UpgradeType.Armor, true, false));
        }

        [Test]
        public void SameUpgradeCannotBeResearchedTwiceAtOnce()
        {
            var p = Rich(Factions.Directorate);
            p.researching[(int)UpgradeType.Armor] = true;
            Assert.AreEqual("Already being researched", UpgradeRules.CheckResearch(p, UpgradeType.Armor, true, false));
            Assert.IsNull(UpgradeRules.CheckResearch(p, UpgradeType.Weapons, true, false));
        }

        [Test]
        public void ResearchStopsAtTheMaximumLevel()
        {
            var p = Rich(Factions.Directorate);
            p.upgradeLevel[(int)UpgradeType.Weapons] = 2;
            Assert.AreEqual("Fully upgraded", UpgradeRules.CheckResearch(p, UpgradeType.Weapons, true, false));
        }

        [Test]
        public void LabelNamesTheNextLevel()
        {
            var up = Factions.Directorate.Upgrade(UpgradeType.Weapons);
            Assert.AreEqual(up.name + " 1", UpgradeRules.Label(up, 0));
            Assert.AreEqual(up.name + " 2", UpgradeRules.Label(up, 1));
            Assert.AreEqual(up.name + " (max)", UpgradeRules.Label(up, 2));
        }

        [Test]
        public void DeadStructureCannotResearchOrCharge()
        {
            var f = Factions.Directorate;
            var go = new UnityEngine.GameObject("dead foundry");
            var b = go.AddComponent<Building>();
            b.def = f.Building(f.researchAt);
            b.owner = Rich(f);
            b.complete = true;
            b.alive = false;
            Assert.IsFalse(b.CanResearch(UpgradeType.Weapons, out var why));
            Assert.AreEqual("Dead", why);
            Assert.IsFalse(b.TryResearch(UpgradeType.Weapons, out why));
            Assert.AreEqual(10000f, b.owner.ore);
            Assert.IsFalse(b.owner.researching[(int)UpgradeType.Weapons]);
            UnityEngine.Object.DestroyImmediate(go);
        }
    }
}

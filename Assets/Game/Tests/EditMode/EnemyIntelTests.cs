using NUnit.Framework;
using UnityEngine;

namespace RTS.Tests
{
    /// <summary>The opponent's memory of what its own units have seen.</summary>
    public class EnemyIntelTests
    {
        static FactionDef Thorn => Factions.Thornwild;

        [Test]
        public void RemembersStructuresAfterLosingSight()
        {
            var intel = new EnemyIntel();
            intel.SeeBuilding(1, Thorn.Building("heartmound"), 1400f, new Vector3(100, 0, 100), 10f);
            intel.Expire(500f, 60f);
            Assert.AreEqual(1, intel.KnownStructures);
            Assert.IsTrue(intel.TryGetBase(Vector3.zero, out var b));
            Assert.AreEqual(100f, b.x, 1e-3);
            Assert.AreEqual(10f, intel.baseFoundAt, 1e-3);
        }

        [Test]
        public void ForgetsUnitsNotSeenForAWhile()
        {
            var intel = new EnemyIntel();
            intel.SeeUnit(1, Thorn.Unit("spiner"), 35f, new Vector3(50, 0, 50), 10f);
            intel.SeeUnit(2, Thorn.Unit("behemoth"), 320f, new Vector3(52, 0, 50), 60f);
            intel.Expire(80f, 60f);
            Assert.AreEqual(1, intel.KnownUnits);
            var t = new ArmyTally();
            intel.TallyArmy(t);
            Assert.AreEqual(1f, t.ArmoredShare, 1e-4);
        }

        [Test]
        public void ForgetsThingsMissingFromWhereItIsLooking()
        {
            var intel = new EnemyIntel();
            intel.SeeBuilding(1, Thorn.Building("thornspire"), 400f, new Vector3(30, 0, 30), 5f);
            intel.SeeBuilding(2, Thorn.Building("spore_sac"), 350f, new Vector3(90, 0, 90), 5f);
            // at time 20 our units look at (30,30) and see nothing there
            intel.ForgetUnseen(p => Vector3.Distance(p, new Vector3(30, 0, 30)) < 5f, 20f);
            Assert.AreEqual(1, intel.KnownStructures);
            Assert.IsTrue(intel.TryNearestStructure(Vector3.zero, out var s));
            Assert.AreEqual(90f, s.x, 1e-3);
        }

        [Test]
        public void SeeingAgainUpdatesInsteadOfDuplicating()
        {
            var intel = new EnemyIntel();
            var spiner = Thorn.Unit("spiner");
            intel.SeeUnit(7, spiner, 35f, new Vector3(1, 0, 1), 1f);
            intel.SeeUnit(7, spiner, 10f, new Vector3(5, 0, 5), 2f);
            Assert.AreEqual(1, intel.KnownUnits);
            var t = new ArmyTally();
            intel.TallyArmy(t);
            Assert.AreEqual(CombatMath.Power(spiner, 10f), t.power, 1e-3);
        }

        [Test]
        public void RemembersDefencesSeparatelyFromTheArmy()
        {
            var intel = new EnemyIntel();
            var spire = Thorn.Building("thornspire");
            intel.SeeBuilding(1, spire, 400f, new Vector3(100, 0, 100), 5f);
            intel.SeeBuilding(2, Thorn.Building("spore_sac"), 350f, new Vector3(98, 0, 100), 5f);
            var army = new ArmyTally();
            intel.TallyArmy(army);
            Assert.AreEqual(0f, army.power, 1e-4);
            var defences = new ArmyTally();
            intel.TallyDefences(defences, 0f);
            Assert.AreEqual(CombatMath.TurretPower(spire, 400f, 0f), defences.power, 1e-3);
        }

        [Test]
        public void WorkersAreNotCountedAsArmy()
        {
            var intel = new EnemyIntel();
            intel.SeeUnit(1, Thorn.Unit("tender"), 40f, Vector3.zero, 1f);
            var t = new ArmyTally();
            intel.TallyArmy(t);
            Assert.AreEqual(0f, t.power, 1e-4);
            Assert.AreEqual(1, intel.KnownWorkers);
        }
    }
}

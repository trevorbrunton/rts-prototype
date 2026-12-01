using NUnit.Framework;
using UnityEngine;

namespace RTS.Tests
{
    /// <summary>Rules for unit abilities: data, cooldowns, costs, anchored range and fire rate, dash paths.</summary>
    public class AbilityTests
    {
        static AbilityDef Def(float cooldown = 10f, int flux = 0, float hpCost = 0f, AbilityTargeting t = AbilityTargeting.Instant)
            => new AbilityDef { name = "Test", cooldown = cooldown, flux = flux, hpCost = hpCost, targeting = t };

        [Test]
        public void EveryCombatUnitAndWorkerHasOneAbilityWithAnOriginalName()
        {
            foreach (var f in Factions.All)
                foreach (var u in f.units.Values)
                {
                    Assert.IsNotNull(u.ability, u.name + " has an ability");
                    Assert.IsFalse(string.IsNullOrEmpty(u.ability.name), u.name + " ability name");
                    Assert.IsFalse(string.IsNullOrEmpty(u.ability.description), u.name + " ability description");
                    Assert.Greater(u.ability.cooldown, 0f, u.name + " ability cooldown");
                }
        }

        [Test]
        public void AbilityHotkeysAvoidReservedKeysAndAreUniqueWithinAFaction()
        {
            var reserved = new[] { "A", "S", "H", "C", "Q", "W", "E", "R", "T" };
            foreach (var f in Factions.All)
            {
                var seen = new System.Collections.Generic.Dictionary<string, string>();
                foreach (var u in f.units.Values)
                {
                    string k = u.ability.hotkey;
                    CollectionAssert.DoesNotContain(reserved, k, u.name);
                    Assert.AreNotEqual(KeyCode.None, CommandCard.ParseKey(k), u.name + " key parses");
                    // a worker is never selected together with army abilities on the card, so it may share a key
                    if (u.IsWorker) continue;
                    Assert.IsFalse(seen.ContainsKey(k), u.name + " shares " + k + " with " + (seen.ContainsKey(k) ? seen[k] : ""));
                    seen[k] = u.name;
                }
            }
        }

        [Test]
        public void ReadyAbilityCanBeUsed()
        {
            Assert.IsNull(AbilityRules.CheckUse(Def(), 0f, 0f, 50f));
        }

        [Test]
        public void AbilityOnCooldownGivesARechargeReason()
        {
            var reason = AbilityRules.CheckUse(Def(), 3.2f, 100f, 50f);
            Assert.AreEqual("Recharging (4s)", reason);
        }

        [Test]
        public void AbilityNeedsEnoughFlux()
        {
            Assert.AreEqual("Not enough flux", AbilityRules.CheckUse(Def(flux: 25), 0f, 24f, 50f));
            Assert.IsNull(AbilityRules.CheckUse(Def(flux: 25), 0f, 25f, 50f));
        }

        [Test]
        public void HealthCostMayNotKillTheUser()
        {
            Assert.AreEqual("Not enough health", AbilityRules.CheckUse(Def(hpCost: 8f), 0f, 0f, 8f));
            Assert.IsNull(AbilityRules.CheckUse(Def(hpCost: 8f), 0f, 0f, 9f));
        }

        [Test]
        public void CooldownLabelShowsReadyOrSecondsLeft()
        {
            Assert.AreEqual("Ready", AbilityRules.CooldownLabel(Def(), 0f, false));
            Assert.AreEqual("Ready, 25 flux", AbilityRules.CooldownLabel(Def(flux: 25), 0f, false));
            Assert.AreEqual("4s", AbilityRules.CooldownLabel(Def(), 3.01f, false));
            Assert.AreEqual("On", AbilityRules.CooldownLabel(Def(t: AbilityTargeting.Toggle), 0f, true));
            Assert.AreEqual("Off", AbilityRules.CooldownLabel(Def(t: AbilityTargeting.Toggle), 0f, false));
        }

        [Test]
        public void AnchoredBastionOutrangesAMobileOne()
        {
            var bastion = Factions.Directorate.Unit("bastion");
            Assert.AreEqual(bastion.range, AbilityRules.AttackRange(bastion, false), 1e-4);
            Assert.AreEqual(bastion.range + bastion.ability.range, AbilityRules.AttackRange(bastion, true), 1e-4);
            Assert.Greater(AbilityRules.AttackRange(bastion, true), bastion.range + 2f);
        }

        [Test]
        public void OverclockFiresFasterAndAnchorFiresSlower()
        {
            var trooper = Factions.Directorate.Unit("trooper");
            var bastion = Factions.Directorate.Unit("bastion");
            Assert.AreEqual(trooper.cooldown, AbilityRules.FireInterval(trooper, false, false), 1e-4);
            Assert.AreEqual(trooper.cooldown * trooper.ability.multiplier, AbilityRules.FireInterval(trooper, true, false), 1e-4);
            Assert.Less(AbilityRules.FireInterval(trooper, true, false), trooper.cooldown);
            Assert.AreEqual(bastion.cooldown * bastion.ability.multiplier, AbilityRules.FireInterval(bastion, false, true), 1e-4);
        }

        [Test]
        public void DashTravelsUpToItsMaximumDistance()
        {
            var end = AbilityRules.DashEnd(Vector3.zero, new Vector3(20f, 0f, 0f), 7f, p => false);
            Assert.AreEqual(7f, end.x, 0.01f);
            var shortEnd = AbilityRules.DashEnd(Vector3.zero, new Vector3(3f, 0f, 0f), 7f, p => false);
            Assert.AreEqual(3f, shortEnd.x, 0.01f);
        }

        [Test]
        public void DashStopsBeforeBlockedGround()
        {
            var end = AbilityRules.DashEnd(Vector3.zero, new Vector3(20f, 0f, 0f), 7f, p => p.x > 4f);
            Assert.LessOrEqual(end.x, 4f);
            Assert.Greater(end.x, 3.5f);
        }

        [Test]
        public void TickCooldownNeverGoesBelowZero()
        {
            Assert.AreEqual(0f, AbilityRules.Tick(0.5f, 1f));
            Assert.AreEqual(1.5f, AbilityRules.Tick(2f, 0.5f), 1e-4);
        }
    }
}

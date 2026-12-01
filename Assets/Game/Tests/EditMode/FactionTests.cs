using NUnit.Framework;

namespace RTS.Tests
{
    /// <summary>Faction identity from the story outline (the Compact, the Drift and the Seamkin) and their traits.</summary>
    public class FactionTests
    {
        [Test]
        public void TheFactionsAreTheCompactTheDriftAndTheSeamkinInMenuOrder()
        {
            Assert.AreEqual(3, Factions.All.Length);
            Assert.AreEqual("seamkin", Factions.All[2].id);
            Assert.AreEqual("compact", Factions.All[0].id);
            Assert.AreEqual("The Compact", Factions.All[0].name);
            Assert.AreEqual("drift", Factions.All[1].id);
            Assert.AreEqual("The Drift", Factions.All[1].name);
            Assert.AreSame(Factions.Compact, Factions.ById("compact"));
            Assert.AreSame(Factions.Drift, Factions.ById("drift"));
            Assert.IsNull(Factions.ById("directorate"));
        }

        [Test]
        public void RosterIdsMatchTheNewNames()
        {
            CollectionAssert.AreEquivalent(new[] { "rigger", "picket", "ringrunner", "gantry" }, Factions.Compact.units.Keys);
            CollectionAssert.AreEquivalent(new[] { "gatehouse", "bunkhouse", "muster_yard", "machine_works", "redoubt", "gate_anchor" }, Factions.Compact.buildings.Keys);
            CollectionAssert.AreEquivalent(new[] { "diver", "deckhand", "scrapjack", "rambarge" }, Factions.Drift.units.Keys);
            CollectionAssert.AreEquivalent(new[] { "mooring", "berth", "slipway", "wreckyard", "gun_mast" }, Factions.Drift.buildings.Keys);
        }

        [Test]
        public void EveryRoleSlotPointsAtARealStructureOrUnit()
        {
            foreach (var f in Factions.All)
            {
                Assert.IsTrue(f.units.ContainsKey(f.worker), f.id + " worker");
                foreach (var b in new[] { f.hq, f.supply, f.barracks, f.foundry, f.turret, f.researchAt })
                    Assert.IsTrue(f.buildings.ContainsKey(b), f.id + " " + b);
                foreach (var b in f.buildings.Values)
                    foreach (var t in b.trains) Assert.IsTrue(f.units.ContainsKey(t), b.id + " trains " + t);
            }
        }

        [Test]
        public void RetiredNamesAreGone()
        {
            string[] retired = { "Ravager", "Bastion", "Directorate", "Thornwild", "Lancer", "Behemoth", "Anchor" };
            foreach (var f in Factions.All)
            {
                foreach (var r in retired)
                {
                    StringAssert.DoesNotContain(r, f.name + f.tagline + f.traitText);
                    StringAssert.DoesNotContain(r, f.weapons.name + f.weapons.description + f.armor.name + f.armor.description);
                    foreach (var u in f.units.Values)
                        StringAssert.DoesNotContain(r, u.name + " " + u.description + " " + u.ability.name + " " + u.ability.description, u.id);
                    // "Anchor" was the Gantry's old ability; the Compact's Gate Anchor (story step 3c) is why it was renamed
                    foreach (var b in f.buildings.Values)
                        StringAssert.DoesNotContain(r, (b.name + " " + b.description).Replace("Gate Anchor", ""), b.id);
                }
            }
        }

        [Test]
        public void NeitherFactionRegenerates()
        {
            foreach (var f in Factions.All)
            {
                Assert.IsFalse(f.regenerates, f.id);
                Assert.AreEqual(0f, RegenRules.PerSecond(f, 100f, 60f), 1e-4, f.id);
            }
        }

        [Test]
        public void TheCompactKeepsLongerTurretRange()
        {
            Assert.Greater(Factions.Compact.turretRangeBonus, 0f);
            Assert.AreEqual(0f, Factions.Drift.turretRangeBonus, 1e-4);
        }

        [Test]
        public void TheDriftSalvagesAShareOfWhatItDestroys()
        {
            var d = Factions.Drift;
            Assert.Greater(d.salvageShare, 0f);
            Assert.LessOrEqual(d.salvageShare, 0.5f, "salvage tops up the economy, it doesn't replace mining");
            Assert.AreEqual(200f * d.salvageShare, SalvageRules.Ore(d, 200f, true), 1e-4);
            Assert.AreEqual(0f, SalvageRules.Ore(d, 200f, false), 1e-4, "nothing from your own losses");
            Assert.AreEqual(0f, SalvageRules.Ore(d, 0f, true), 1e-4);
            Assert.AreEqual(0f, SalvageRules.Ore(Factions.Compact, 200f, true), 1e-4, "the Compact mines, it doesn't salvage");
            Assert.AreEqual(0f, SalvageRules.Ore(null, 200f, true), 1e-4);
        }

        [Test]
        public void SalvageValueIsTheCostOfWhatWasBuilt()
        {
            var g = Factions.Compact.Unit("gantry");
            Assert.AreEqual(g.ore + g.flux, SalvageRules.Value(g), 1e-4);
            var hq = Factions.Compact.Building("gatehouse");
            Assert.AreEqual(hq.ore + hq.flux, SalvageRules.Value(hq, true, 1f), 1e-4);
            Assert.AreEqual((hq.ore + hq.flux) * 0.25f, SalvageRules.Value(hq, false, 0.25f), 1e-4, "a half-built site gives what went into it");
        }
    }
}

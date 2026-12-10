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
            CollectionAssert.AreEquivalent(new[] { "rigger", "picket", "ringrunner", "gantry", "fettler" }, Factions.Compact.units.Keys);
            CollectionAssert.AreEquivalent(new[] { "gatehouse", "bunkhouse", "muster_yard", "machine_works", "redoubt", "gate_anchor" }, Factions.Compact.buildings.Keys);
            CollectionAssert.AreEquivalent(new[] { "diver", "deckhand", "scrapjack", "rambarge", "bosun" }, Factions.Drift.units.Keys);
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

        /// <summary>Every name the rename retired (docs/story/names.md), plus swarm language, which the story doesn't use.</summary>
        static readonly string[] Retired =
        {
            "Directorate", "Thornwild",
            "Trooper", "Lancer", "Bastion", "Supply Depot", "Command Hub", "Habitat", "Barracks", "Foundry", "Sentry", "Anchor",
            "Tender", "Spiner", "Ravager", "Behemoth", "Heartmound", "Spore Sac", "Brood Pit", "Sinew Den", "Thornspire",
            "Mend", "Barbed Volley", "Pounce", "Quake Stomp", "Honed Thorns", "Thick Hide",
            // name-clash renames (Trevor, 2 Dec 2026): Ringrunner is now the Rimrider, the Halcyon Reach the Lantern Shoals
            "Ringrunner", "Halcyon",
            "swarm",
        };

        /// <summary>Fails on a retired name as a whole word, in any case ("Mend" but not "recommended").</summary>
        static void AssertNoRetiredName(string text, string where)
        {
            if (string.IsNullOrEmpty(text)) return;
            // "Anchor" was the Gantry's old ability; the Compact's Gate Anchor (story step 3c) is why it was renamed
            text = System.Text.RegularExpressions.Regex.Replace(text, @"\bGate Anchors?\b", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            foreach (var r in Retired)
                Assert.IsFalse(System.Text.RegularExpressions.Regex.IsMatch(text, @"\b" + r + @"\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase),
                    where + " still says \"" + r + "\": " + text);
        }

        [Test]
        public void RetiredNamesAreGoneFromTheFactions()
        {
            foreach (var f in Factions.All)
            {
                AssertNoRetiredName(f.name + " | " + f.tagline + " | " + f.traitText, f.id);
                AssertNoRetiredName(f.weapons.name + " | " + f.weapons.description + " | " + f.armor.name + " | " + f.armor.description, f.id + " research");
                foreach (var u in f.units.Values)
                    AssertNoRetiredName(u.name + " | " + u.description + " | " + u.ability.name + " | " + u.ability.description, u.id);
                foreach (var b in f.buildings.Values)
                    AssertNoRetiredName(b.name + " | " + b.description, b.id);
                foreach (var k in f.keystones)
                    AssertNoRetiredName(k.name + " | " + k.description, f.id + " keystone " + k.id);
                if (f.commander != null)
                    AssertNoRetiredName(f.commander.name + " | " + f.commander.description + " | " + f.commander.ability.name + " | " + f.commander.ability.description, f.id + " commander");
                var power = FactionPowers.For(f);
                AssertNoRetiredName(power.currency + " | " + power.name + " | " + power.description, f.id + " power");
            }
        }

        [Test]
        public void RetiredNamesAreGoneFromTheCampaignText()
        {
            // objective ids ("habitat", "troopers", "sentry") are save keys, not text, and are left out on purpose
            AssertNoRetiredName(CampaignDefs.CampaignTitle, "campaign title");
            foreach (var c in CampaignDefs.Chapters) AssertNoRetiredName(c.title + " | " + c.place + " | " + c.summary, "chapter " + c.number);
            foreach (var m in CampaignDefs.Missions)
            {
                AssertNoRetiredName(m.title + " | " + m.subtitle + " | " + m.story + " | " + m.debrief, m.id);
                foreach (var o in m.objectives)
                    AssertNoRetiredName(o.text + " | " + o.hintMouse + " | " + o.hintTouch, m.id + "/" + o.id);
            }
        }

        [Test]
        public void EachUnitInAFactionHasItsOwnModel()
        {
            // review of story-3a: the Ringrunner (now the Rimrider) reused the Rigger's rover, so the raider and the worker looked the same
            foreach (var f in Factions.All)
            {
                var seen = new System.Collections.Generic.Dictionary<string, string>();
                foreach (var u in f.units.Values)
                {
                    Assert.IsFalse(seen.TryGetValue(u.model, out var other), f.id + ": " + u.id + " shares " + u.model + " with " + other);
                    seen[u.model] = u.id;
                }
            }
        }

        [Test]
        public void EveryModelInTheDefsExists()
        {
            foreach (var f in Factions.All)
            {
                foreach (var u in f.units.Values) Assert.IsNotNull(UnityEngine.Resources.Load<UnityEngine.GameObject>(u.model), u.id + ": " + u.model);
                foreach (var b in f.buildings.Values) Assert.IsNotNull(UnityEngine.Resources.Load<UnityEngine.GameObject>(b.model), b.id + ": " + b.model);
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

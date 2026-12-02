using NUnit.Framework;

namespace RTS.Tests
{
    /// <summary>
    /// Playstyle rules from the story outline: the Compact is slow, sturdy and pricey, the Drift fast, cheap and fragile.
    /// Units are compared role by role (worker, light, raider, heavy). Numbers live in Defs.cs.
    /// </summary>
    public class BalanceTests
    {
        static FactionDef Compact => Factions.Compact;
        static FactionDef Drift => Factions.Drift;

        static readonly (string compact, string drift)[] Pairs =
        {
            ("rigger", "diver"), ("picket", "deckhand"), ("ringrunner", "scrapjack"), ("gantry", "rambarge"),
        };

        /// <summary>
        /// Hit points times damage per second against <paramref name="vs"/>, over cost squared: how much fight a unit gives
        /// per resource in a fight with that unit. Damage per hit goes through the game's own rule (Entity.ComputeDamage:
        /// armour subtracted, bonus added, never below the floor), so armour counts.
        /// </summary>
        static float Value(UnitDef u, UnitDef vs)
        {
            float hit = Entity.ComputeDamage(u.damage, u.hasBonus, u.bonusDamage, u.bonusVs, vs.armorType, vs.armor);
            return u.hp * (hit / u.cooldown) / ((u.ore + u.flux) * (float)(u.ore + u.flux));
        }

        static float Toughness(UnitDef u) => u.hp * (1f + 0.1f * u.armor);

        [Test]
        public void CompactUnitsAreSlowerAndTougherThanTheirDriftCounterparts()
        {
            foreach (var (c, d) in Pairs)
            {
                var cu = Compact.Unit(c); var du = Drift.Unit(d);
                Assert.Less(cu.speed, du.speed, c + " slower than " + d);
                Assert.Greater(Toughness(cu), Toughness(du), c + " tougher than " + d);
                Assert.GreaterOrEqual(cu.armor, du.armor, c + " armour");
            }
        }

        [Test]
        public void CompactCombatUnitsCostMoreThanTheirDriftCounterparts()
        {
            foreach (var (c, d) in Pairs)
            {
                if (c == "rigger") continue;   // workers cost the same: the economy starts level
                var cu = Compact.Unit(c); var du = Drift.Unit(d);
                Assert.Greater(cu.ore + cu.flux, du.ore + du.flux, c + " pricier than " + d);
            }
        }

        [Test]
        public void CompactStructuresAreSturdierAndDriftStructuresGoUpFaster()
        {
            string[] c = { Compact.hq, Compact.supply, Compact.barracks, Compact.foundry, Compact.turret };
            string[] d = { Drift.hq, Drift.supply, Drift.barracks, Drift.foundry, Drift.turret };
            for (int i = 0; i < c.Length; i++)
            {
                var cb = Compact.Building(c[i]); var db = Drift.Building(d[i]);
                Assert.Greater(cb.hp, db.hp, c[i] + " sturdier than " + d[i]);
                Assert.GreaterOrEqual(cb.armor, db.armor, c[i] + " armour");
                Assert.Less(db.buildTime, cb.buildTime, d[i] + " builds faster than " + c[i]);
            }
        }

        [Test]
        public void TheDriftRaiderIsTheFastestUnitInTheGame()
        {
            var s = Drift.Unit("scrapjack");
            foreach (var f in Factions.All)
                foreach (var u in f.units.Values)
                    if (u != s) Assert.Greater(s.speed, u.speed, u.id);
        }

        [Test]
        public void ThePicketOutTradesTheDeckhandOnPaperWithinABand()
        {
            // per unit of cost, hit points times damage per second against each other (armour counted). On paper the Picket
            // is ahead: since balance round 4 (Picket 45 ore) by about a third. The sum leaves out what the Deckhand has that
            // the Picket doesn't (Harpoon, salvage, speed), and self-play at 50 ore still lost the Compact 9 fights in 10
            // (docs/selfplay/round-4.md). So: the Picket ahead, by no more than 40%, and never behind.
            var picket = Compact.Unit("picket"); var deckhand = Drift.Unit("deckhand");
            float a = Value(picket, deckhand), b = Value(deckhand, picket);
            Assert.GreaterOrEqual(a, b, "picket " + a + " vs deckhand " + b);
            Assert.Less((a - b) / a, 0.40f, "picket " + a + " vs deckhand " + b);
        }

        [Test]
        public void TheGantryCosts150OrePlus75Flux()
        {
            // Round 1 cut the Bastion to 140 + 60. The Gantry that replaced it is sturdier (260 HP, armour 3, was 220 and 2) and
            // slower, so it costs more. It started at 160 + 80; story-3a tuning brought it to 150 + 75 while the Compact was
            // losing mirrors (docs/selfplay/story-3a-data.md). Change it on purpose, with self-play numbers, not by accident.
            var g = Compact.Unit("gantry");
            Assert.AreEqual(150, g.ore);
            Assert.AreEqual(75, g.flux);
        }

        [Test]
        public void TheGantryIsTheToughestUnitInTheGame()
        {
            var g = Compact.Unit("gantry");
            foreach (var f in Factions.All)
                foreach (var u in f.units.Values)
                    if (u != g) Assert.Greater(Toughness(g), Toughness(u), u.id);
        }
    }
}

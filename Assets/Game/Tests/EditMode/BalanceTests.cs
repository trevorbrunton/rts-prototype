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

        /// <summary>Hit points times damage per second over cost squared: how much fight a unit gives per resource.</summary>
        static float Value(UnitDef u) =>
            u.hp * (u.damage / u.cooldown) / ((u.ore + u.flux) * (float)(u.ore + u.flux));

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
        public void LightUnitsTradeRoughlyEvenlyForTheirCost()
        {
            // per unit of cost, hit points times damage per second within a quarter of each other
            float a = Value(Compact.Unit("picket")), b = Value(Drift.Unit("deckhand"));
            Assert.Less(UnityEngine.Mathf.Abs(a - b) / UnityEngine.Mathf.Max(a, b), 0.25f);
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

using NUnit.Framework;

namespace RTS.Tests
{
    /// <summary>Faction balance rules that self-play round 1 found broken. Numbers live in Defs.cs.</summary>
    public class BalanceTests
    {
        static FactionDef Dir => Factions.Directorate;
        static FactionDef Thorn => Factions.Thornwild;

        /// <summary>Hit points times damage per second over cost squared: how much fight a unit gives per resource.</summary>
        static float Value(UnitDef u) =>
            u.hp * (u.damage / u.cooldown) / ((u.ore + u.flux) * (float)(u.ore + u.flux));

        [Test]
        public void TheRavagerIsNoLongerTheBestValueInTheGame()
        {
            float ravager = Value(Thorn.Unit("ravager"));
            Assert.LessOrEqual(ravager, Value(Dir.Unit("trooper")), "Ravager vs Trooper");
            Assert.LessOrEqual(ravager, Value(Thorn.Unit("spiner")) * 1.05f, "Ravager vs Spiner");
        }

        [Test]
        public void TheRavagerStaysTheFastestHardestHittingRaider()
        {
            var r = Thorn.Unit("ravager"); var l = Dir.Unit("lancer");
            Assert.Greater(r.speed, Thorn.Unit("spiner").speed);
            Assert.Greater(r.damage / r.cooldown, Thorn.Unit("spiner").damage / Thorn.Unit("spiner").cooldown);
            Assert.Greater(r.hp, l.hp * 0.95f, "still a sturdy raider");
        }

        [Test]
        public void ThornwildRegenerationWaitsLongerAndHasNoFlatBonus()
        {
            var t = Thorn;
            Assert.IsTrue(t.regenerates);
            Assert.AreEqual(0f, RegenRules.PerSecond(t, 100f, 5f), 1e-4, "five seconds after a hit: not yet");
            Assert.AreEqual(0f, RegenRules.PerSecond(t, 100f, t.regenDelay), 1e-4, "not at exactly the delay");
            Assert.AreEqual(1f, RegenRules.PerSecond(t, 100f, 8.5f), 1e-4, "1% of 100 a second, nothing flat");
            Assert.GreaterOrEqual(t.regenDelay, 8f);
            Assert.AreEqual(0f, t.regenFlat, 1e-4);
        }

        [Test]
        public void TheDirectorateDoesNotRegenerate()
        {
            Assert.IsFalse(Dir.regenerates);
            Assert.AreEqual(0f, RegenRules.PerSecond(Dir, 100f, 60f), 1e-4);
        }

        [Test]
        public void TheTrooperTradesEvenlyWithTheSpiner()
        {
            var tr = Dir.Unit("trooper"); var sp = Thorn.Unit("spiner");
            // per unit of cost, hit points times damage per second within a fifth of each other
            float a = Value(tr), b = Value(sp);
            Assert.Less(UnityEngine.Mathf.Abs(a - b) / UnityEngine.Mathf.Max(a, b), 0.2f);
        }

        [Test]
        public void TheBastionIsCheaperThanTheBehemoth()
        {
            var b = Dir.Unit("bastion"); var h = Thorn.Unit("behemoth");
            Assert.Less(b.ore + b.flux, 225, "cheaper than round 1's 150 + 75");
            Assert.Less(b.ore + b.flux, h.ore + h.flux);
        }
    }
}

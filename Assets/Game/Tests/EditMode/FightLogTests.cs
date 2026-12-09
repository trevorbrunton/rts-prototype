using System.Collections.Generic;
using NUnit.Framework;

namespace RTS.Tests
{
    /// <summary>The self-play fight log (FightLog): finding engagements, what each one's line says, and what is left out.</summary>
    public class FightLogTests
    {
        static FightLog.Combatant U(int id, int side, float x, float z, float power, bool hot = false) =>
            new FightLog.Combatant { id = id, side = side, x = x, z = z, power = power, hot = hot };

        static readonly List<FightLog.Turret> NoTurrets = new List<FightLog.Turret>();

        [Test]
        public void AClashIsLoggedOnceItGoesQuiet()
        {
            var log = new FightLog();
            // slot 0: three units of 100; slot 1: two of 100, all in reach of each other at (50, 50)
            var units = new List<FightLog.Combatant>
            {
                U(1, 0, 48f, 50f, 100f, hot: true), U(2, 0, 47f, 51f, 100f), U(3, 0, 46f, 49f, 100f),
                U(4, 1, 52f, 50f, 100f, hot: true), U(5, 1, 53f, 50f, 100f),
                U(6, 1, 90f, 90f, 100f),   // far away: not in the fight
            };
            Assert.IsEmpty(log.Sample(10f, units, NoTurrets));
            // slot 1's two die, slot 0's first unit is hurt to half
            units = new List<FightLog.Combatant> { U(1, 0, 49f, 50f, 50f, hot: true), U(2, 0, 47f, 51f, 100f), U(3, 0, 46f, 49f, 100f), U(6, 1, 90f, 90f, 100f) };
            Assert.IsEmpty(log.Sample(11f, units, NoTurrets));
            units[0] = U(1, 0, 49f, 50f, 50f);
            Assert.IsEmpty(log.Sample(16f, units, NoTurrets), "quiet for 5 s: still open");
            var done = log.Sample(17f, units, NoTurrets);
            Assert.AreEqual(1, done.Count);
            var f = done[0];
            Assert.AreEqual(300f, f.committed[0], 1e-3f);
            Assert.AreEqual(200f, f.committed[1], 1e-3f);
            Assert.AreEqual(300f, f.first[0], 1e-3f, "all three were in reach at first contact");
            Assert.AreEqual(250f / 300f, f.ShareLeft(0), 1e-3f);
            Assert.AreEqual(0f, f.ShareLeft(1), 1e-3f);
            Assert.AreEqual(0, f.lost[0]);
            Assert.AreEqual(2, f.lost[1]);
            Assert.AreEqual(3, f.units[0]);
            Assert.AreEqual(2, f.units[1]);
            Assert.AreEqual(0, f.Winner);
            Assert.AreEqual(10f, f.start, 1e-3f);
            Assert.AreEqual(11f, f.end, 1e-3f, "ends at the last moment anyone was hurt");
            var line = f.Line(1003);
            StringAssert.StartsWith("seed=1003 t=10 dur=1 p0=300 p1=200 ", line);
            StringAssert.Contains("winner=p0", line);
            StringAssert.DoesNotContain("unfinished", line);
        }

        [Test]
        public void NoHurtUnitsNoFight()
        {
            var log = new FightLog();
            var units = new List<FightLog.Combatant> { U(1, 0, 50f, 50f, 100f), U(2, 1, 51f, 50f, 100f) };
            for (float t = 0f; t < 30f; t += 1f) Assert.IsEmpty(log.Sample(t, units, NoTurrets));
            Assert.IsEmpty(log.Flush(30f, units));
        }

        [Test]
        public void AOneSidedHitIsNotAFight()
        {
            var log = new FightLog();
            // a unit hurt by a turret or a faction power with no enemy unit near: nothing to compare
            var units = new List<FightLog.Combatant> { U(1, 0, 50f, 50f, 80f, hot: true), U(2, 1, 100f, 100f, 100f) };
            Assert.IsEmpty(log.Sample(0f, units, NoTurrets));
            units[0] = U(1, 0, 50f, 50f, 80f);
            Assert.IsEmpty(log.Sample(10f, units, NoTurrets));
        }

        [Test]
        public void TwoFightsFarApartAreLoggedApart()
        {
            var log = new FightLog();
            var units = new List<FightLog.Combatant>
            {
                U(1, 0, 20f, 20f, 100f, hot: true), U(2, 1, 22f, 20f, 100f, hot: true),
                U(3, 0, 80f, 80f, 100f, hot: true), U(4, 1, 82f, 80f, 60f, hot: true),
            };
            log.Sample(0f, units, NoTurrets);
            units = new List<FightLog.Combatant> { U(1, 0, 20f, 20f, 100f), U(2, 1, 22f, 20f, 100f), U(3, 0, 80f, 80f, 100f), U(4, 1, 82f, 80f, 60f) };
            var done = log.Sample(6f, units, NoTurrets);
            Assert.AreEqual(2, done.Count);
            Assert.AreEqual(100f, done[0].committed[1], 1e-3f, "oldest first: the fight at (20, 20)");
            Assert.AreEqual(60f, done[1].committed[1], 1e-3f);
        }

        [Test]
        public void AUnitIsInOneFightAtATime()
        {
            var log = new FightLog();
            // two fights 15 apart: further than JoinRadius from each other's centre, but a unit between them is in reach of both
            var units = new List<FightLog.Combatant>
            {
                U(1, 0, 40f, 50f, 100f, hot: true), U(2, 1, 41f, 50f, 100f, hot: true),
                U(3, 0, 55f, 50f, 100f, hot: true), U(4, 1, 56f, 50f, 100f, hot: true),
                U(5, 0, 48f, 50f, 100f),
            };
            log.Sample(0f, units, NoTurrets);
            var done = log.Flush(1f, units);
            Assert.AreEqual(2, done.Count);
            Assert.AreEqual(300f, done[0].committed[0] + done[1].committed[0], 1e-3f, "the unit between counts once");
        }

        [Test]
        public void TurretsInReachAreCountedAndFlushMarksUnfinished()
        {
            var log = new FightLog();
            var units = new List<FightLog.Combatant> { U(1, 0, 50f, 50f, 100f, hot: true), U(2, 1, 52f, 50f, 100f, hot: true) };
            var turrets = new List<FightLog.Turret>
            {
                new FightLog.Turret { side = 1, x = 55f, z = 50f, range = 7f }, new FightLog.Turret { side = 1, x = 70f, z = 50f, range = 7f },   // 19 away: reaches the edge
                new FightLog.Turret { side = 0, x = 90f, z = 90f, range = 9f }, new FightLog.Turret { side = 1, x = 80f, z = 50f, range = 7f },  // 29 away: out of reach
            };
            log.Sample(0f, units, turrets);
            var done = log.Flush(2f, units);
            Assert.AreEqual(1, done.Count);
            Assert.AreEqual(0, done[0].turrets[0]);
            Assert.AreEqual(2, done[0].turrets[1]);
            Assert.IsTrue(done[0].unfinished);
            Assert.AreEqual(-1, done[0].Winner, "both kept everything: even");
            StringAssert.Contains("winner=even", done[0].Line(1));
            StringAssert.Contains("unfinished=1", done[0].Line(1));
        }

        [Test]
        public void ALateReinforcementCountsButNotAtFirstContact()
        {
            var log = new FightLog();
            var units = new List<FightLog.Combatant> { U(1, 0, 50f, 50f, 100f, hot: true), U(2, 1, 52f, 50f, 100f, hot: true), U(3, 0, 80f, 50f, 100f) };
            log.Sample(0f, units, NoTurrets);
            units = new List<FightLog.Combatant> { U(1, 0, 50f, 50f, 100f, hot: true), U(2, 1, 52f, 50f, 100f, hot: true), U(3, 0, 55f, 50f, 100f) };
            log.Sample(0.5f, units, NoTurrets);
            var f = log.Flush(1f, units)[0];
            Assert.AreEqual(200f, f.committed[0], 1e-3f);
            Assert.AreEqual(100f, f.first[0], 1e-3f, "the reinforcement arrived after first contact");
            Assert.AreEqual(2, f.units[0]);
        }

        [Test]
        public void AUnitThatDiesBetweenSamplesStillCounts()
        {
            var log = new FightLog();
            var units = new List<FightLog.Combatant> { U(1, 0, 50f, 50f, 100f), U(2, 1, 52f, 50f, 100f), U(3, 1, 54f, 50f, 100f) };
            log.Sample(0f, units, NoTurrets);
            // the first shots land and kill unit 3 before the next sample; unit 1 has lost 20 since
            units = new List<FightLog.Combatant> { U(1, 0, 50f, 50f, 80f, hot: true), U(2, 1, 52f, 50f, 100f, hot: true) };
            log.Sample(0.5f, units, NoTurrets);
            var f = log.Flush(1f, units)[0];
            Assert.AreEqual(200f, f.committed[1], 1e-3f);
            Assert.AreEqual(200f, f.first[1], 1e-3f);
            Assert.AreEqual(1, f.lost[1]);
            Assert.AreEqual(100f, f.committed[0], 1e-3f, "power from the sample before the first hit");
            Assert.AreEqual(0.8f, f.ShareLeft(0), 1e-3f);
        }

        [Test]
        public void FightsThatMeetMerge()
        {
            var log = new FightLog();
            var units = new List<FightLog.Combatant>
            {
                U(1, 0, 30f, 50f, 100f, hot: true), U(2, 1, 31f, 50f, 100f, hot: true),
                U(3, 0, 50f, 50f, 100f, hot: true), U(4, 1, 51f, 50f, 100f, hot: true),
            };
            log.Sample(0f, units, NoTurrets);
            units = new List<FightLog.Combatant>
            {
                U(1, 0, 42f, 50f, 100f, hot: true), U(2, 1, 43f, 50f, 100f, hot: true),
                U(3, 0, 50f, 50f, 100f, hot: true), U(4, 1, 51f, 50f, 100f, hot: true),
            };
            log.Sample(0.5f, units, NoTurrets);
            var done = log.Flush(1f, units);
            Assert.AreEqual(1, done.Count);
            Assert.AreEqual(200f, done[0].committed[0], 1e-3f);
            Assert.AreEqual(200f, done[0].committed[1], 1e-3f);
            Assert.AreEqual(0f, done[0].start, 1e-3f);
        }

        [Test]
        public void AUnitThatMovesOnLeavesItsOldFight()
        {
            var log = new FightLog();
            var units = new List<FightLog.Combatant> { U(1, 0, 20f, 50f, 100f, hot: true), U(2, 1, 21f, 50f, 100f, hot: true), U(3, 1, 90f, 50f, 100f) };
            log.Sample(0f, units, NoTurrets);
            // unit 1 walks off and is hurt by unit 3 far away; unit 2 is no longer hurt
            units = new List<FightLog.Combatant> { U(1, 0, 88f, 50f, 90f, hot: true), U(2, 1, 21f, 50f, 100f), U(3, 1, 90f, 50f, 100f, hot: true) };
            log.Sample(0.5f, units, NoTurrets);
            var done = log.Sample(6f, units, NoTurrets);
            Assert.AreEqual(1, done.Count, "the first fight went quiet");
            Assert.AreEqual(20.5f, done[0].cx, 1e-3f, "its centre stayed where it was fought");
            Assert.AreEqual(1f, done[0].ShareLeft(0), 1e-3f, "the damage it took later isn't charged to the first fight");
            Assert.AreEqual(0, done[0].lost[0]);
            var rest = log.Flush(7f, units);
            Assert.AreEqual(1, rest.Count, "the second fight is its own");
            Assert.AreEqual(100f, rest[0].committed[0], 1e-3f);
            Assert.AreEqual(100f, rest[0].committed[1], 1e-3f);
        }

        [Test]
        public void AMergedLaterFightIsNotFirstContact()
        {
            var log = new FightLog();
            var units = new List<FightLog.Combatant> { U(1, 0, 30f, 50f, 100f, hot: true), U(2, 1, 31f, 50f, 100f, hot: true) };
            log.Sample(0f, units, NoTurrets);
            // a second clash starts 20 away at 2 s, then the first one moves towards it and they merge
            units = new List<FightLog.Combatant>
            {
                U(1, 0, 30f, 50f, 100f, hot: true), U(2, 1, 31f, 50f, 100f, hot: true),
                U(3, 0, 50f, 50f, 100f, hot: true), U(4, 1, 51f, 50f, 100f, hot: true),
            };
            log.Sample(2f, units, NoTurrets);
            units = new List<FightLog.Combatant>
            {
                U(1, 0, 42f, 50f, 100f, hot: true), U(2, 1, 42f, 50f, 100f, hot: true),
                U(3, 0, 50f, 50f, 100f, hot: true), U(4, 1, 51f, 50f, 100f, hot: true),
            };
            log.Sample(2.5f, units, NoTurrets);
            var done = log.Flush(3f, units);
            Assert.AreEqual(1, done.Count);
            Assert.AreEqual(200f, done[0].committed[0], 1e-3f);
            Assert.AreEqual(100f, done[0].first[0], 1e-3f, "the later clash's units weren't there at first contact");
            Assert.AreEqual(0f, done[0].start, 1e-3f);
        }

        [Test]
        public void AUnitThatComesBackAndDiesIsLostThere()
        {
            var log = new FightLog();
            var units = new List<FightLog.Combatant> { U(1, 0, 20f, 50f, 100f, hot: true), U(2, 1, 21f, 50f, 100f, hot: true), U(3, 1, 90f, 50f, 100f) };
            log.Sample(0f, units, NoTurrets);
            // unit 1 goes off to another fight, then comes back to the first and dies there
            units = new List<FightLog.Combatant> { U(1, 0, 88f, 50f, 100f, hot: true), U(2, 1, 21f, 50f, 100f, hot: true), U(3, 1, 90f, 50f, 100f, hot: true) };
            log.Sample(0.5f, units, NoTurrets);
            units = new List<FightLog.Combatant> { U(1, 0, 22f, 50f, 60f, hot: true), U(2, 1, 21f, 50f, 100f, hot: true), U(3, 1, 90f, 50f, 100f) };
            log.Sample(1f, units, NoTurrets);
            units = new List<FightLog.Combatant> { U(2, 1, 21f, 50f, 100f, hot: true), U(3, 1, 90f, 50f, 100f) };
            log.Sample(1.5f, units, NoTurrets);
            var done = log.Flush(2f, units);
            Assert.AreEqual(2, done.Count);
            var first = done[0].cx < 50f ? done[0] : done[1];
            var second = done[0].cx < 50f ? done[1] : done[0];
            Assert.AreEqual(1, first.lost[0], "it died back in the first fight");
            Assert.AreEqual(0f, first.ShareLeft(0), 1e-3f);
            Assert.AreEqual(0, second.lost[0], "it left the second fight alive");
            Assert.AreEqual(1f, second.ShareLeft(0), 1e-3f);
        }

        [Test]
        public void AOneSidedWipeBetweenSamplesIsStillAFight()
        {
            var log = new FightLog();
            var units = new List<FightLog.Combatant> { U(1, 0, 50f, 50f, 100f), U(2, 1, 52f, 50f, 100f), U(3, 1, 90f, 90f, 100f) };
            log.Sample(0f, units, NoTurrets);
            // unit 2 is killed before anyone is seen hurt; unit 3 vanishes too, but with no enemy near it
            units = new List<FightLog.Combatant> { U(1, 0, 50f, 50f, 100f) };
            log.Sample(0.5f, units, NoTurrets);
            var done = log.Flush(1f, units);
            Assert.AreEqual(1, done.Count, "only the death beside an enemy is a fight");
            Assert.AreEqual(100f, done[0].committed[0], 1e-3f);
            Assert.AreEqual(100f, done[0].committed[1], 1e-3f);
            Assert.AreEqual(1, done[0].lost[1]);
            Assert.AreEqual(0, done[0].Winner);
        }

        [Test]
        public void AUnitThatLeftThenDiedIsLostWhenItsFightsMerge()
        {
            var log = new FightLog();
            var units = new List<FightLog.Combatant>
            {
                U(1, 0, 30f, 50f, 100f, hot: true), U(2, 1, 31f, 50f, 100f, hot: true),
                U(3, 0, 50f, 50f, 100f, hot: true), U(4, 1, 51f, 50f, 100f, hot: true),
            };
            log.Sample(0f, units, NoTurrets);
            // unit 1 moves over to the second fight
            units = new List<FightLog.Combatant>
            {
                U(1, 0, 47f, 50f, 100f, hot: true), U(2, 1, 31f, 50f, 100f, hot: true),
                U(3, 0, 50f, 50f, 100f, hot: true), U(4, 1, 51f, 50f, 100f, hot: true),
            };
            log.Sample(0.5f, units, NoTurrets);
            // it dies there, and the two fights close in and merge
            units = new List<FightLog.Combatant>
            {
                U(2, 1, 40f, 50f, 100f, hot: true), U(3, 0, 50f, 50f, 100f, hot: true), U(4, 1, 51f, 50f, 100f, hot: true),
            };
            log.Sample(1f, units, NoTurrets);
            var done = log.Flush(1.5f, units);
            Assert.AreEqual(1, done.Count);
            Assert.AreEqual(1, done[0].lost[0], "it died, so it is lost, not kept as it was when it left");
            Assert.AreEqual(200f, done[0].committed[0], 1e-3f);
        }

        [Test]
        public void AUnitThatLeftTwoMergedFightsKeepsWhatItHadWhenItLeftTheLaterOne()
        {
            var log = new FightLog();
            // three clashes far apart: A at x=10, B at x=40, C at x=70
            var units = new List<FightLog.Combatant>
            {
                U(1, 0, 10f, 50f, 100f, hot: true), U(2, 1, 11f, 50f, 100f, hot: true), U(5, 0, 9f, 50f, 100f, hot: true),
                U(3, 0, 40f, 50f, 100f, hot: true), U(4, 1, 41f, 50f, 100f, hot: true),
                U(6, 1, 70f, 50f, 100f, hot: true), U(7, 0, 71f, 50f, 100f, hot: true),
            };
            log.Sample(0f, units, NoTurrets);
            // unit 1 leaves A for B whole, is hurt to 60 in B, then leaves B for C
            units[0] = U(1, 0, 39f, 50f, 100f, hot: true);
            log.Sample(0.5f, units, NoTurrets);
            units[0] = U(1, 0, 39f, 50f, 60f, hot: true);
            log.Sample(1f, units, NoTurrets);
            units[0] = U(1, 0, 69f, 50f, 60f, hot: true);
            units[1] = U(2, 1, 21f, 50f, 100f, hot: true); units[2] = U(5, 0, 20f, 50f, 100f, hot: true);
            log.Sample(1.5f, units, NoTurrets);
            // A walks over to B and they merge, with unit 1 still away in C
            units[1] = U(2, 1, 31f, 50f, 100f, hot: true); units[2] = U(5, 0, 30f, 50f, 100f, hot: true);
            log.Sample(2f, units, NoTurrets);
            var done = log.Flush(2.5f, units);
            Assert.AreEqual(2, done.Count);
            var ab = done[0].cx < 55f ? done[0] : done[1];
            Assert.AreEqual(300f, ab.committed[0], 1e-3f);
            Assert.AreEqual(260f / 300f, ab.ShareLeft(0), 1e-3f, "it kept 60 when it left B, the later of its two departures");
            Assert.AreEqual(0, ab.lost[0]);
        }

        [Test]
        public void FirstContactSurvivesAMergeOfFightsThatStartedTogether()
        {
            var log = new FightLog();
            // A at x=10 and B at x=40 start at the same moment
            var units = new List<FightLog.Combatant>
            {
                U(1, 0, 10f, 50f, 100f, hot: true), U(2, 1, 11f, 50f, 100f, hot: true),
                U(3, 0, 40f, 50f, 100f, hot: true), U(4, 1, 41f, 50f, 100f, hot: true),
            };
            log.Sample(0f, units, NoTurrets);
            // unit 3 was at first contact in B, then moves to A (where it is a late arrival)
            units[2] = U(3, 0, 12f, 50f, 100f, hot: true);
            log.Sample(0.5f, units, NoTurrets);
            units[0] = U(1, 0, 20f, 50f, 100f, hot: true); units[1] = U(2, 1, 21f, 50f, 100f, hot: true); units[2] = U(3, 0, 20f, 50f, 100f, hot: true);
            log.Sample(1f, units, NoTurrets);
            units[0] = U(1, 0, 30f, 50f, 100f, hot: true); units[1] = U(2, 1, 31f, 50f, 100f, hot: true); units[2] = U(3, 0, 30f, 50f, 100f, hot: true);
            log.Sample(1.5f, units, NoTurrets);
            var done = log.Flush(2f, units);
            Assert.AreEqual(1, done.Count, "A and B merged");
            Assert.AreEqual(0f, done[0].start, 1e-3f);
            Assert.AreEqual(200f, done[0].first[0], 1e-3f, "unit 3 was there at the merged fight's first contact, in B");
        }

        [Test]
        public void FirstContactPowerSurvivesAMergeWhenTheUnitWasHurtBeforeItMoved()
        {
            var log = new FightLog();
            var units = new List<FightLog.Combatant>
            {
                U(1, 0, 10f, 50f, 100f, hot: true), U(2, 1, 11f, 50f, 100f, hot: true),
                U(3, 0, 40f, 50f, 100f, hot: true), U(4, 1, 41f, 50f, 100f, hot: true),
            };
            log.Sample(0f, units, NoTurrets);
            // unit 3 is hurt to 60 in B, then moves to A, where it joins at 60
            units[2] = U(3, 0, 40f, 50f, 60f, hot: true);
            log.Sample(0.5f, units, NoTurrets);
            units[2] = U(3, 0, 12f, 50f, 60f, hot: true);
            log.Sample(1f, units, NoTurrets);
            units[0] = U(1, 0, 20f, 50f, 100f, hot: true); units[1] = U(2, 1, 21f, 50f, 100f, hot: true); units[2] = U(3, 0, 20f, 50f, 60f, hot: true);
            log.Sample(1.5f, units, NoTurrets);
            units[0] = U(1, 0, 30f, 50f, 100f, hot: true); units[1] = U(2, 1, 31f, 50f, 100f, hot: true); units[2] = U(3, 0, 30f, 50f, 60f, hot: true);
            log.Sample(2f, units, NoTurrets);
            var done = log.Flush(2.5f, units);
            Assert.AreEqual(1, done.Count, "A and B merged");
            Assert.AreEqual(200f, done[0].first[0], 1e-3f, "unit 3 counts with the 100 it had at first contact");
            Assert.AreEqual(200f, done[0].committed[0], 1e-3f);
            Assert.AreEqual(160f / 200f, done[0].ShareLeft(0), 1e-3f);
        }
    }
}

using NUnit.Framework;
using RTS;

namespace RTS.Tests
{
    public class GauntletTests
    {
        [Test]
        public void TheSameSeedMakesTheSameMap()
        {
            var a = Gauntlet.NewRun(42, 0, 1);
            var b = Gauntlet.NewRun(42, 0, 1);
            Assert.AreEqual(Gauntlet.ToJson(a), Gauntlet.ToJson(b));
            Assert.AreEqual(GauntletRun.Steps * 2, a.nodes.Count);
        }

        [Test]
        public void TheMapStartsWithAFightAndEndsOnTheElite()
        {
            for (int seed = 0; seed < 200; seed++)
            {
                var r = Gauntlet.NewRun(seed, 0, 1);
                Assert.IsTrue(r.Node(0, 0).IsFight && r.Node(0, 1).IsFight, "seed " + seed + ": the first step is a fight");
                Assert.IsFalse(r.Node(0, 0).HasTwist || r.Node(0, 1).HasTwist, "seed " + seed + ": no twist on the first fight");
                Assert.AreEqual(GauntletNodeKind.Elite, r.Node(GauntletRun.Steps - 1, 0).kind);
                for (int col = 0; col < GauntletRun.Steps; col++)
                {
                    Assert.IsFalse(r.Node(col, 0).kind == GauntletNodeKind.Rest && r.Node(col, 1).kind == GauntletNodeKind.Rest, "seed " + seed + ": never two rests side by side");
                    for (int lane = 0; lane < 2; lane++)
                    {
                        var n = r.Node(col, lane);
                        if (n.kind == GauntletNodeKind.Holdout) Assert.That(n.waves, Is.InRange(3, 5), "short holdouts");
                        if (n.kind == GauntletNodeKind.Skirmish && n.HasTwist)
                            Assert.That(n.Twist, Is.Not.EqualTo(Mutator.SwarmTide).And.Not.EqualTo(Mutator.ShortFuse), "wave twists only on holdouts");
                    }
                }
            }
        }

        [Test]
        public void AWinOffersThreeNewBoons()
        {
            var r = Gauntlet.NewRun(7, 0, 1);
            Assert.IsTrue(Gauntlet.Choose(r, 0, out var n) && n.IsFight);
            Gauntlet.FightOver(r, 0, true);
            Assert.AreEqual(1, r.step);
            Assert.AreEqual(3, r.offer.Count);
            Assert.AreEqual(3, new System.Collections.Generic.HashSet<Boon>(r.offer).Count, "three different boons");
            Assert.IsFalse(Gauntlet.Choose(r, 0, out _), "pick a boon (or skip) before going on");
            Assert.IsTrue(Gauntlet.Take(r, 0, -1, out _));
            Assert.AreEqual(1, r.boons.Count);
            Assert.IsFalse(Gauntlet.Offer(r).Contains(r.boons[0]), "a held boon isn't offered again");

        }

        [Test]
        public void ALossEndsTheRun()
        {
            var r = Gauntlet.NewRun(3, 1, 2);
            Gauntlet.Choose(r, 1, out _);
            Gauntlet.FightOver(r, 1, false);
            Assert.IsTrue(r.over && !r.won && r.Finished);
            Assert.IsFalse(Gauntlet.Choose(r, 0, out _));
        }

        [Test]
        public void ARestOffersBoonsAndClearsTheStep()
        {
            GauntletRun r = null; int col = -1, lane = -1;
            for (int seed = 0; seed < 100 && col < 0; seed++)
            {
                r = Gauntlet.NewRun(seed, 0, 1);
                for (int c = 1; c < GauntletRun.Steps && col < 0; c++)
                    for (int l = 0; l < 2; l++) if (r.Node(c, l).kind == GauntletNodeKind.Rest) { col = c; lane = l; break; }
            }
            Assert.GreaterOrEqual(col, 1, "some map has a rest");
            r.step = col;
            Assert.IsTrue(Gauntlet.Choose(r, lane, out var n) && !n.IsFight);
            Assert.AreEqual(col + 1, r.step);
            Assert.AreEqual(3, r.offer.Count);
        }

        [Test]
        public void AFourthBoonReplacesOne()
        {
            var r = Gauntlet.NewRun(11, 0, 1);
            r.boons.AddRange(new[] { Boon.DeepSeams, Boon.Plating, Boon.Muster });
            r.offer = Gauntlet.Offer(r);
            Assert.IsFalse(Gauntlet.Take(r, 0, -1, out var why), "three held: one must go");
            Assert.IsNotNull(why);
            var picked = r.offer[0];
            Assert.IsTrue(Gauntlet.Take(r, 0, 1, out _));
            Assert.AreEqual(GauntletRun.MaxBoons, r.boons.Count);
            Assert.AreEqual(picked, r.boons[1]);
            Assert.IsFalse(r.Has(Boon.Plating));
        }

        [Test]
        public void ClearingTheEliteWinsTheRun()
        {
            var r = Gauntlet.NewRun(5, 0, 1);
            r.step = GauntletRun.Steps - 1;
            Assert.IsTrue(Gauntlet.Choose(r, 0, out var n) && n.kind == GauntletNodeKind.Elite);
            Gauntlet.FightOver(r, 0, true);
            Assert.IsTrue(r.over && r.won);
            Assert.AreEqual(0, r.offer.Count, "nothing to pick after the last fight");
        }

        [Test]
        public void BoonsAreSmallEdges()
        {
            var r = new GauntletRun();
            Assert.AreEqual(1f, Gauntlet.GatherScale(r));
            r.boons.AddRange(new[] { Boon.DeepSeams, Boon.Plating, Boon.KeenEyes });
            Assert.AreEqual(1.1f, Gauntlet.GatherScale(r), 1e-5);
            Assert.AreEqual(1.1f, Gauntlet.HealthScale(r), 1e-5);
            Assert.AreEqual(1.15f, Gauntlet.VisionScale(r), 1e-5);
            Assert.AreEqual(0, Gauntlet.ExtraOre(r));
            Assert.AreEqual(1f, Gauntlet.HealthScale(null));
        }

        [Test]
        public void ARunSurvivesJsonAndBadFilesAreRefused()
        {
            var r = Gauntlet.NewRun(9, 2, 0);
            Gauntlet.Choose(r, 0, out _);
            Gauntlet.FightOver(r, 0, true);
            Gauntlet.Take(r, 2, -1, out _);
            var back = Gauntlet.FromJson(Gauntlet.ToJson(r), out var err);
            Assert.IsNull(err);
            Assert.AreEqual(Gauntlet.ToJson(r), Gauntlet.ToJson(back));
            Assert.IsNull(Gauntlet.FromJson("", out err)); Assert.IsNotNull(err);
            Assert.IsNull(Gauntlet.FromJson("{\"version\":1}", out err)); Assert.IsNotNull(err);
            Assert.IsNull(Gauntlet.FromJson("{nope", out err)); Assert.IsNotNull(err);
            var newer = Gauntlet.ToJson(r).Replace("\"version\":1", "\"version\":2");
            Assert.IsNull(Gauntlet.FromJson(newer, out err)); Assert.IsNotNull(err);
        }

        [Test]
        public void ADamagedRunIsTidiedOrRefused()
        {
            var r = Gauntlet.NewRun(9, 0, 1);
            r.step = 2;
            r.boons.AddRange(new[] { Boon.Plating, Boon.Plating, Boon.Muster, Boon.WarChest, Boon.KeenEyes });
            r.offer.AddRange(new[] { Boon.Muster, Boon.DeepSeams });
            r.path.AddRange(new[] { 0, 1, 1, 0 });
            var back = Gauntlet.FromJson(Gauntlet.ToJson(r), out var err);
            Assert.IsNull(err);
            CollectionAssert.AreEqual(new[] { Boon.Plating, Boon.Muster, Boon.WarChest }, back.boons, "no doubles, three at most");
            CollectionAssert.AreEqual(new[] { Boon.DeepSeams }, back.offer, "a held boon isn't on offer");
            Assert.AreEqual(2, back.path.Count, "one pick per cleared step");

            r = Gauntlet.NewRun(9, 0, 1);
            r.playerFaction = 99;
            Assert.IsNull(Gauntlet.FromJson(Gauntlet.ToJson(r), out err), "unknown faction");
            Assert.IsNotNull(err);
        }

        [Test]
        public void AFightMarkIsClearedWhenItEnds()
        {
            var r = Gauntlet.NewRun(4, 0, 1);
            Gauntlet.Choose(r, 0, out _);
            r.fighting = 0;
            var back = Gauntlet.FromJson(Gauntlet.ToJson(r), out _);
            Assert.AreEqual(0, back.fighting, "kept on disk while the fight runs");
            Gauntlet.FightOver(r, 0, true);
            Assert.AreEqual(-1, r.fighting);
        }
    }
}

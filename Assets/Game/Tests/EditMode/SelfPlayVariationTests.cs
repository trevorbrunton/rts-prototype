using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace RTS.Tests
{
    /// <summary>
    /// Self-play perturbations (domain randomisation) and runtime tuning overrides, used by tools/tune and
    /// tools/selfplay.sh: everything is drawn from the match seed, so a tweak and its baseline meet the same variations.
    /// </summary>
    public class SelfPlayVariationTests
    {
        // ---------- Which perturbations ----------

        [Test]
        public void PerturbPresetsAndListsParse()
        {
            Assert.AreEqual(PerturbKind.None, PerturbKinds.Parse(null));
            Assert.AreEqual(PerturbKind.None, PerturbKinds.Parse("off"));
            var eval = PerturbKinds.Parse("eval");
            Assert.IsTrue((eval & PerturbKind.Map) != 0 && (eval & PerturbKind.Noise) != 0 && (eval & PerturbKind.Personality) != 0);
            Assert.AreEqual(PerturbKind.None, eval & PerturbKind.Jitter, "stat jitter is for training only");
            Assert.AreEqual(PerturbKind.None, eval & PerturbKind.Events, "events change the game; off when evaluating");
            var train = PerturbKinds.Parse("train");
            Assert.AreEqual(eval | PerturbKind.Jitter | PerturbKind.Events, train);
            Assert.AreEqual(PerturbKind.Map | PerturbKind.Starts, PerturbKinds.Parse("map,starts"));
            Assert.Throws<System.ArgumentException>(() => PerturbKinds.Parse("map,nonsense"));
        }

        [Test]
        public void NoPerturbationMeansTheClassicMatch()
        {
            var v = MatchVariation.Sample(PerturbKind.None, 1234);
            Assert.IsFalse(v.swapStarts);
            Assert.AreEqual(50f, v.startOre[0]); Assert.AreEqual(50f, v.startOre[1]);
            Assert.IsFalse(v.noise[0].Active || v.noise[1].Active);
            Assert.AreEqual(0, v.buildOrder[0]); Assert.AreEqual(0, v.buildOrder[1]);
            Assert.IsTrue(v.personality[0].IsNeutral && v.personality[1].IsNeutral);
            Assert.AreEqual(0, v.events.Count);
            foreach (var s in v.siteOreScale) Assert.AreEqual(1f, s);
            Assert.AreEqual("none", v.Describe());
        }

        [Test]
        public void SameSeedSameVariationDifferentSeedsDiffer()
        {
            var a = MatchVariation.Sample(PerturbKinds.Parse("train"), 77);
            var b = MatchVariation.Sample(PerturbKinds.Parse("train"), 77);
            Assert.AreEqual(a.Describe(), b.Describe());
            var seen = new HashSet<string>();
            for (int s = 0; s < 20; s++) seen.Add(MatchVariation.Sample(PerturbKinds.Parse("train"), s).Describe());
            Assert.Greater(seen.Count, 15);
        }

        [Test]
        public void TurningOnePerturbationOffLeavesTheOthersAsTheyWere()
        {
            // each part has its own random stream, so adding events doesn't reshuffle the opponents' noise
            var eval = MatchVariation.Sample(PerturbKinds.Parse("eval"), 42);
            var train = MatchVariation.Sample(PerturbKinds.Parse("train"), 42);
            Assert.AreEqual(eval.swapStarts, train.swapStarts);
            Assert.AreEqual(eval.noise[1].misclickChance, train.noise[1].misclickChance);
            Assert.AreEqual(eval.personality[0].aggression, train.personality[0].aggression);
            Assert.AreEqual(eval.buildOrder[1], train.buildOrder[1]);
        }

        [Test]
        public void StartsSwapAboutHalfTheTime()
        {
            int swapped = 0;
            for (int s = 0; s < 400; s++) if (MatchVariation.Sample(PerturbKind.Starts, s).swapStarts) swapped++;
            Assert.That(swapped, Is.InRange(160, 240));
        }

        [Test]
        public void ResourceJitterIsSmallAndSymmetricPerSitePair()
        {
            for (int s = 0; s < 50; s++)
            {
                var v = MatchVariation.Sample(PerturbKind.Resources, s);
                Assert.That(v.startOre[0], Is.InRange(30f, 90f));
                Assert.That(v.startOre[1], Is.InRange(30f, 90f));
                Assert.That(v.siteOreScale[0], Is.InRange(0.9f, 1.1f), "main bases move least");
                for (int i = 1; i < v.siteOreScale.Length; i++) Assert.That(v.siteOreScale[i], Is.InRange(0.75f, 1.25f));
                // site i is the pair (2i, 2i+1): both sides' copies get the same factor
                Assert.AreEqual(v.siteOreScale[1], v.OreScaleForSite(2));
                Assert.AreEqual(v.siteOreScale[1], v.OreScaleForSite(3));
            }
        }

        // ---------- Map: extra rocks ----------

        static bool[,] OpenMap(int w, int h) => new bool[w, h];

        [Test]
        public void ExtraRocksAreMirroredClearOfSitesAndKeepTheMapConnected()
        {
            int w = 120, h = 120;
            var sites = new List<Vector2Int> { new Vector2Int(14, 14), new Vector2Int(w - 18, h - 18), new Vector2Int(14, 56), new Vector2Int(w - 18, h - 60) };
            var blocked = OpenMap(w, h);
            // a wall with one gap: a rock in the gap would cut the map in two
            for (int y = 0; y < h; y++) if (y < 58 || y > 62) blocked[60, y] = true;
            for (int s = 0; s < 30; s++)
            {
                var rng = new System.Random(s);
                var rocks = MapVariation.PickRocks(rng, w, h, (x, y) => blocked[x, y], sites, 4);
                var grid = (bool[,])blocked.Clone();
                foreach (var r in rocks)
                {
                    var m = MapVariation.Mirror(r, w, h);
                    foreach (var site in sites)
                    {
                        var c = new Vector2(site.x + 2, site.y + 2);
                        Assert.Greater(Vector2.Distance(c, r.center), MapVariation.SiteClearance - 0.01f);
                        Assert.Greater(Vector2.Distance(c, m.center), MapVariation.SiteClearance - 0.01f);
                    }
                    MapVariation.Fill(grid, r); MapVariation.Fill(grid, m);
                }
                Assert.IsTrue(MapVariation.Connected(grid, sites), "seed " + s);
            }
        }

        [Test]
        public void RocksArePlacedWhenTheMainBasesStandOnTheirSites()
        {
            // in a real match each main base's 4x4 footprint fills its site, so the site's own cells are blocked
            int w = 120, h = 120;
            var sites = new List<Vector2Int> { new Vector2Int(14, 14), new Vector2Int(w - 18, h - 18), new Vector2Int(14, 56), new Vector2Int(w - 18, h - 60) };
            var blocked = OpenMap(w, h);
            MapVariation.Fill(blocked, new RectInt(sites[0].x, sites[0].y, 4, 4));
            MapVariation.Fill(blocked, new RectInt(sites[1].x, sites[1].y, 4, 4));
            Assert.IsTrue(MapVariation.Connected(blocked, sites));
            int placed = 0;
            for (int s = 0; s < 10; s++) placed += MapVariation.PickRocks(new System.Random(s), w, h, (x, y) => blocked[x, y], sites, 4).Count;
            Assert.Greater(placed, 20);
            // a site walled in all round is cut off
            var walled = (bool[,])blocked.Clone();
            MapVariation.Fill(walled, new RectInt(sites[2].x - 3, sites[2].y - 3, 10, 10));
            Assert.IsFalse(MapVariation.Connected(walled, sites));
        }

        [Test]
        public void MirrorIsThePointReflectionTheMapUses()
        {
            var r = MapVariation.Mirror(new RectInt(30, 70, 8, 6), 120, 120);
            Assert.AreEqual(new RectInt(82, 44, 8, 6), r);
        }

        // ---------- Opponent noise ----------

        [Test]
        public void NoiseIsOffByDefaultAndBoundedWhenSampled()
        {
            Assert.IsFalse(default(OpponentNoise).Active);
            for (int s = 0; s < 50; s++)
            {
                var n = OpponentNoise.Sample(new System.Random(s));
                Assert.IsTrue(n.Active);
                Assert.That(n.reactionDelay, Is.InRange(0f, OpponentNoise.MaxReactionDelay));
                Assert.That(n.misclickChance, Is.InRange(0f, 0.25f));
                Assert.That(n.microLapse, Is.InRange(0f, 0.4f));
                Assert.That(n.workerLapse, Is.InRange(0f, 0.3f));
            }
        }

        [Test]
        public void MisclicksLandNearTheTarget()
        {
            var n = new OpponentNoise { misclickChance = 1f, misclickRadius = 4f };
            var rng = new System.Random(3);
            var p = new Vector3(50, 0, 50);
            bool moved = false;
            for (int i = 0; i < 50; i++)
            {
                var q = n.Misclick(rng, p);
                Assert.LessOrEqual(Vector3.Distance(p, q), 4.001f);
                Assert.AreEqual(0f, q.y);
                if (q != p) moved = true;
            }
            Assert.IsTrue(moved);
            var none = default(OpponentNoise);
            Assert.AreEqual(p, none.Misclick(rng, p));
        }

        // ---------- Build orders and personality ----------

        [Test]
        public void EveryBuildOrderIsValidAndStandardChangesNothing()
        {
            var before = AIProfile.For(Difficulty.Normal);
            var std = AIProfile.For(Difficulty.Normal);
            BuildOrderPool.Apply(std, 0);
            Assert.AreEqual(before.expandAfter, std.expandAfter);
            Assert.AreEqual(before.barracksAtWorkers, std.barracksAtWorkers);
            Assert.AreEqual(before.firstAttackTime, std.firstAttackTime);
            for (int i = 1; i < BuildOrderPool.Names.Length; i++)
            {
                foreach (var d in new[] { Difficulty.Easy, Difficulty.Normal, Difficulty.Hard })
                {
                    var p = AIProfile.For(d);
                    BuildOrderPool.Apply(p, i);
                    Assert.GreaterOrEqual(p.barracksAtWorkers, 6, BuildOrderPool.Names[i]);
                    Assert.GreaterOrEqual(p.maxBarracks, 1);
                    Assert.Greater(p.firstAttackTime, 60f);
                    Assert.GreaterOrEqual(p.turretsPerBase, 0);
                }
            }
            var fe = AIProfile.For(Difficulty.Normal);
            BuildOrderPool.Apply(fe, System.Array.IndexOf(BuildOrderPool.Names, "fast-expand"));
            Assert.Less(fe.expandAfter, before.expandAfter);
        }

        [Test]
        public void PersonalityDialsPushTheProfileTheRightWay()
        {
            var basis = AIProfile.For(Difficulty.Normal);
            var aggressive = AIProfile.For(Difficulty.Normal);
            new Personality(1f, 0f, 0f).Apply(aggressive);
            Assert.Less(aggressive.firstAttackTime, basis.firstAttackTime);
            Assert.Less(aggressive.moveOutSupply, basis.moveOutSupply);

            var risky = AIProfile.For(Difficulty.Normal);
            new Personality(0f, 1f, 0f).Apply(risky);
            Assert.Less(risky.attackPowerRatio, basis.attackPowerRatio);
            Assert.Less(risky.retreatRatio, basis.retreatRatio);

            var patient = AIProfile.For(Difficulty.Normal);
            new Personality(0f, 0f, 1f).Apply(patient);
            Assert.Greater(patient.idleMoveOut, basis.idleMoveOut);
            Assert.Greater(patient.attackCooldown, basis.attackCooldown);

            var neutral = AIProfile.For(Difficulty.Normal);
            new Personality(0f, 0f, 0f).Apply(neutral);
            Assert.AreEqual(basis.firstAttackTime, neutral.firstAttackTime);
            Assert.AreEqual(basis.attackPowerRatio, neutral.attackPowerRatio);
        }

        [Test]
        public void PersonalityParsesAndClamps()
        {
            Assert.IsTrue(Personality.TryParse("0.5,-1,2", out var p));
            Assert.AreEqual(0.5f, p.aggression); Assert.AreEqual(-1f, p.risk); Assert.AreEqual(1f, p.patience);
            Assert.IsFalse(Personality.TryParse("1,2", out _));
            Assert.IsFalse(Personality.TryParse("0,NaN,0", out _));
            Assert.IsFalse(Personality.TryParse("Infinity,0,0", out _));
        }

        // ---------- Stat jitter ----------

        [Test]
        public void StatJitterStaysWithinFivePercentAndRestoresExactly()
        {
            var factions = Factions.All;
            var picket = factions[0].Unit("picket");
            float hp = picket.hp, dmg = picket.damage; int ore = picket.ore;
            var before = new Dictionary<UnitDef, float>();
            foreach (var f in factions) foreach (var u in f.units.Values) before[u] = u.hp;
            var undo = StatJitter.Apply(factions, new System.Random(9), 0.05f);
            int changed = 0;
            foreach (var kv in before) if (kv.Key.hp != kv.Value) changed++;
            Assert.That(picket.hp, Is.InRange(hp * 0.95f - 0.001f, hp * 1.05f + 0.001f));
            Assert.That(picket.damage, Is.InRange(dmg * 0.95f - 0.001f, dmg * 1.05f + 0.001f));
            Assert.That(picket.ore, Is.InRange(Mathf.FloorToInt(ore * 0.95f), Mathf.CeilToInt(ore * 1.05f)));
            Assert.Greater(changed, before.Count / 2, "most units' health moved");
            undo.Restore();
            Assert.AreEqual(hp, picket.hp); Assert.AreEqual(dmg, picket.damage); Assert.AreEqual(ore, picket.ore);
        }

        // ---------- Events ----------

        [Test]
        public void EventsScheduleInTheMidGameAndParseAsMutators()
        {
            for (int s = 0; s < 50; s++)
            {
                var list = MatchEvents.Schedule(new System.Random(s));
                Assert.LessOrEqual(list.Count, 2);
                foreach (var e in list) Assert.That(e.time, Is.InRange(MatchEvents.Earliest, MatchEvents.Latest));
                for (int i = 1; i < list.Count; i++) Assert.LessOrEqual(list[i - 1].time, list[i].time);
            }
            var forced = MatchEvents.Parse("windfall@0,depletion@600");
            Assert.AreEqual(2, forced.Count);
            Assert.AreEqual(MatchEventKind.Windfall, forced[0].kind); Assert.AreEqual(0f, forced[0].time);
            Assert.AreEqual(MatchEventKind.Depletion, forced[1].kind); Assert.AreEqual(600f, forced[1].time);
            Assert.Throws<System.ArgumentException>(() => MatchEvents.Parse("meteor@10"));
            Assert.Throws<System.ArgumentException>(() => MatchEvents.Parse("99@10"), "numbers are not event kinds");
            Assert.Throws<System.ArgumentException>(() => MatchEvents.Parse("1@10"));
            Assert.Throws<System.ArgumentException>(() => MatchEvents.Parse("windfall@NaN"));
        }

        // ---------- Tuning overrides ----------

        [Test]
        public void TuningParsesSetsAndScales()
        {
            var t = TuningOverrides.Parse("# comment\ndrift.deckhand.hp = 30\n drift.salvageShare*=0.5\n\nai.normal.attackPowerRatio=1.1\nslot0.firstAttackTime=120\n");
            Assert.AreEqual(4, t.Count);
            Assert.AreEqual("drift.deckhand.hp", t[0].key); Assert.IsFalse(t[0].scale); Assert.AreEqual(30f, t[0].value);
            Assert.IsTrue(t[1].scale); Assert.AreEqual(0.5f, t[1].value);
            Assert.Throws<System.FormatException>(() => TuningOverrides.Parse("drift.deckhand.hp 30"));
            Assert.Throws<System.FormatException>(() => TuningOverrides.Parse("ai.all.thinkInterval = NaN"));
            Assert.Throws<System.FormatException>(() => TuningOverrides.Parse("drift.deckhand.hp *= Infinity"));
        }

        [Test]
        public void TuningChangesDefsAndUndoes()
        {
            var deck = Factions.Drift.Unit("deckhand");
            float hp = deck.hp; float share = Factions.Drift.salvageShare; int ore = deck.ore;
            var undo = TuningOverrides.ApplyToDefs(TuningOverrides.Parse("drift.deckhand.hp=31\ndrift.salvageShare*=0.5\ndrift.deckhand.ore*=1.1"));
            Assert.AreEqual(31f, deck.hp);
            Assert.AreEqual(share * 0.5f, Factions.Drift.salvageShare, 1e-5f);
            Assert.AreEqual(Mathf.RoundToInt(ore * 1.1f), deck.ore, "ints round");
            undo.Restore();
            Assert.AreEqual(hp, deck.hp); Assert.AreEqual(share, Factions.Drift.salvageShare); Assert.AreEqual(ore, deck.ore);
        }

        [Test]
        public void TuningRejectsUnknownKeys()
        {
            Assert.Throws<System.ArgumentException>(() => TuningOverrides.ApplyToDefs(TuningOverrides.Parse("drift.deckhand.nonsense=1")));
            Assert.Throws<System.ArgumentException>(() => TuningOverrides.ApplyToDefs(TuningOverrides.Parse("nofaction.hp=1")));
            Assert.Throws<System.ArgumentException>(() => TuningOverrides.Validate(TuningOverrides.Parse("ai.normal.nonsense=1")));
            Assert.DoesNotThrow(() => TuningOverrides.Validate(TuningOverrides.Parse("ai.all.retreatRatio=0.6\nslot1.harass=1\ncompact.picket.damage=6")));
        }

        [Test]
        public void TuningAppliesToTheRightProfiles()
        {
            var t = TuningOverrides.Parse("ai.normal.attackPowerRatio=1.0\nai.all.retreatRatio*=0.5\nslot1.firstAttackTime=100\nslot1.harass=1");
            var n0 = AIProfile.For(Difficulty.Normal); TuningOverrides.ApplyToProfile(n0, 0, t);
            var h1 = AIProfile.For(Difficulty.Hard); TuningOverrides.ApplyToProfile(h1, 1, t);
            Assert.AreEqual(1.0f, n0.attackPowerRatio);
            Assert.AreEqual(AIProfile.For(Difficulty.Normal).retreatRatio * 0.5f, n0.retreatRatio, 1e-5f);
            Assert.AreEqual(AIProfile.For(Difficulty.Normal).firstAttackTime, n0.firstAttackTime, "slot1 only");
            Assert.AreEqual(AIProfile.For(Difficulty.Hard).attackPowerRatio, h1.attackPowerRatio, "normal only");
            Assert.AreEqual(100f, h1.firstAttackTime);
            Assert.IsTrue(h1.harass);
        }

        [Test]
        public void SlotOverridesCanBeAppliedApartFromSharedOnes()
        {
            // self-play applies shared ai.* lines, then the opening and personality, then slot lines last, so an
            // exploit build is played as written
            var t = TuningOverrides.Parse("ai.normal.firstAttackTime=200\nslot0.firstAttackTime=90\nslot0.harass=1");
            var shared = AIProfile.For(Difficulty.Normal); TuningOverrides.ApplyToProfile(shared, 0, t, TuningScope.Shared);
            Assert.AreEqual(200f, shared.firstAttackTime); Assert.IsFalse(shared.harass);
            BuildOrderPool.Apply(shared, System.Array.IndexOf(BuildOrderPool.Names, "turtle"));
            TuningOverrides.ApplyToProfile(shared, 0, t, TuningScope.Slot);
            Assert.AreEqual(90f, shared.firstAttackTime); Assert.IsTrue(shared.harass);

            // seatN.* is one seat's change in the shared position (AI head-to-head screens: tested as it will be accepted)
            var s = TuningOverrides.Parse("seat1.firstAttackTime=150");
            Assert.DoesNotThrow(() => TuningOverrides.Validate(s));
            var p1 = AIProfile.For(Difficulty.Normal); TuningOverrides.ApplyToProfile(p1, 1, s, TuningScope.Shared);
            var p0 = AIProfile.For(Difficulty.Normal); TuningOverrides.ApplyToProfile(p0, 0, s, TuningScope.Shared);
            var late = AIProfile.For(Difficulty.Normal); TuningOverrides.ApplyToProfile(late, 1, s, TuningScope.Slot);
            Assert.AreEqual(150f, p1.firstAttackTime);
            Assert.AreEqual(AIProfile.For(Difficulty.Normal).firstAttackTime, p0.firstAttackTime);
            Assert.AreEqual(AIProfile.For(Difficulty.Normal).firstAttackTime, late.firstAttackTime);
        }

        [Test]
        public void CatalogListsEveryTunableNumberOnce()
        {
            var lines = TuningOverrides.Catalog();
            var keys = new HashSet<string>();
            foreach (var l in lines) Assert.IsTrue(keys.Add(l.Substring(0, l.IndexOf('='))), l);
            Assert.IsTrue(keys.Contains("drift.deckhand.hp"));
            Assert.IsTrue(keys.Contains("drift.salvageShare"));
            Assert.IsTrue(keys.Contains("compact.redoubt.range"));
            Assert.IsTrue(keys.Contains("ai.normal.attackPowerRatio"));
            Assert.IsFalse(keys.Contains("drift.deckhand.id"), "only numbers and switches");
            // every catalogue key is accepted
            Assert.DoesNotThrow(() => TuningOverrides.Validate(TuningOverrides.Parse(string.Join("\n", lines))));
        }

        [Test]
        public void RivalLinesTuneACopyOfOneSeatsRival()
        {
            var r = Rivals.Rhee;
            float hold = r.holdBar, greed = r.greed, from = r.edge.from;
            var t = TuningOverrides.Parse("rival0.holdBar=0.7\nrival0.edge.from*=0.5\nrival1.greed=-0.2");
            Assert.DoesNotThrow(() => TuningOverrides.Validate(t));
            var undo = TuningOverrides.ApplyToDefs(t);   // rival lines are not faction numbers: skipped, not refused
            undo.Restore();
            var a = TuningOverrides.ApplyToRival(r, 0, t);
            var b = TuningOverrides.ApplyToRival(r, 1, t);
            Assert.AreNotSame(r, a); Assert.AreNotSame(r, b); Assert.AreNotSame(a, b);
            Assert.AreEqual("rhee", a.id);
            Assert.AreEqual(0.7f, a.holdBar); Assert.AreEqual(from * 0.5f, a.edge.from, 1e-6f); Assert.AreEqual(greed, a.greed);
            Assert.AreEqual(-0.2f, b.greed); Assert.AreEqual(hold, b.holdBar);
            Assert.AreEqual(r.edge.to, a.edge.to, "the rest of the curve is kept");
            // the shared rival is untouched, and a seat without lines keeps it as it is
            Assert.AreEqual(hold, r.holdBar); Assert.AreEqual(greed, r.greed); Assert.AreEqual(from, r.edge.from);
            Assert.AreSame(r, TuningOverrides.ApplyToRival(r, 0, TuningOverrides.Parse("rival1.greed=0")));
            Assert.IsNull(TuningOverrides.ApplyToRival(null, 0, TuningOverrides.Parse("ai.all.retreatRatio=0.5")));
        }

        [Test]
        public void RivalLinesRefuseWhatTheyCannotSet()
        {
            Assert.Throws<System.ArgumentException>(() => TuningOverrides.Validate(TuningOverrides.Parse("rival0.nonsense=1")));
            Assert.Throws<System.ArgumentException>(() => TuningOverrides.Validate(TuningOverrides.Parse("rival0.edge.nonsense=1")));
            Assert.Throws<System.ArgumentException>(() => TuningOverrides.Validate(TuningOverrides.Parse("rival0.edge=1")), "a curve takes a part");
            Assert.Throws<System.ArgumentException>(() => TuningOverrides.Validate(TuningOverrides.Parse("rival0.holdBar.from=1")));
            Assert.Throws<System.ArgumentException>(() => TuningOverrides.Validate(TuningOverrides.Parse("rival2.holdBar=1")));
            Assert.Throws<System.ArgumentException>(() => TuningOverrides.ApplyToRival(null, 1, TuningOverrides.Parse("rival1.holdBar=0.5")), "the classic AI has no rival numbers");
        }

        [Test]
        public void RivalCatalogListsEveryRivalsNumbersAsSettableKeys()
        {
            var lines = TuningOverrides.RivalCatalog();
            var keys = new HashSet<string>();
            foreach (var l in lines) Assert.IsTrue(keys.Add(l.Substring(0, l.IndexOf('='))), l);
            foreach (var r in Rivals.All)
            {
                Assert.IsTrue(keys.Contains("rival." + r.id + ".holdBar"));
                Assert.IsTrue(keys.Contains("rival." + r.id + ".edge.from"));
                Assert.AreEqual(r.edge.shape == CurveShape.Logistic, keys.Contains("rival." + r.id + ".edge.steep"), "steep only where it does something");
                Assert.IsTrue(keys.Contains("rival." + r.id + ".greed"));
            }
            Assert.IsFalse(keys.Contains("rival.rhee.id"), "only numbers");
            Assert.IsTrue(lines.Contains("rival.unsung.holdBar=0.35  # float"));
            // each one is accepted as a seat's key (rival.<id>.x -> rival0.x)
            var asSeat = new List<string>();
            foreach (var l in lines) asSeat.Add("rival0." + l.Substring(l.IndexOf('.', 6) + 1));
            Assert.DoesNotThrow(() => TuningOverrides.Validate(TuningOverrides.Parse(string.Join("\n", asSeat))));
        }
    }
}

using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace RTS.Tests
{
    /// <summary>
    /// The Seamkin (story step 3b): the third faction, its original names, Phasing, resonance fields and the
    /// three-faction match setup. Unit behaviour is checked in a small edit-mode world stepped by hand.
    /// </summary>
    public class SeamkinTests
    {
        static FactionDef S => Factions.Seamkin;

        [TearDown]
        public void CleanUp()
        {
            if (World.I != null) Object.DestroyImmediate(World.I.gameObject);
            LogAssert.ignoreFailingMessages = false;
        }

        /// <summary>A 40x40 world with the Seamkin in slot 0 and the Compact in slot 1, both seeing by their own vision.</summary>
        static World NewWorld()
        {
            // building units removes primitive colliders with Destroy, which Unity reports as an error outside play mode
            LogAssert.ignoreFailingMessages = true;
            if (World.I != null) Object.DestroyImmediate(World.I.gameObject);
            var w = World.Create(40, 40);
            w.AddPlayer("Seamkin", Factions.Seamkin, Color.magenta, false);
            w.AddPlayer("Compact", Factions.Compact, Color.blue, false);
            return w;
        }

        static void Step(Unit u, float seconds, float dt = 0.05f)
        {
            for (float t = 0f; t < seconds - 1e-4f; t += dt) u.Step(dt);
        }

        // ---------- faction data ----------

        [Test]
        public void TheSeamkinAreTheThirdFaction()
        {
            Assert.AreEqual(3, Factions.All.Length);
            Assert.AreSame(S, Factions.All[2], "slot 2: saves and the menu store the faction by index");
            Assert.AreEqual("seamkin", S.id);
            Assert.AreEqual("The Seamkin", S.name);
            Assert.AreSame(S, Factions.ById("seamkin"));
        }

        [Test]
        public void TheRosterIsSmallAndComplete()
        {
            CollectionAssert.AreEquivalent(new[] { "carder", "thrum", "purl", "bourdon", "chorister" }, S.units.Keys);
            CollectionAssert.AreEquivalent(new[] { "quietfold", "sounding_post", "tenter", "belfry", "knell" }, S.buildings.Keys);
            Assert.AreEqual("carder", S.worker);
            Assert.AreEqual("quietfold", S.hq);
            Assert.AreEqual("sounding_post", S.supply);
            Assert.AreEqual("tenter", S.barracks);
            Assert.AreEqual("belfry", S.foundry);
            Assert.AreEqual("knell", S.turret);
            Assert.AreEqual("belfry", S.researchAt);
            Assert.LessOrEqual(S.buildMenu.Count, 5, "the worker card holds Attack, Stop, the ability and five structures");
        }

        [Test]
        public void SeamkinUseOnlyModelsAlreadyInTheProject()
        {
            foreach (var u in S.units.Values) StringAssert.StartsWith("Models/", u.model, u.id);
            foreach (var b in S.buildings.Values)
                if (b.model != null) StringAssert.StartsWith("Models/", b.model, b.id);
            foreach (var u in S.units.Values) Assert.IsTrue(u.modelTint.HasValue, u.id + " is tinted so it reads as Seamkin");
        }

        /// <summary>Terms from well-known games, and the hive-mind, swarm and psionic tropes the outline rules out.</summary>
        internal static readonly string[] Banned =
        {
            "creep", "warp", "blink", "psi", "psionic", "psychic", "brood", "hive", "overmind", "nexus", "pylon", "swarm",
            "zerg", "protoss", "tyranid", "zealot", "templar", "spawning", "larva", "queen", "mind", "telepath", "gateway",
        };

        static IEnumerable<string> AllText(FactionDef f)
        {
            yield return f.name; yield return f.tagline; yield return f.traitText;
            yield return f.weapons.name; yield return f.weapons.description; yield return f.armor.name; yield return f.armor.description;
            foreach (var u in f.units.Values) { yield return u.id; yield return u.name; yield return u.description; yield return u.ability.name; yield return u.ability.description; }
            foreach (var b in f.buildings.Values) { yield return b.id; yield return b.name; yield return b.description; }
            foreach (var k in f.keystones) { yield return k.id; yield return k.name; yield return k.description; }
            if (f.commander != null) { yield return f.commander.name; yield return f.commander.description; yield return f.commander.ability.name; yield return f.commander.ability.description; }
            var power = FactionPowers.For(f);
            yield return power.currency; yield return power.name; yield return power.description;
        }

        [Test]
        public void SeamkinNamesAvoidBorrowedTerms()
        {
            foreach (var text in AllText(S))
                foreach (var word in Banned)
                    Assert.IsFalse(Regex.IsMatch(text, @"\b" + word + @"\w*", RegexOptions.IgnoreCase), "\"" + text + "\" uses \"" + word + "\"");
        }

        [Test]
        public void SeamkinNamesDontRepeatAnotherFactionsNames()
        {
            var taken = new HashSet<string>();
            foreach (var f in new[] { Factions.Compact, Factions.Drift })
            {
                foreach (var u in f.units.Values) { taken.Add(u.name); taken.Add(u.ability.name); }
                foreach (var b in f.buildings.Values) taken.Add(b.name);
            }
            foreach (var u in S.units.Values) { CollectionAssert.DoesNotContain(taken, u.name); CollectionAssert.DoesNotContain(taken, u.ability.name); }
            foreach (var b in S.buildings.Values) CollectionAssert.DoesNotContain(taken, b.name);
        }

        [Test]
        public void OneSeamkinUnitCanPhase()
        {
            var phasers = new List<UnitDef>();
            foreach (var u in S.units.Values) if (u.ability.kind == AbilityKind.Phase) phasers.Add(u);
            Assert.AreEqual(1, phasers.Count);
            var a = phasers[0].ability;
            Assert.AreEqual(AbilityTargeting.Point, a.targeting);
            Assert.Greater(a.duration, 1f, "a few seconds in the Seam");
            Assert.Less(a.duration, 6f);
            Assert.Greater(a.cooldown, a.duration, "it can't stay in the Seam");
            Assert.Greater(a.range, 4f);
            Assert.GreaterOrEqual(a.multiplier, 1f, "moves at least as fast while phased");
            foreach (var f in new[] { Factions.Compact, Factions.Drift })
                foreach (var u in f.units.Values) Assert.AreNotEqual(AbilityKind.Phase, u.ability.kind, u.id);
        }

        [Test]
        public void OnlyTheSeamkinMainBaseAndSupplyProjectFields()
        {
            Assert.Greater(S.Building(S.hq).fieldRadius, 0f);
            Assert.Greater(S.Building(S.supply).fieldRadius, 0f);
            Assert.Greater(S.fieldDamageBonus, 0f);
            Assert.Greater(S.fieldRegenPercent, 0f);
            foreach (var f in new[] { Factions.Compact, Factions.Drift })
            {
                foreach (var b in f.buildings.Values) Assert.AreEqual(0f, b.fieldRadius, b.id);
                Assert.AreEqual(1f, FieldRules.DamageFactor(f, true), 1e-4, f.id + " gets nothing from a field");
            }
        }

        [Test]
        public void NoShippedStructureTurnsDebrisIntoOre()
        {
            // balance round 5 took the Sounding Post's debris ore away; the rule stays for missions and tuning files
            foreach (var f in Factions.All)
                foreach (var b in f.buildings.Values) { Assert.AreEqual(0f, b.resonanceOre, b.id); Assert.AreEqual(0f, b.debrisPool, b.id); }
        }

        /// <summary>Runs <paramref name="body"/> with the Sounding Post turning debris into ore as it did before round 5.</summary>
        public static void WithDebrisOre(System.Action body)
        {
            var post = Factions.Seamkin.Building(Factions.Seamkin.supply);
            float ore = post.resonanceOre, pool = post.debrisPool;
            post.resonanceOre = 0.2f; post.debrisPool = 300f;
            try { body(); }
            finally { post.resonanceOre = ore; post.debrisPool = pool; }
        }

        [Test]
        public void SoundingPostsSlowlyTurnAFinitePileOfDebrisIntoOre() => WithDebrisOre(() =>
        {
            var w = NewWorld();
            var me = w.players[0];
            var def = S.Building(S.supply);
            var post = w.SpawnBuilding(def, me, new Vector2Int(10, 10), true);
            var site = w.SpawnBuilding(def, me, new Vector2Int(20, 20), false);
            float ore0 = me.ore;

            post.Step(1f); site.Step(1f);
            Assert.AreEqual(ore0 + def.resonanceOre, me.ore, 1e-3, "one second of trickle from the finished post only");
            Assert.AreEqual(def.resonanceOre, me.oreFromDebris, 1e-3, "counted in its own stat");
            Assert.AreEqual(0f, me.oreGathered, 1e-4, "not counted as mined");
            Assert.AreEqual(def.debrisPool - def.resonanceOre, post.DebrisLeft, 1e-3);

            for (int i = 0; i < 4000; i++) post.Step(0.5f);
            Assert.AreEqual(0f, post.DebrisLeft, 1e-3, "the pile runs out");
            Assert.AreEqual(def.debrisPool, me.oreFromDebris, 1e-2, "a post gives its pile and no more");
            Assert.AreEqual(ore0 + def.debrisPool, me.ore, 1e-2);
            Assert.AreEqual(0f, me.oreGathered, 1e-4);
        });

        // ---------- Phasing ----------

        [Test]
        public void PhaseEndIsCappedAndStaysOnTheMap()
        {
            var end = AbilityRules.PhaseEnd(new Vector3(10, 0, 10), new Vector3(30, 0, 10), 8f, 40, 40);
            Assert.AreEqual(18f, end.x, 1e-3); Assert.AreEqual(10f, end.z, 1e-3);
            var near = AbilityRules.PhaseEnd(new Vector3(10, 0, 10), new Vector3(12, 0, 11), 8f, 40, 40);
            Assert.AreEqual(12f, near.x, 1e-3); Assert.AreEqual(11f, near.z, 1e-3);
            var edge = AbilityRules.PhaseEnd(new Vector3(2, 0, 2), new Vector3(-10, 0, 2), 8f, 40, 40);
            Assert.GreaterOrEqual(edge.x, 0.5f);
        }

        [Test]
        public void APhasedUnitIsUntargetable()
        {
            var w = NewWorld();
            var purl = w.SpawnUnit(S.Unit("purl"), w.players[0], new Vector3(10, 0, 10));
            var picket = w.SpawnUnit(Factions.Compact.Unit("picket"), w.players[1], new Vector3(12, 0, 10));
            w.RefreshVisionNow();
            Assert.IsTrue(w.IsValidTarget(picket, purl), "visible and targetable before phasing");
            Assert.AreSame(purl, w.FindNearestEnemy(picket, 20f));

            Assert.IsTrue(purl.TryUseAbility(new Vector3(16, 0, 10), out var why), why);
            Assert.IsTrue(purl.Phased);
            Assert.IsFalse(purl.Targetable);
            Assert.IsFalse(w.IsValidTarget(picket, purl), "no attacks on a phased unit");
            Assert.IsNull(w.FindNearestEnemy(picket, 20f), "auto-acquire skips it");
            Assert.IsFalse(w.CanSee(w.players[1], purl), "enemies lose sight of it");
            Assert.IsTrue(w.CanSee(w.players[0], purl), "its owner still sees it");
            float hp = purl.hp;
            purl.TakeDamage(30f, picket);
            Assert.AreEqual(hp, purl.hp, 1e-4, "damage already on its way (shots, splash) does nothing");
            purl.ApplyStun(2f);
            Assert.IsFalse(purl.Stunned, "nothing reaches into the Seam");
        }

        [Test]
        public void APhasedUnitCannotAttack()
        {
            var w = NewWorld();
            var purl = w.SpawnUnit(S.Unit("purl"), w.players[0], new Vector3(10, 0, 10));
            var picket = w.SpawnUnit(Factions.Compact.Unit("picket"), w.players[1], new Vector3(11.2f, 0, 10));
            picket.HoldPosition();
            w.RefreshVisionNow();
            Assert.IsTrue(purl.TryUseAbility(new Vector3(10.5f, 0, 10.5f), out var why), why);
            purl.Attack(picket);   // an order given in the Seam waits until it re-emerges
            float hp = picket.hp;
            Step(purl, S.Unit("purl").ability.duration * 0.8f);
            Assert.IsTrue(purl.Phased);
            Assert.AreEqual(hp, picket.hp, 1e-4, "no attacks from inside the Seam");
            Assert.IsFalse(purl.CanUseAbility(out _), "can't phase again while phased");
        }

        [Test]
        public void APhasedUnitReemergesAtItsTargetAndRecharges()
        {
            var w = NewWorld();
            var a = S.Unit("purl").ability;
            var purl = w.SpawnUnit(S.Unit("purl"), w.players[0], new Vector3(10, 0, 10));
            var to = new Vector3(10 + a.range - 1f, 0, 10);
            Assert.IsTrue(purl.TryUseAbility(to, out var why), why);
            Assert.AreEqual(a.cooldown, purl.AbilityCooldownLeft, 1e-4);
            Assert.IsFalse(purl.TryUseAbility(to, out why));
            StringAssert.StartsWith("Recharging", why);
            Step(purl, a.duration + 0.2f);
            Assert.IsFalse(purl.Phased, "re-emerged after " + a.duration + "s");
            Assert.IsTrue(purl.Targetable);
            Assert.Less(Unit.Dist2D(purl.Pos, to), 0.5f, "re-emerged where it was sent");
            Assert.Greater(purl.AbilityCooldownLeft, 0f, "still recharging");
            Step(purl, a.cooldown);
            Assert.IsTrue(purl.AbilityReady, "ready again after the cooldown");
        }

        /// <summary>Rock (terrain) over cells x0..x0+n-1, y0..y0+n-1.</summary>
        static void Rock(World w, int x0, int y0, int n) => w.grid.SetRect(x0, y0, n, n, 1);

        static void AssertCameOutOpen(World w, Unit u, Vector3 from, float range)
        {
            Assert.IsFalse(u.Phased);
            Assert.IsFalse(w.grid.IsBlockedWorld(u.Pos), "re-emerged on open ground, at " + u.Pos);
            Assert.LessOrEqual(Unit.Dist2D(u.Pos, from), range + 0.01f, "never farther than the range");
            Assert.IsTrue(w.grid.HasWayOut(w.grid.WorldToCell(u.Pos), AbilityTuning.PhaseExitRoom), "not in a pocket it can't walk out of");
        }

        [Test]
        public void PhasingIntoTheMiddleOfARockComesOutOnTheWayBackWithinRange()
        {
            var w = NewWorld();
            var a = S.Unit("purl").ability;
            Rock(w, 10, 16, 8);   // an 8x8 ridge rock, x 10-17
            var from = new Vector3(5.5f, 0, 20.5f);
            var purl = w.SpawnUnit(S.Unit("purl"), w.players[0], from);
            Assert.IsTrue(purl.TryUseAbility(new Vector3(30f, 0, 20.5f), out var why), why);
            Assert.LessOrEqual(Unit.Dist2D(purl.PhaseTarget, from), a.range + 0.01f, "the exit is chosen within range");
            Step(purl, a.duration + 0.2f);
            AssertCameOutOpen(w, purl, from, a.range);
            Assert.Less(purl.Pos.x, 10f, "back on the near side: the far side is 13 away");
        }

        [Test]
        public void PhasingIntoAPocketWalledInByStructuresComesOutWhereItCanWalk()
        {
            var w = NewWorld();
            var a = S.Unit("purl").ability;
            // a 1-cell pocket at (14,20), walled in by structures
            w.grid.SetRect(13, 19, 3, 3, 2);
            w.grid.SetRect(14, 20, 1, 1, 0);
            var from = new Vector3(6.5f, 0, 20.5f);
            var purl = w.SpawnUnit(S.Unit("purl"), w.players[0], from);
            Assert.IsTrue(purl.TryUseAbility(new Vector3(14.5f, 0, 20.5f), out var why), why);
            Step(purl, a.duration + 0.2f);
            AssertCameOutOpen(w, purl, from, a.range);
            Assert.AreNotEqual(new Vector2Int(14, 20), w.grid.WorldToCell(purl.Pos), "not inside the pocket");
        }

        [Test]
        public void AStructurePlacedOnTheExitMidPhaseMovesTheExit()
        {
            var w = NewWorld();
            var a = S.Unit("purl").ability;
            var from = new Vector3(6.5f, 0, 20.5f);
            var purl = w.SpawnUnit(S.Unit("purl"), w.players[0], from);
            Assert.IsTrue(purl.TryUseAbility(new Vector3(14.5f, 0, 20.5f), out var why), why);
            Step(purl, 0.3f);
            var hq = Factions.Compact.Building(Factions.Compact.hq);
            w.SpawnBuilding(hq, w.players[1], new Vector2Int(13, 19), true);   // covers the exit
            Assert.IsTrue(w.grid.IsBlockedWorld(new Vector3(14.5f, 0, 20.5f)));
            Step(purl, a.duration);
            AssertCameOutOpen(w, purl, from, a.range);
        }

        [Test]
        public void PhaseLandingWalksBackTowardTheStart()
        {
            var from = new Vector3(5.5f, 0, 20.5f);
            // open only left of x = 10
            var land = AbilityRules.PhaseLanding(from, new Vector3(14.5f, 0, 20.5f), c => c.x < 10);
            Assert.Less(land.x, 10f);
            Assert.Greater(land.x, 9f, "the first open cell on the way back, not the start");
            Assert.AreEqual(20.5f, land.z, 1e-3);
            var nowhere = AbilityRules.PhaseLanding(from, new Vector3(14.5f, 0, 20.5f), c => false);
            Assert.AreEqual(from.x, nowhere.x, 1e-3, "nothing open: it comes out where it went in");
        }

        [Test]
        public void PhasingFartherThanItsRangeStopsAtTheRange()
        {
            var w = NewWorld();
            var a = S.Unit("purl").ability;
            var purl = w.SpawnUnit(S.Unit("purl"), w.players[0], new Vector3(5, 0, 20));
            Assert.IsTrue(purl.TryUseAbility(new Vector3(39, 0, 20), out var why), why);
            Step(purl, a.duration + 0.2f);
            AssertCameOutOpen(w, purl, new Vector3(5, 0, 20), a.range);
            // on open ground it reaches the capped end itself, so a regression that leaves it at the start fails here
            var capped = new Vector3(5 + a.range, 0, 20);
            Assert.AreEqual(new Vector3(14, 0, 20), capped, "the range this test was written for");
            Assert.Less(Unit.Dist2D(purl.Pos, capped), 0.3f, "came out at " + purl.Pos + ", not the capped end " + capped);
        }

        [Test]
        public void PhaseLandingChecksEveryCellTheLineCrosses()
        {
            // the line z = x - 0.01 crosses cell (14,13) only for x in [14, 14.01): a sampled walk-back steps over it
            var from = new Vector3(8.5f, 0, 8.49f);
            var end = new Vector3(14.5f, 0, 14.49f);
            var target = new Vector2Int(14, 13);
            var land = AbilityRules.PhaseLanding(from, end, c => c == target);
            Assert.AreEqual(target, new Vector2Int(Mathf.FloorToInt(land.x), Mathf.FloorToInt(land.z)), "came out in the briefly crossed cell, at " + land);
            Assert.LessOrEqual(Unit.Dist2D(land, from), Unit.Dist2D(end, from) + 1e-4f, "never farther than the end");

            // the cells are checked in order from the end back to the start, each once
            var seen = new List<Vector2Int>();
            AbilityRules.PhaseLanding(from, end, c => { seen.Add(c); return false; });
            Assert.AreEqual(new Vector2Int(14, 14), seen[0]);
            Assert.AreEqual(new Vector2Int(8, 8), seen[seen.Count - 1]);
            Assert.Contains(target, seen);
            for (int i = 1; i < seen.Count; i++)
                Assert.AreEqual(1, Mathf.Abs(seen[i].x - seen[i - 1].x) + Mathf.Abs(seen[i].y - seen[i - 1].y), "neighbouring cells, no skips: " + seen[i - 1] + " to " + seen[i]);
        }

        // ---------- resonance fields ----------

        [Test]
        public void FieldsCoverTheirRadiusOnlyWhenComplete()
        {
            var w = NewWorld();
            var hqDef = S.Building(S.hq);
            var hq = w.SpawnBuilding(hqDef, w.players[0], new Vector2Int(5, 5), true);
            float r = hqDef.fieldRadius;
            Assert.IsTrue(w.InField(w.players[0], hq.Center + new Vector3(r - 0.5f, 0, 0)));
            Assert.IsFalse(w.InField(w.players[0], hq.Center + new Vector3(r + 0.5f, 0, 0)));
            Assert.IsFalse(w.InField(w.players[1], hq.Center), "a field helps only its owner");
            var site = w.SpawnBuilding(S.Building(S.supply), w.players[0], new Vector2Int(30, 30), false);
            Assert.IsFalse(w.InField(w.players[0], site.Center), "not while it is being built");
        }

        [Test]
        public void SeamkinFightHarderAndMendInsideTheirFields()
        {
            var w = NewWorld();
            var hqDef = S.Building(S.hq);
            var hq = w.SpawnBuilding(hqDef, w.players[0], new Vector2Int(5, 5), true);
            var inside = w.SpawnUnit(S.Unit("thrum"), w.players[0], hq.Center + new Vector3(3.5f, 0, 0));
            var outside = w.SpawnUnit(S.Unit("thrum"), w.players[0], hq.Center + new Vector3(hqDef.fieldRadius + 4f, 0, 4f));
            inside.Step(0.01f); outside.Step(0.01f);
            Assert.IsTrue(inside.InField);
            Assert.IsFalse(outside.InField);
            Assert.AreEqual(outside.Damage * (1f + S.fieldDamageBonus), inside.Damage, 1e-3);
            inside.hp = outside.hp = 20f;
            Step(inside, 2f); Step(outside, 2f);
            Assert.Greater(inside.hp, 20f, "mends inside the field");
            Assert.AreEqual(20f, outside.hp, 1e-4, "weak outside: no mending");
        }

        [Test]
        public void TheFieldBoostScalesBonusDamageToo()
        {
            var w = NewWorld();
            var hq = w.SpawnBuilding(S.Building(S.hq), w.players[0], new Vector2Int(5, 5), true);
            var def = S.Unit("purl");
            Assert.IsTrue(def.hasBonus && def.bonusVs == ArmorType.Light);
            var purl = w.SpawnUnit(def, w.players[0], hq.Center + new Vector3(4f, 0, 0));
            var picket = w.SpawnUnit(Factions.Compact.Unit("picket"), w.players[1], hq.Center + new Vector3(5.2f, 0, 0));
            purl.Step(0.01f);
            Assert.IsTrue(purl.InField);
            float k = 1f + S.fieldDamageBonus;
            Assert.AreEqual(def.bonusDamage * k, purl.BonusDamage, 1e-4, "the bonus the HUD shows is boosted too");
            w.RefreshVisionNow();
            purl.Attack(picket);
            float hp = picket.hp;
            Step(purl, 0.3f);
            float dealt = hp - picket.hp;
            Assert.AreEqual((def.damage + def.bonusDamage) * k - picket.armor, dealt, 1e-3, "the whole shot is boosted by the field");
        }

        [Test]
        public void DissonanceAndTollAreBoostedByTheField()
        {
            var w = NewWorld();
            var hq = w.SpawnBuilding(S.Building(S.hq), w.players[0], new Vector2Int(5, 5), true);
            w.players[0].flux = 1000f;
            float k = 1f + S.fieldDamageBonus;

            // Dissonance draws a tracer, which needs play mode, so its damage is checked through AbilityDamage, the
            // number ExecuteOn deals; the Toll below is checked end to end
            var thrum = w.SpawnUnit(S.Unit("thrum"), w.players[0], hq.Center + new Vector3(3.5f, 0, 0));
            var away = w.SpawnUnit(S.Unit("thrum"), w.players[0], hq.Center + new Vector3(S.Building(S.hq).fieldRadius + 4f, 0, 4f));
            var a = thrum.Ability;
            Assert.AreEqual(AbilityKind.Volley, a.kind);
            thrum.Step(0.01f); away.Step(0.01f);
            Assert.IsTrue(thrum.InField);
            Assert.IsFalse(away.InField);
            Assert.AreEqual(0f, a.amount, "Dissonance carries no damage of its own since balance round 5 (a hit still deals the 0.5 minimum)");
            Assert.AreEqual(0.6f, a.multiplier, 1e-4);
            Assert.AreEqual(a.amount * k, thrum.AbilityDamage, 1e-4, "a field boosts what damage it has");
            Assert.AreEqual(a.amount, away.AbilityDamage, 1e-4, "and not outside one");

            var bourdon = w.SpawnUnit(S.Unit("bourdon"), w.players[0], hq.Center + new Vector3(0, 0, 3.5f));
            var b = bourdon.Ability;
            Assert.AreEqual(AbilityKind.Stomp, b.kind);
            var ringrunner = w.SpawnUnit(Factions.Compact.Unit("ringrunner"), w.players[1], hq.Center + new Vector3(0, 0, 5.5f));
            bourdon.Step(0.01f);
            Assert.IsTrue(bourdon.InField);
            float hp = ringrunner.hp;
            Assert.IsTrue(bourdon.TryUseAbility(out var why), why);
            Assert.AreEqual(b.amount * k - ringrunner.armor, hp - ringrunner.hp, 1e-3, "the Toll is boosted in a field");
        }

        // ---------- HUD ----------

        [Test]
        public void HudStatsRoundHalvesUp()
        {
            Assert.AreEqual(13, HUD.RoundStat(12.5f), "not banker's rounding");
            Assert.AreEqual(12, HUD.RoundStat(12.49f));
            Assert.AreEqual(15, HUD.RoundStat(14.5f));
            Assert.AreEqual(0, HUD.RoundStat(0f));
        }

        // ---------- three-faction setup ----------

        [Test]
        public void PickingAFactionInTheMenuPicksItsUsualOpponent()
        {
            var go = new GameObject("test gm");
            var gm = go.AddComponent<GameManager>();
            gm.PickFaction(1);
            Assert.AreEqual(1, gm.factionIndex);
            Assert.AreEqual(SelfPlaySetup.DefaultOpponent(1), gm.enemyFactionIndex, "the Drift meet the Compact, not a mirror");
            gm.PickFaction(2);
            Assert.AreEqual(SelfPlaySetup.DefaultOpponent(2), gm.enemyFactionIndex);
            gm.PickFaction(0);
            Assert.AreEqual(1, gm.enemyFactionIndex);
            gm.PickOpponent(2);
            gm.PickFaction(1);
            Assert.AreEqual(2, gm.enemyFactionIndex, "an opponent the player picked stays picked");
            gm.PickOpponent(1);
            gm.PickFaction(0);
            Assert.AreEqual(1, gm.enemyFactionIndex, "a mirror the player picked stays too");
            Object.DestroyImmediate(go);
        }

        [Test]
        public void SkirmishSidesCanBeAnyTwoFactions()
        {
            var go = new GameObject("test gm");
            var gm = go.AddComponent<GameManager>();
            for (int a = 0; a < 3; a++)
                for (int b = 0; b < 3; b++)
                {
                    gm.factionIndex = a; gm.enemyFactionIndex = b;
                    Assert.AreSame(Factions.All[a], gm.PlayerFaction);
                    Assert.AreSame(Factions.All[b], gm.EnemyFaction);
                }
            Object.DestroyImmediate(go);
        }

        [Test]
        public void SelfPlayCoversEveryFactionPairing()
        {
            Assert.AreEqual(1, SelfPlaySetup.DefaultOpponent(0), "the Compact still meets the Drift by default");
            Assert.AreEqual(0, SelfPlaySetup.DefaultOpponent(1));
            Assert.AreEqual(0, SelfPlaySetup.DefaultOpponent(2));
            Assert.AreEqual((2, 0), SelfPlaySetup.Sides(2, 0, 0));
            Assert.AreEqual((0, 2), SelfPlaySetup.Sides(2, 0, 1), "sides swap every other match");
            Assert.AreEqual((2, 0), SelfPlaySetup.Sides(2, 0, 2));
            var pairs = SelfPlaySetup.Pairings(false);
            CollectionAssert.AreEquivalent(new[] { (0, 1), (0, 2), (1, 2) }, pairs);
            Assert.AreEqual(6, SelfPlaySetup.Pairings(true).Count, "with mirrors");
            Assert.AreEqual(2, SelfPlaySetup.ClampFaction(7));
            Assert.AreEqual(0, SelfPlaySetup.ClampFaction(-1));
        }

        // ---------- AI ----------

        [Test]
        public void AIPhasesOutWhenLowAndHurt()
        {
            Assert.IsTrue(AbilityAI.ShouldPhaseEscape(20f, 100f, 2));
            Assert.IsFalse(AbilityAI.ShouldPhaseEscape(20f, 100f, 0), "nothing to escape from");
            Assert.IsFalse(AbilityAI.ShouldPhaseEscape(80f, 100f, 3), "healthy units stay in the fight");
        }

        [Test]
        public void AIHealsOnlyHurtUnitsItCanReach()
        {
            Assert.IsTrue(AbilityAI.CanTreat(40f, 100f, true));
            Assert.IsFalse(AbilityAI.CanTreat(40f, 100f, false), "a phased unit is out of reach in the Seam");
            Assert.IsFalse(AbilityAI.CanTreat(99.8f, 100f, true), "already at full health (the ability's own test)");
        }

        [Test]
        public void AIPhasesOntoRangedUnitsItCanReach()
        {
            Assert.IsTrue(AbilityAI.ShouldPhaseDive(6f, 1.3f, 9f, true));
            Assert.IsFalse(AbilityAI.ShouldPhaseDive(6f, 1.3f, 9f, false), "only onto ranged units");
            Assert.IsFalse(AbilityAI.ShouldPhaseDive(1.5f, 1.3f, 9f, true), "already in reach");
            Assert.IsFalse(AbilityAI.ShouldPhaseDive(14f, 1.3f, 9f, true), "too far");
        }
    }
}

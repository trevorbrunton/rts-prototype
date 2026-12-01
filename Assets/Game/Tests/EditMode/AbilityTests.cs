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
            var end = AbilityRules.DashEnd(Vector3.zero, new Vector3(20f, 0f, 0f), 7f, c => false);
            Assert.AreEqual(7f, end.x, 0.01f);
            var shortEnd = AbilityRules.DashEnd(Vector3.zero, new Vector3(3f, 0f, 0f), 7f, c => false);
            Assert.AreEqual(3f, shortEnd.x, 0.01f);
        }

        [Test]
        public void DashStopsBeforeBlockedGround()
        {
            var end = AbilityRules.DashEnd(new Vector3(0.5f, 0f, 0.5f), new Vector3(20f, 0f, 0.5f), 7f, c => c.x >= 4);
            Assert.Less(end.x, 4f);
            Assert.Greater(end.x, 3.9f);
        }

        [Test]
        public void DashStopsBeforeACellItOnlyClipsAtTheCorner()
        {
            // the path crosses cell (10,9) for only ~0.14 of its length, between two 0.25 samples
            var from = new Vector3(9.6f, 0f, 9.5f);
            var end = AbilityRules.DashEnd(from, from + new Vector3(5f, 0f, 5f), 7f, c => c == new Vector2Int(10, 9));
            var cell = new Vector2Int(Mathf.FloorToInt(end.x), Mathf.FloorToInt(end.z));
            Assert.AreEqual(new Vector2Int(9, 9), cell, "stopped in the last free cell");
            Assert.Less(Unit.Dist2D(from, end), 0.58f, "stopped where the path enters (10,9)");
        }

        [Test]
        public void DashCannotSqueezeDiagonallyBetweenTwoBlockedCells()
        {
            var from = new Vector3(9.5f, 0f, 9.5f);
            var end = AbilityRules.DashEnd(from, from + new Vector3(5f, 0f, 5f), 7f, c => c == new Vector2Int(10, 9) || c == new Vector2Int(9, 10));
            Assert.AreEqual(new Vector2Int(9, 9), new Vector2Int(Mathf.FloorToInt(end.x), Mathf.FloorToInt(end.z)));
        }

        [Test]
        public void DashEndNeverLiesInABlockedCell()
        {
            // many angles across a scattered field of blocked cells
            System.Func<Vector2Int, bool> blocked = c => (c.x * 7 + c.y * 13) % 5 == 0 && c != new Vector2Int(20, 20);
            var from = new Vector3(20.37f, 0f, 20.61f);
            for (int i = 0; i < 360; i += 3)
            {
                float a = i * Mathf.Deg2Rad;
                var end = AbilityRules.DashEnd(from, from + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 10f, 7f, blocked);
                // walk the straight line from start to end finely: no point of it may be in a blocked cell
                for (float t = 0f; t <= 1f; t += 0.001f)
                {
                    var p = Vector3.Lerp(from, end, t);
                    Assert.IsFalse(blocked(new Vector2Int(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.z))), "angle " + i + " crosses blocked ground at " + p);
                }
            }
        }

        /// <summary>The straight segment start to end never touches a blocked cell, and end lies on the dash's ray.</summary>
        static void AssertDashPathClear(Vector3 from, Vector3 toward, Vector3 end, float maxDist, System.Func<Vector2Int, bool> blocked, string label)
        {
            Vector3 dir = toward - from; dir.y = 0f; dir.Normalize();
            Vector3 off = end - from; off.y = 0f;
            float along = Vector3.Dot(off, dir);
            Assert.GreaterOrEqual(along, -1e-4f, label + ": end is not behind the start");
            Assert.LessOrEqual(along, maxDist + 1e-3f, label + ": end within the dash range");
            Assert.Less((off - dir * along).magnitude, 1e-3f, label + ": end lies on the dash's ray");
            for (int i = 0; i <= 4000; i++)
            {
                var p = Vector3.Lerp(from, end, i / 4000f);
                var c = new Vector2Int(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.z));
                Assert.IsFalse(blocked(c), label + ": the path to " + end.ToString("F5") + " enters blocked cell " + c + " at " + p.ToString("F5"));
            }
        }

        [Test]
        public void DashEndStaysOnTheRayWhenTheBackstepFallsInAnEarlierCell()
        {
            // review 4753864028: traversal stops before (2,2), but the backstep lies in (1,1); clamping it into (2,1)
            // moved it off the ray, to about (2.001, 1.99293), and the straight path there crosses (1,0)
            var from = new Vector3(0.2f, 0f, 0.2001f);
            var toward = from + new Vector3(5f, 0f, 4.9995f);
            System.Func<Vector2Int, bool> blocked = c => c == new Vector2Int(1, 0) || c == new Vector2Int(2, 2);
            var end = AbilityRules.DashEnd(from, toward, 7f, blocked);
            AssertDashPathClear(from, toward, end, 7f, blocked, "review case");
            float d = Unit.Dist2D(from, end);
            Assert.Less(d, 2.5456f, "stopped before the path enters (2,2)");
            Assert.Greater(d, 2.5f, "and not far short of it");
        }

        [Test]
        public void AShallowDashKeepsItsClearTravel()
        {
            // review 4754302873: nearly parallel to the x borders, a back-off of margin/|dir.x| was ~10 units,
            // more than the ~5 units of clear travel, so the dash returned its start ("No room to dash")
            var from = new Vector3(0.9995f, 0f, 0.5f);
            var toward = new Vector3(1.0005f, 0f, 10.5f);
            System.Func<Vector2Int, bool> blocked = c => c == new Vector2Int(1, 5);
            var end = AbilityRules.DashEnd(from, toward, 7f, blocked);
            AssertDashPathClear(from, toward, end, 7f, blocked, "shallow case");
            Assert.Greater(Unit.Dist2D(from, end), 4f, "keeps most of the clear travel before (1,5)");
        }

        [Test]
        public void AFreeSegmentTooThinForFloatsNeverEndsInTheBlockedCell()
        {
            // review 4754559134: the midpoint of a sub-0.02 free segment rounded to x = 1.0, which floors into (1,5)
            var from = new Vector3(0.9995f, 0f, 0.0002f);
            var toward = new Vector3(1.0005f, 0f, 10.0002f);
            System.Func<Vector2Int, bool> blocked = c => c == new Vector2Int(1, 5);
            var end = AbilityRules.DashEnd(from, toward, 7f, blocked);
            Assert.IsFalse(blocked(new Vector2Int(Mathf.FloorToInt(end.x), Mathf.FloorToInt(end.z))), "end is not in the blocked cell");
            AssertDashPathClear(from, toward, end, 7f, blocked, "thin segment");
        }

        [Test]
        public void DashPathIsClearOverARandomSweep()
        {
            var rng = new System.Random(4753864);
            for (int trial = 0; trial < 400; trial++)
            {
                var cells = new System.Collections.Generic.HashSet<Vector2Int>();
                int n = rng.Next(3, 40);
                for (int k = 0; k < n; k++) cells.Add(new Vector2Int(rng.Next(0, 16), rng.Next(0, 16)));
                Vector3 from;
                do from = new Vector3(2f + (float)rng.NextDouble() * 12f, 0f, 2f + (float)rng.NextDouble() * 12f);
                while (cells.Contains(new Vector2Int(Mathf.FloorToInt(from.x), Mathf.FloorToInt(from.z))));
                float a = (float)(rng.NextDouble() * System.Math.PI * 2.0);
                // every few trials aim almost along an axis or a diagonal, where corners and grazes happen
                if (trial % 4 == 0) a = Mathf.Round(a / (Mathf.PI / 4f)) * (Mathf.PI / 4f) + ((float)rng.NextDouble() - 0.5f) * 1e-3f;
                var toward = from + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (0.5f + (float)rng.NextDouble() * 10f);
                System.Func<Vector2Int, bool> blocked = c => cells.Contains(c);
                var end = AbilityRules.DashEnd(from, toward, 7f, blocked);
                AssertDashPathClear(from, toward, end, 7f, blocked, "trial " + trial + " from " + from.ToString("F5") + " angle " + a);
            }
        }

        [Test]
        public void TickCooldownNeverGoesBelowZero()
        {
            Assert.AreEqual(0f, AbilityRules.Tick(0.5f, 1f));
            Assert.AreEqual(1.5f, AbilityRules.Tick(2f, 0.5f), 1e-4);
        }

        // ---------- review fixes ----------

        static Unit LooseUnit(UnitDef def, bool alive)
        {
            var go = new GameObject("loose " + def.name);
            var u = go.AddComponent<Unit>();
            u.def = def;
            u.owner = new Player(0, "p", Factions.Directorate, Color.white, true) { flux = 1000, ore = 1000 };
            u.hp = u.maxHp = def.hp;
            u.alive = alive;
            return u;
        }

        [Test]
        public void DeadUnitCannotUseItsAbility()
        {
            var u = LooseUnit(Factions.Thornwild.Unit("behemoth"), false);
            Assert.IsFalse(u.CanUseAbility(out var why));
            Assert.AreEqual("Dead", why);
            Assert.IsFalse(u.TryUseAbility(out why));
            Assert.AreEqual("Dead", why);
            Object.DestroyImmediate(u.gameObject);
        }

        [Test]
        public void GroundTargetOnAnInstantAbilityExplainsItNeedsNoTarget()
        {
            var u = LooseUnit(Factions.Directorate.Unit("trooper"), true);
            Assert.IsFalse(u.TryUseAbility(Vector3.zero, out var why));
            Assert.AreEqual("Needs no target", why);
            Object.DestroyImmediate(u.gameObject);
        }

        [Test]
        public void EmptyCasterListReportsThatNoUnitCanDoIt()
        {
            var empty = new System.Collections.Generic.List<Unit>();
            var a = Factions.Directorate.Unit("trooper").ability;
            Assert.AreEqual(AbilityOrders.NoCaster, AbilityOrders.UseInstant(empty, a));
            Assert.AreEqual(AbilityOrders.NoCaster, AbilityOrders.UseAtPoint(empty, Factions.Directorate.Unit("lancer").ability, Vector3.zero));
            var dummy = LooseUnit(Factions.Directorate.Unit("bastion"), true);
            Assert.AreEqual(AbilityOrders.NoCaster, AbilityOrders.UseOn(empty, Factions.Thornwild.Unit("spiner").ability, dummy));
            Object.DestroyImmediate(dummy.gameObject);
        }

        [Test]
        public void BigAreaAbilitiesUseOneCasterPerPress()
        {
            Assert.IsTrue(Factions.Thornwild.Unit("behemoth").ability.oneCasterPerUse);
            Assert.IsFalse(Factions.Directorate.Unit("trooper").ability.oneCasterPerUse);
        }

        [Test]
        public void ReadyCheckWithoutStringsMatchesCheckUse()
        {
            var a = Def(flux: 25, hpCost: 8f);
            foreach (var (cd, flux, hp) in new[] { (0f, 30f, 20f), (2f, 30f, 20f), (0f, 10f, 20f), (0f, 30f, 8f) })
                Assert.AreEqual(AbilityRules.CheckUse(a, cd, flux, hp) == null, AbilityRules.IsReady(a, cd, flux, hp));
        }

        [Test]
        public void RechargeTextIsCachedNotRebuilt()
        {
            var a = Def();
            Assert.AreSame(AbilityRules.CheckUse(a, 3.2f, 0f, 50f), AbilityRules.CheckUse(a, 3.7f, 0f, 50f));
            Assert.AreSame(AbilityRules.CooldownLabel(a, 3.2f, false), AbilityRules.CooldownLabel(a, 3.9f, false));
        }

        [Test]
        public void DashTuningLivesInDefs()
        {
            Assert.Greater(AbilityTuning.MinDashDistance, 0f);
            Assert.Greater(AbilityTuning.RepathInterval, 0f);
            Assert.AreNotEqual(KeyCode.None, CommandCard.ParseKey(AbilityTuning.StopResearchHotkey));
        }
    }
}

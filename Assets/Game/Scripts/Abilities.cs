using System;
using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    /// <summary>Pure ability rules (no scene needed). Numbers come from AbilityDef in Defs.cs.</summary>
    public static class AbilityRules
    {
        // cached texts so the command card, which refreshes every frame, doesn't build strings
        const int CachedSeconds = 121;
        static readonly string[] secondsText = new string[CachedSeconds], rechargeText = new string[CachedSeconds];
        static readonly Dictionary<int, string> readyText = new Dictionary<int, string>();

        static int Seconds(float t) => Mathf.Clamp(Mathf.CeilToInt(t), 0, CachedSeconds - 1);
        static string SecondsText(float t) { int n = Seconds(t); return secondsText[n] ??= n + "s"; }
        static string RechargeText(float t) { int n = Seconds(t); return rechargeText[n] ??= "Recharging (" + n + "s)"; }

        /// <summary>Same answer as CheckUse == null, without building a reason.</summary>
        public static bool IsReady(AbilityDef a, float cooldownLeft, float flux, float hp)
            => a != null && cooldownLeft <= 0f && flux >= a.flux && !(a.hpCost > 0f && hp <= a.hpCost);

        /// <summary>Null when the ability can be used now, otherwise the reason it can't.</summary>
        public static string CheckUse(AbilityDef a, float cooldownLeft, float flux, float hp)
        {
            if (a == null) return "No ability";
            if (cooldownLeft > 0f) return RechargeText(cooldownLeft);
            if (flux < a.flux) return "Not enough flux";
            if (a.hpCost > 0f && hp <= a.hpCost) return "Not enough health";
            return null;
        }

        /// <summary>Sub-line for the command card: "Ready", "Ready, 25 flux", "4s", or "On"/"Off" for toggles.</summary>
        public static string CooldownLabel(AbilityDef a, float cooldownLeft, bool toggledOn)
        {
            if (a.targeting == AbilityTargeting.Toggle && cooldownLeft <= 0f) return toggledOn ? "On" : "Off";
            if (cooldownLeft > 0f) return SecondsText(cooldownLeft);
            if (a.flux <= 0) return "Ready";
            if (!readyText.TryGetValue(a.flux, out var text)) readyText[a.flux] = text = "Ready, " + a.flux + " flux";
            return text;
        }

        public static float AttackRange(UnitDef d, bool anchored)
            => anchored && d.ability != null && d.ability.kind == AbilityKind.Anchor ? d.range + d.ability.range : d.range;

        public static float FireInterval(UnitDef d, bool overclocked, bool anchored)
        {
            float k = 1f;
            if (d.ability != null && ((overclocked && d.ability.kind == AbilityKind.Overclock) || (anchored && d.ability.kind == AbilityKind.Anchor)))
                k = d.ability.multiplier;
            return d.cooldown * k;
        }

        /// <summary>
        /// Where a straight dash from <paramref name="from"/> toward <paramref name="toward"/> ends: at most maxDist, and
        /// before the first blocked grid cell (floored x, z) the path crosses. Walks every cell the line passes through,
        /// so a corner clipped for a moment counts, and a path through the exact corner of two blocked cells is stopped.
        /// The cell the dash starts in is not checked. The end always lies on the line from start toward the target.
        /// </summary>
        public static Vector3 DashEnd(Vector3 from, Vector3 toward, float maxDist, Func<Vector2Int, bool> blocked)
        {
            Vector3 dir = toward - from; dir.y = 0f;
            float len = Mathf.Min(dir.magnitude, maxDist);
            if (len < 0.001f) return from;
            dir.Normalize();
            var cell = new Vector2Int(Mathf.FloorToInt(from.x), Mathf.FloorToInt(from.z));
            int stepX = dir.x > 0f ? 1 : dir.x < 0f ? -1 : 0, stepZ = dir.z > 0f ? 1 : dir.z < 0f ? -1 : 0;
            // distance along the path to the next vertical (x) and horizontal (z) cell border, and between borders
            float nextX = stepX == 0 ? float.PositiveInfinity : ((stepX > 0 ? cell.x + 1 : cell.x) - from.x) / dir.x;
            float nextZ = stepZ == 0 ? float.PositiveInfinity : ((stepZ > 0 ? cell.y + 1 : cell.y) - from.z) / dir.z;
            float deltaX = stepX == 0 ? float.PositiveInfinity : 1f / Mathf.Abs(dir.x);
            float deltaZ = stepZ == 0 ? float.PositiveInfinity : 1f / Mathf.Abs(dir.z);
            const float tie = 1e-5f;
            float entered = 0f;   // distance along the ray where the path entered the current (free) cell
            while (true)
            {
                float t = Mathf.Min(nextX, nextZ);
                if (t > len) return from + dir * len;
                bool crossX = nextX <= nextZ + tie, crossZ = nextZ <= nextX + tie;
                var next = new Vector2Int(cell.x + (crossX ? stepX : 0), cell.y + (crossZ ? stepZ : 0));
                bool hit = blocked(next) || (crossX && crossZ && (blocked(new Vector2Int(cell.x + stepX, cell.y)) || blocked(new Vector2Int(cell.x, cell.y + stepZ))));
                if (hit) return from + dir * StopBefore(from, dir, cell, entered, t);
                entered = t;
                cell = next;
                if (crossX) nextX += deltaX;
                if (crossZ) nextZ += deltaZ;
            }
        }

        /// <summary>
        /// Where to stop on the ray inside the last free cell, which the path entered at distance <paramref name="entered"/>
        /// and leaves at <paramref name="border"/> (into a blocked cell). The end stays on the ray, so the straight path to
        /// it only crosses cells already checked free. It backs off a small step (at most half the segment) from the
        /// border; if rounding puts that outside the free cell it tries the middle of the segment, and if rounding
        /// puts that outside too (a segment thinner than float precision) it returns 0, so the dash is refused. A shallow-angle path therefore never loses its whole dash to a large back-off.
        /// </summary>
        static bool InCell(Vector3 p, Vector2Int c) => Mathf.FloorToInt(p.x) == c.x && Mathf.FloorToInt(p.z) == c.y;

        static float StopBefore(Vector3 from, Vector3 dir, Vector2Int freeCell, float entered, float border)
        {
            const float step = 0.01f;
            float seg = Mathf.Max(0f, border - entered);
            float near = border - Mathf.Min(step, seg * 0.5f), mid = entered + seg * 0.5f;
            // every candidate is checked as a float32 point; one that rounds out of the free cell is never returned
            if (InCell(from + dir * near, freeCell)) return Mathf.Max(0f, near);
            if (InCell(from + dir * mid, freeCell)) return Mathf.Max(0f, mid);
            return 0f;   // the free segment is too thin to stop in: no dash (the start, which callers refuse)
        }

        public static float Tick(float timer, float dt) => Mathf.Max(0f, timer - dt);

        /// <summary>
        /// Where a phased unit actually comes out when <paramref name="end"/> (already capped by PhaseEnd) may be blocked:
        /// the first cell <paramref name="isOpen"/> accepts walking back along the line toward <paramref name="from"/>, so
        /// it is never farther than <paramref name="end"/> was. Like DashEnd it walks every cell the line passes through,
        /// so a cell the line only clips is checked too. Its centre is used when that is no farther, otherwise the end
        /// itself if that cell is open, or the middle of the line's stretch inside the cell. If nothing on the line is open, it comes out where it went in.
        /// </summary>
        public static Vector3 PhaseLanding(Vector3 from, Vector3 end, Func<Vector2Int, bool> isOpen)
        {
            from.y = 0f; end.y = 0f;
            Vector3 back = from - end;
            float len = back.magnitude;
            var cell = new Vector2Int(Mathf.FloorToInt(end.x), Mathf.FloorToInt(end.z));
            if (len < 0.001f) return isOpen(cell) ? end : from;
            Vector3 dir = back / len;
            int stepX = dir.x > 0f ? 1 : dir.x < 0f ? -1 : 0, stepZ = dir.z > 0f ? 1 : dir.z < 0f ? -1 : 0;
            // distance along the way back to the next vertical (x) and horizontal (z) cell border, and between borders
            float nextX = stepX == 0 ? float.PositiveInfinity : ((stepX > 0 ? cell.x + 1 : cell.x) - end.x) / dir.x;
            float nextZ = stepZ == 0 ? float.PositiveInfinity : ((stepZ > 0 ? cell.y + 1 : cell.y) - end.z) / dir.z;
            float deltaX = stepX == 0 ? float.PositiveInfinity : 1f / Mathf.Abs(dir.x);
            float deltaZ = stepZ == 0 ? float.PositiveInfinity : 1f / Mathf.Abs(dir.z);
            const float tie = 1e-5f;
            float entered = 0f;   // distance back from the end where the line entered the current cell
            while (true)
            {
                float left = Mathf.Min(Mathf.Min(nextX, nextZ), len);   // where it leaves this cell, or reaches the start
                if (isOpen(cell))
                {
                    var centre = new Vector3(cell.x + 0.5f, 0f, cell.y + 0.5f);
                    if ((centre - from).magnitude <= len) return centre;
                    Vector3 p = entered == 0f ? end : end + dir * ((entered + left) * 0.5f);
                    if (InCell(p, cell)) return p;
                    // a stretch thinner than float precision: no point on the line is safely inside, try the next cell
                }
                if (left >= len) return from;
                bool crossX = nextX <= nextZ + tie, crossZ = nextZ <= nextX + tie;
                cell = new Vector2Int(cell.x + (crossX ? stepX : 0), cell.y + (crossZ ? stepZ : 0));
                entered = left;
                if (crossX) nextX += deltaX;
                if (crossZ) nextZ += deltaZ;
            }
        }

        /// <summary>
        /// Where a phased unit re-emerges: toward the chosen point, at most <paramref name="maxDist"/> away and inside a
        /// width x height map. The Seam passes under obstacles, so unlike a dash nothing on the way stops it.
        /// </summary>
        public static Vector3 PhaseEnd(Vector3 from, Vector3 toward, float maxDist, int width, int height)
        {
            Vector3 dir = toward - from; dir.y = 0f;
            float len = dir.magnitude;
            Vector3 end = len > maxDist ? from + dir / len * maxDist : from + dir;
            end.x = Mathf.Clamp(end.x, 0.5f, width - 0.5f);
            end.z = Mathf.Clamp(end.z, 0.5f, height - 0.5f);
            end.y = 0f;
            return end;
        }
    }

    /// <summary>Pure research rules. Numbers come from UpgradeDef and UnitDef in Defs.cs.</summary>
    public static class UpgradeRules
    {
        public static float Damage(UnitDef d, int weaponLevel) => d.damage + (d.IsWorker ? 0f : d.weaponBonus * weaponLevel);

        public static float Armor(UnitDef d, UpgradeDef armor, int armorLevel) => d.armor + (d.IsWorker || armor == null ? 0f : armor.perLevel * armorLevel);

        /// <summary>Cost of reaching <paramref name="level"/> (1-based).</summary>
        public static void Cost(UpgradeDef u, int level, out int ore, out int flux, out float time)
        {
            int i = Mathf.Clamp(level - 1, 0, u.MaxLevel - 1);
            ore = u.ore[i]; flux = u.flux[i]; time = u.time[i];
        }

        /// <summary>Null when the player may start this research at a structure in that state, otherwise the reason.</summary>
        public static string CheckResearch(Player p, UpgradeType t, bool buildingComplete, bool buildingBusy)
        {
            var u = p.faction.Upgrade(t);
            if (u == null) return "Nothing to research";
            int level = p.Level(t);
            if (level >= u.MaxLevel) return "Fully upgraded";
            if (!buildingComplete) return "Still under construction";
            if (buildingBusy) return "Already researching here";
            if (p.researching[(int)t]) return "Already being researched";
            Cost(u, level + 1, out int ore, out int flux, out _);
            if (p.ore < ore) return "Not enough ore";
            if (p.flux < flux) return "Not enough flux";
            return null;
        }

        /// <summary>Button label for the next level of an upgrade the player is at <paramref name="currentLevel"/> of.</summary>
        public static string Label(UpgradeDef u, int currentLevel) => currentLevel >= u.MaxLevel ? u.name + " (max)" : u.name + " " + (currentLevel + 1);
    }

    /// <summary>Group orders for abilities, shared by the command card, input and anything else that commands several units.</summary>
    public static class AbilityOrders
    {
        public const string NoCaster = "No unit can do that";

        public static bool IsCaster(Unit u, AbilityDef a) => u != null && u.alive && a != null && u.Ability == a;

        /// <summary>Units in the list that have this ability.</summary>
        public static List<Unit> Casters(List<Unit> units, AbilityDef a)
        {
            var list = new List<Unit>();
            foreach (var u in units) if (IsCaster(u, a)) list.Add(u);
            return list;
        }

        /// <summary>
        /// Instant and toggle abilities: every ready caster uses it (a toggle switches them all the same way),
        /// or only the first ready one for abilities marked oneCasterPerUse.
        /// </summary>
        public static string UseInstant(List<Unit> units, AbilityDef a)
        {
            var casters = Casters(units, a);
            if (casters.Count == 0) return NoCaster;
            if (a.targeting == AbilityTargeting.Toggle)
            {
                bool turnOn = casters.Exists(u => !u.Anchored);
                string why = null; bool any = false;
                foreach (var u in casters) if (u.Anchored != turnOn) { if (u.TryUseAbility(out var r)) any = true; else why = r; }
                return any ? null : why ?? "Nothing to switch";
            }
            string reason = null; bool used = false;
            foreach (var u in casters)
            {
                if (u.TryUseAbility(out var r)) { used = true; if (a.oneCasterPerUse) break; }
                else reason ??= r;
            }
            return used ? null : reason;
        }

        /// <summary>Ground-targeted abilities: every ready caster goes for the point.</summary>
        public static string UseAtPoint(List<Unit> units, AbilityDef a, Vector3 point)
        {
            string reason = null; bool used = false, any = false;
            foreach (var u in units)
            {
                if (!IsCaster(u, a)) continue;
                any = true;
                if (u.TryUseAbility(point, out var r)) { used = true; if (a.oneCasterPerUse) break; }
                else reason ??= r;
            }
            if (!any) return NoCaster;
            return used ? null : reason;
        }

        /// <summary>
        /// Unit-targeted abilities: the nearest ready caster uses it. Casters already walking in to use theirs
        /// (they haven't paid yet) are picked only when no other caster can.
        /// </summary>
        public static string UseOn(List<Unit> units, AbilityDef a, Entity target)
        {
            Unit best = null; float bestScore = float.MaxValue; string reason = null;
            foreach (var u in units)
            {
                if (!IsCaster(u, a)) continue;
                if (!u.CanUseAbilityOn(target, out var r)) { reason ??= r; continue; }
                float score = Unit.Dist2D(u.Pos, target.Pos) + (u.order == OrderType.Ability ? 100000f : 0f);
                if (score < bestScore) { bestScore = score; best = u; }
            }
            if (best == null) return reason ?? NoCaster;
            return best.TryUseAbility(target, out var why) ? null : why;
        }
    }
}

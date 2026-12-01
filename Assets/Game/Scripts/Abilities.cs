using System;
using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    /// <summary>Pure ability rules (no scene needed). Numbers come from AbilityDef in Defs.cs.</summary>
    public static class AbilityRules
    {
        /// <summary>Null when the ability can be used now, otherwise the reason it can't.</summary>
        public static string CheckUse(AbilityDef a, float cooldownLeft, float flux, float hp)
        {
            if (a == null) return "No ability";
            if (cooldownLeft > 0f) return "Recharging (" + Mathf.CeilToInt(cooldownLeft) + "s)";
            if (flux < a.flux) return "Not enough flux";
            if (a.hpCost > 0f && hp <= a.hpCost) return "Not enough health";
            return null;
        }

        /// <summary>Sub-line for the command card: "Ready", "Ready, 25 flux", "4s", or "On"/"Off" for toggles.</summary>
        public static string CooldownLabel(AbilityDef a, float cooldownLeft, bool toggledOn)
        {
            if (a.targeting == AbilityTargeting.Toggle && cooldownLeft <= 0f) return toggledOn ? "On" : "Off";
            if (cooldownLeft > 0f) return Mathf.CeilToInt(cooldownLeft) + "s";
            return a.flux > 0 ? "Ready, " + a.flux + " flux" : "Ready";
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

        /// <summary>Where a straight dash from <paramref name="from"/> toward <paramref name="toward"/> ends: at most maxDist, and before any blocked ground.</summary>
        public static Vector3 DashEnd(Vector3 from, Vector3 toward, float maxDist, Func<Vector3, bool> blocked)
        {
            Vector3 dir = toward - from; dir.y = 0f;
            float len = Mathf.Min(dir.magnitude, maxDist);
            if (len < 0.001f) return from;
            dir.Normalize();
            const float step = 0.25f;
            Vector3 last = from;
            for (float t = step; t <= len + 1e-4f; t += step)
            {
                var p = from + dir * Mathf.Min(t, len);
                if (blocked(p)) return last;
                last = p;
            }
            var end = from + dir * len;
            return blocked(end) ? last : end;
        }

        public static float Tick(float timer, float dt) => Mathf.Max(0f, timer - dt);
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
        /// <summary>Units in the list that have this ability.</summary>
        public static List<Unit> Casters(List<Unit> units, AbilityDef a)
        {
            var list = new List<Unit>();
            foreach (var u in units) if (u != null && u.alive && u.Ability == a) list.Add(u);
            return list;
        }

        /// <summary>Instant and toggle abilities: every ready caster uses it (a toggle switches them all the same way).</summary>
        public static string UseInstant(List<Unit> units, AbilityDef a)
        {
            var casters = Casters(units, a);
            if (a.targeting == AbilityTargeting.Toggle)
            {
                bool turnOn = casters.Exists(u => !u.Anchored);
                string why = null; bool any = false;
                foreach (var u in casters) if (u.Anchored != turnOn) { if (u.TryUseAbility(out var r)) any = true; else why = r; }
                return any ? null : why ?? "Nothing to switch";
            }
            string reason = null; bool used = false;
            foreach (var u in casters) { if (u.TryUseAbility(out var r)) used = true; else reason ??= r; }
            return used ? null : reason;
        }

        /// <summary>Ground-targeted abilities: every ready caster goes for the point.</summary>
        public static string UseAtPoint(List<Unit> units, AbilityDef a, Vector3 point)
        {
            string reason = null; bool used = false;
            foreach (var u in Casters(units, a)) { if (u.TryUseAbility(point, out var r)) used = true; else reason ??= r; }
            return used ? null : reason;
        }

        /// <summary>Unit-targeted abilities: the nearest ready caster uses it.</summary>
        public static string UseOn(List<Unit> units, AbilityDef a, Entity target)
        {
            Unit best = null; float bestD = float.MaxValue; string reason = null;
            foreach (var u in Casters(units, a))
            {
                if (!u.CanUseAbilityOn(target, out var r)) { reason ??= r; continue; }
                float d = Unit.Dist2D(u.Pos, target.Pos);
                if (d < bestD) { bestD = d; best = u; }
            }
            if (best == null) return reason ?? "No unit can do that";
            return best.TryUseAbility(target, out var why) ? null : why;
        }
    }
}

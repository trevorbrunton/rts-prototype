using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    /// <summary>
    /// Special abilities and status effects on units. Numbers live in AbilityDef (Defs.cs); pure rules in AbilityRules.
    /// AI-facing API: Ability, CanUseAbility, CanUseAbilityOn, TryUseAbility() / (Vector3) / (Entity), AbilityCooldownLeft.
    /// </summary>
    public partial class Unit
    {
        float abilityCd, overclockTimer, anchorLock, slowTimer, slowFactor = 1f, stunTimer;
        bool anchored;
        // dash and pounce travel
        bool leaping;
        Vector3 leapFrom, leapTo;
        float leapT, leapTime;
        Entity leapTarget;
        // a targeted ability waiting until the unit is in range
        Entity abilityTarget;

        /// <summary>Times this unit has used its ability (for tests and stats).</summary>
        public int abilityUses;

        public AbilityDef Ability => def.ability;
        public float AbilityCooldownLeft => abilityCd;
        public bool Anchored => anchored;
        public bool Overclocked => overclockTimer > 0f;
        public bool Slowed => slowTimer > 0f;
        public bool Stunned => stunTimer > 0f;
        public bool Leaping => leaping;
        /// <summary>Current attack range (longer while anchored).</summary>
        public float Range => AbilityRules.AttackRange(def, anchored);
        /// <summary>Current damage per shot including weapons research.</summary>
        public float Damage => UpgradeRules.Damage(def, owner.WeaponLevel);
        float Speed => def.speed * (slowTimer > 0f ? slowFactor : 1f);

        // ---------- Checks ----------

        public bool CanUseAbility(out string reason)
        {
            reason = AbilityRules.CheckUse(Ability, abilityCd, owner.flux, hp);
            if (reason == null && stunTimer > 0f) reason = "Stunned";
            if (reason == null && leaping) reason = "Busy";
            return reason == null;
        }

        public bool CanUseAbility() => CanUseAbility(out _);

        public bool CanUseAbilityOn(Entity t, out string reason)
        {
            if (!CanUseAbility(out reason)) return false;
            var a = Ability;
            if (t == null || !t.alive) { reason = "No target"; return false; }
            if (a.targeting == AbilityTargeting.Enemy && !World.I.IsValidTarget(this, t)) { reason = "Pick a visible enemy"; return false; }
            if (a.targeting == AbilityTargeting.Friendly)
            {
                if (t.owner != owner || t == this) { reason = "Pick another friendly unit or structure"; return false; }
                if (t is Building b && !b.complete) { reason = "Structure is still being built"; return false; }
                if (t.hp >= t.maxHp - 0.5f) { reason = "Already at full health"; return false; }
            }
            if (a.targeting != AbilityTargeting.Enemy && a.targeting != AbilityTargeting.Friendly) { reason = "Needs no target"; return false; }
            return true;
        }

        // ---------- Use ----------

        /// <summary>Instant and toggle abilities (Overclock, Anchor, Quake Stomp).</summary>
        public bool TryUseAbility(out string reason)
        {
            if (!CanUseAbility(out reason)) return false;
            var a = Ability;
            switch (a.kind)
            {
                case AbilityKind.Overclock:
                    Pay(a);
                    hp -= a.hpCost;
                    overclockTimer = a.duration;
                    Fx.Play(FxType.Sparkle, Pos + Vector3.up * def.Height, new Color(1f, 0.8f, 0.3f), 1.2f, 8);
                    Audio.Play(Sfx.Turret, Pos);
                    return true;
                case AbilityKind.Anchor:
                    Pay(a);
                    anchored = !anchored;
                    anchorLock = a.duration;
                    path = null; moving = false;
                    if (anchored) { if (order != OrderType.Attack) order = OrderType.Hold; }
                    else if (order == OrderType.Hold) { order = OrderType.Idle; target = null; }
                    Fx.Play(FxType.Dust, Pos, Color.white, def.radius * 2f, 10);
                    Audio.Play(Sfx.Construct, Pos);
                    return true;
                case AbilityKind.Stomp:
                    Pay(a);
                    Stomp(a);
                    return true;
            }
            reason = "Needs a target";
            return false;
        }

        /// <summary>Ground-targeted abilities (Surge Dash).</summary>
        public bool TryUseAbility(Vector3 point, out string reason)
        {
            if (!CanUseAbility(out reason)) return false;
            var a = Ability;
            if (a.targeting != AbilityTargeting.Point) { reason = "Needs a unit target"; return false; }
            var grid = World.I.grid;
            Vector3 end = AbilityRules.DashEnd(Pos, point, a.range, p => grid.IsBlocked(grid.WorldToCell(p)));
            if (Dist2D(end, Pos) < 0.5f) { reason = "No room to dash"; return false; }
            Pay(a);
            Stop();
            StartLeap(end, a.duration, null);
            return true;
        }

        /// <summary>Unit-targeted abilities (Barbed Volley, Pounce, Field Repair, Mend). Walks into range first when needed.</summary>
        public bool TryUseAbility(Entity t, out string reason)
        {
            if (!CanUseAbilityOn(t, out reason)) return false;
            if (t.EdgeDistance(Pos) - radius <= Ability.range) { ExecuteOn(t); return true; }
            var keep = t;
            Stop();
            order = OrderType.Ability;
            abilityTarget = keep;
            return true;
        }

        void Pay(AbilityDef a)
        {
            owner.flux -= a.flux;
            abilityCd = a.cooldown;
            abilityUses++;
        }

        void ExecuteOn(Entity t)
        {
            var a = Ability;
            Pay(a);
            Face(t.Pos);
            order = OrderType.Idle; abilityTarget = null; path = null; moving = false;
            Vector3 hit = t.ClosestPoint(Pos) + Vector3.up * 0.6f;
            switch (a.kind)
            {
                case AbilityKind.Volley:
                {
                    Vector3 muzzle = Pos + Vector3.up * (def.Height * 0.6f) + transform.forward * def.radius;
                    Effect.Tracer(muzzle, hit, Color.Lerp(owner.color, Color.white, 0.2f));
                    Fx.Play(FxType.Muzzle, muzzle, owner.color, 2.5f, 4);
                    Fx.Play(FxType.Sparks, hit, owner.color, 1.5f, 12);
                    Audio.Play(Sfx.ShotHeavy, muzzle);
                    motion.Fire();
                    if (t is Unit tu) tu.ApplySlow(a.multiplier, a.duration);
                    t.TakeDamage(ComputeDamage(a.amount, false, 0f, ArmorType.Light, t), this);
                    break;
                }
                case AbilityKind.Pounce:
                {
                    Vector3 edge = t.ClosestPoint(Pos);
                    Vector3 dir = Pos - edge; dir.y = 0f;
                    Vector3 land = dir.sqrMagnitude > 0.01f ? edge + dir.normalized * (radius + (t is Unit ? t.radius : 0.1f)) : edge;
                    Stop();
                    StartLeap(land, a.duration, t);
                    Fx.Play(FxType.Dust, Pos, Color.white, 1f, 6);
                    break;
                }
                case AbilityKind.Repair:
                    t.Heal(a.amount);
                    Fx.Play(FxType.Sparkle, hit, new Color(0.5f, 0.85f, 1f), 1.5f, 10);
                    Fx.Play(FxType.Sparks, hit, owner.color, 1f, 6);
                    Audio.Play(Sfx.Construct, hit);
                    break;
                case AbilityKind.Mend:
                    t.AddRegrowth(a.amount, a.duration);
                    Fx.Play(FxType.Sparkle, hit, new Color(0.55f, 1f, 0.4f), 1.5f, 12);
                    Audio.Play(Sfx.Mine, hit);
                    break;
            }
        }

        void Stomp(AbilityDef a)
        {
            Fx.Play(FxType.Explosion, Pos + Vector3.up * 0.3f, new Color(0.7f, 0.55f, 0.35f), a.radius * 0.6f, 10);
            Fx.Play(FxType.Dust, Pos, Color.white, a.radius, 16);
            Audio.Play(Sfx.ExplodeBig, Pos);
            motion.Fire();
            var hits = new List<Entity>();
            foreach (var u in World.I.units)
                if (u.alive && u.owner != owner && Dist2D(u.Pos, Pos) - u.radius <= a.radius) hits.Add(u);
            foreach (var b in World.I.buildings)
                if (b.alive && b.owner != owner && Dist2D(b.ClosestPoint(Pos), Pos) <= a.radius) hits.Add(b);
            foreach (var e in hits)
            {
                if (e is Unit u) u.ApplyStun(a.duration);
                e.TakeDamage(ComputeDamage(a.amount, false, 0f, ArmorType.Light, e), this);
            }
        }

        // ---------- Status effects ----------

        public void ApplySlow(float factor, float seconds)
        {
            slowFactor = Mathf.Min(slowTimer > 0f ? slowFactor : 1f, factor);
            slowTimer = Mathf.Max(slowTimer, seconds);
        }

        public void ApplyStun(float seconds)
        {
            stunTimer = Mathf.Max(stunTimer, seconds);
            moving = false;
        }

        void StartLeap(Vector3 to, float time, Entity t)
        {
            leaping = true; leapFrom = Pos; leapTo = new Vector3(to.x, 0f, to.z);
            leapT = 0f; leapTime = Mathf.Max(0.05f, time); leapTarget = t;
            Face(leapTo);
        }

        /// <summary>Ticks timers. Returns true when the unit can't act this frame (stunned or mid-leap).</summary>
        bool TickAbilities(float dt)
        {
            abilityCd = AbilityRules.Tick(abilityCd, dt);
            overclockTimer = AbilityRules.Tick(overclockTimer, dt);
            anchorLock = AbilityRules.Tick(anchorLock, dt);
            slowTimer = AbilityRules.Tick(slowTimer, dt);
            armor = UpgradeRules.Armor(def, owner.faction.armor, owner.ArmorLevel);

            if (leaping)
            {
                leapT += dt;
                float k = Mathf.Clamp01(leapT / leapTime);
                transform.position = Vector3.Lerp(leapFrom, leapTo, k);
                moving = true;
                if (k >= 1f)
                {
                    leaping = false; moving = false;
                    Fx.Play(FxType.Dust, Pos, Color.white, 1.2f, 8);
                    var t = leapTarget; leapTarget = null;
                    if (t != null && t.alive && Ability != null && Ability.kind == AbilityKind.Pounce)
                    {
                        Fx.Play(FxType.Sparks, t.ClosestPoint(Pos) + Vector3.up * 0.6f, owner.color, 1.5f, 12);
                        Audio.Play(Sfx.Melee, Pos);
                        t.TakeDamage(ComputeDamage(Ability.amount, false, 0f, ArmorType.Light, t), this);
                        if (t.alive) Attack(t);
                    }
                }
                return true;
            }
            if (stunTimer > 0f)
            {
                stunTimer = AbilityRules.Tick(stunTimer, dt);
                moving = false;
                return true;
            }
            if (anchored && (order == OrderType.Move || order == OrderType.AttackMove)) { order = OrderType.Hold; path = null; moving = false; }
            return false;
        }

        void UpdateAbilityApproach(float dt)
        {
            var t = abilityTarget;
            if (t == null || !t.alive || Ability == null) { abilityTarget = null; order = OrderType.Idle; moving = false; return; }
            if (!CanUseAbilityOn(t, out var why))
            {
                if (owner == World.I.local && why != null && !why.StartsWith("Recharging")) HUD.Message(Ability.name + ": " + why);
                abilityTarget = null; order = OrderType.Idle; moving = false; path = null;
                return;
            }
            float dist = t.EdgeDistance(Pos) - radius;
            if (dist <= Ability.range) { ExecuteOn(t); return; }
            Vector3 goal = t.ClosestPoint(Pos);
            if (path == null || repathTimer <= 0f || (pathGoal - goal).sqrMagnitude > 2.25f) { SetPath(goal); repathTimer = 0.8f; }
            MoveAlongPath(dt, 0.05f);
        }

        /// <summary>Anchored shots also hit other enemy units near the target.</summary>
        void Splash(Entity mainTarget, float baseDamage)
        {
            var a = Ability;
            if (!anchored || a == null || a.kind != AbilityKind.Anchor) return;
            Vector3 c = mainTarget.Pos;
            var hits = new List<Unit>();
            foreach (var u in World.I.units)
                if (u != mainTarget && u.alive && u.owner != owner && Dist2D(u.Pos, c) - u.radius <= a.radius) hits.Add(u);
            if (hits.Count > 0) Fx.Play(FxType.Explosion, c + Vector3.up * 0.4f, owner.color, a.radius * 0.5f, 6);
            foreach (var u in hits) u.TakeDamage(ComputeDamage(baseDamage * a.amount, def.hasBonus, def.bonusDamage * a.amount, def.bonusVs, u), this);
        }
    }
}

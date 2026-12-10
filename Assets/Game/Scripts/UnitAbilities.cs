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
        bool anchored, holdBeforeAnchor;
        // reused by area effects so a shot or stomp doesn't allocate (effects never nest)
        static readonly List<Unit> scratchUnits = new List<Unit>();
        static readonly List<Entity> scratchEntities = new List<Entity>();
        // dash and pounce travel
        bool leaping;
        Vector3 leapFrom, leapTo;
        float leapT, leapTime;
        Entity leapTarget;
        // a targeted ability waiting until the unit is in range
        Entity abilityTarget;
        // Phasing: in the Seam (untargetable, can't attack) and drifting toward phaseTo until phaseLeft runs out
        bool phased;
        float phaseLeft;
        Vector3 phaseTo, phaseFrom;
        /// <summary>A cell a phased unit may come out in: free, and not a pocket walled in by rock or structures.</summary>
        static readonly System.Func<Vector2Int, bool> OpenExit = c => World.I.grid.HasWayOut(c, AbilityTuning.PhaseExitRoom);
        GameObject phaseWisp;
        // resonance fields: whether this unit stands in one of its owner's fields, rechecked a few times a second
        bool inField;
        float fieldTimer;

        /// <summary>Times this unit has used its ability (for tests and stats).</summary>
        public int abilityUses;

        public AbilityDef Ability => def.ability;
        public float AbilityCooldownLeft => abilityCd;
        public bool Anchored => anchored;
        /// <summary>Whether the unit was on Hold before anchoring: unanchoring keeps that Hold, otherwise it goes Idle.</summary>
        public bool HeldBeforeAnchor => holdBeforeAnchor;

        /// <summary>Loading a save: anchored again, free and without effects, on Hold as an anchored unit always is.</summary>
        public void RestoreAnchor(bool heldBefore)
        {
            if (Ability == null || Ability.kind != AbilityKind.Anchor) return;
            anchored = true; holdBeforeAnchor = heldBefore;
            path = null; moving = false;
            EnforceAnchorHold();
        }
        public bool Overclocked => overclockTimer > 0f;
        public bool Slowed => slowTimer > 0f;
        public bool Stunned => stunTimer > 0f;
        public bool Leaping => leaping;
        /// <summary>In the Seam: nothing can target, see, hurt or stun it, and it can't attack.</summary>
        public bool Phased => phased;
        public float PhaseTimeLeft => phased ? phaseLeft : 0f;
        /// <summary>Where a phased unit re-emerges.</summary>
        public Vector3 PhaseTarget => phaseTo;
        /// <summary>Where a phased unit went into the Seam: the far end of its way back if the exit is blocked.</summary>
        public Vector3 PhaseOrigin => phaseFrom;
        /// <summary>False in the Seam (Phasing) or inside a Gate Anchor on the way to the other one.</summary>
        public override bool Targetable => !phased && !inGate;
        /// <summary>Standing in one of its owner's resonance fields (the Seamkin trait; always false for the others).</summary>
        public bool InField => inField;
        /// <summary>Current attack range (longer while anchored).</summary>
        public float Range => AbilityRules.AttackRange(def, anchored);
        /// <summary>Current damage per shot including weapons research and a resonance field.</summary>
        public float Damage => UpgradeRules.Damage(def, owner.WeaponLevel) * FieldRules.DamageFactor(owner.faction, inField) * owner.KeystoneDamage;
        /// <summary>Current bonus damage against its bonus armour type, boosted by a resonance field like the rest of the shot.</summary>
        public float BonusDamage => def.bonusDamage * FieldRules.DamageFactor(owner.faction, inField);
        /// <summary>Damage of a Volley or Stomp (Dissonance, the Toll), boosted by a resonance field like a shot.</summary>
        public float AbilityDamage => Ability == null ? 0f : Ability.amount * FieldRules.DamageFactor(owner.faction, inField);
        float Speed => def.speed * owner.KeystoneSpeed * (slowTimer > 0f ? slowFactor : 1f) * SupportSpeedFactor;

        // ---------- Checks ----------

        public bool CanUseAbility(out string reason)
        {
            if (AbilityReady) { reason = null; return true; }
            if (!alive) { reason = "Dead"; return false; }
            reason = AbilityRules.CheckUse(Ability, abilityCd, owner.flux, hp);
            if (reason == null && stunTimer > 0f) reason = "Stunned";
            if (reason == null && (leaping || phased || inGate)) reason = "Busy";
            if (reason == null && Ability.kind == AbilityKind.Swell && !inField) reason = "Only inside a field";
            return reason == null;
        }

        public bool CanUseAbility() => AbilityReady;

        /// <summary>Whether the ability can be used now, checked with numbers only (no reason text). Cheap enough for every frame.</summary>
        public bool AbilityReady => alive && owner != null && AbilityRules.IsReady(Ability, abilityCd, owner.flux, hp) && stunTimer <= 0f && !leaping && !phased && !inGate
            && (Ability.kind != AbilityKind.Swell || inField);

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
                if (!t.Targetable) { reason = "Out of reach in the Seam"; return false; }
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
                    if (anchored) { holdBeforeAnchor = order == OrderType.Hold; EnforceAnchorHold(); }
                    else if (order == OrderType.Hold && !holdBeforeAnchor) { order = OrderType.Idle; target = null; }
                    Fx.Play(FxType.Dust, Pos, Color.white, def.radius * 2f, 10);
                    Audio.Play(Sfx.Construct, Pos);
                    return true;
                case AbilityKind.Stomp:
                    Pay(a);
                    Stomp(a);
                    return true;
                case AbilityKind.Overhaul:
                case AbilityKind.Rally:
                case AbilityKind.Swell:
                    Pay(a);
                    SupportBurst(a);
                    return true;
            }
            reason = "Needs a target";
            return false;
        }

        /// <summary>Ground-targeted abilities (Surge Dash, Phase).</summary>
        public bool TryUseAbility(Vector3 point, out string reason)
        {
            if (!CanUseAbility(out reason)) return false;
            var a = Ability;
            if (a.targeting != AbilityTargeting.Point) { reason = a.NeedsTarget ? "Needs a unit target" : "Needs no target"; return false; }
            var grid = World.I.grid;
            if (a.kind == AbilityKind.Phase)
            {
                // the Seam passes under rocks and structures; it only has to come out somewhere open, within its range:
                // a blocked end moves back along the line toward the start
                Vector3 to = AbilityRules.PhaseEnd(Pos, point, a.range, World.I.width, World.I.height);
                to = AbilityRules.PhaseLanding(Pos, to, OpenExit);
                Pay(a);
                StartPhase(to, a.duration);
                return true;
            }
            Vector3 end = AbilityRules.DashEnd(Pos, point, a.range, grid.IsBlocked);
            if (Dist2D(end, Pos) < AbilityTuning.MinDashDistance) { reason = "No room to dash"; return false; }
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
                    t.TakeDamage(ComputeDamage(AbilityDamage, false, 0f, ArmorType.Light, t), this);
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
            var hits = scratchEntities;
            hits.Clear();
            foreach (var u in World.I.units)
                if (u.alive && u.Targetable && owner.IsEnemy(u.owner) && Dist2D(u.Pos, Pos) - u.radius <= a.radius) hits.Add(u);
            foreach (var b in World.I.buildings)
                if (b.alive && owner.IsEnemy(b.owner) && Dist2D(b.ClosestPoint(Pos), Pos) <= a.radius) hits.Add(b);
            foreach (var e in hits)
            {
                if (e is Unit u) u.ApplyStun(a.duration);
                e.TakeDamage(ComputeDamage(AbilityDamage, false, 0f, ArmorType.Light, e), this);
            }
            hits.Clear();
        }

        // ---------- Status effects ----------

        public void ApplySlow(float factor, float seconds)
        {
            if (phased) return;
            slowFactor = Mathf.Min(slowTimer > 0f ? slowFactor : 1f, factor);
            slowTimer = Mathf.Max(slowTimer, seconds);
        }

        public void ApplyStun(float seconds)
        {
            if (phased || inGate) return;
            stunTimer = Mathf.Max(stunTimer, seconds);
            moving = false;
        }

        // ---------- Phasing ----------

        void StartPhase(Vector3 to, float seconds)
        {
            Stop();
            phased = true;
            phaseLeft = seconds;
            phaseFrom = new Vector3(Pos.x, 0f, Pos.z);
            phaseTo = new Vector3(to.x, 0f, to.z);
            slowTimer = 0f;
            ShowPhased(true);
            Fx.Play(FxType.Sparkle, Pos + Vector3.up * def.Height * 0.5f, owner.color, 1.4f, 10);
            Audio.Play(Sfx.Mine, Pos);
        }

        void Emerge()
        {
            // something built over the spot meanwhile, or the time ran out over rock: come out on the way back instead
            if (!OpenExit(World.I.grid.WorldToCell(Pos)))
            {
                Vector3 p = AbilityRules.PhaseLanding(phaseFrom, Pos, OpenExit);
                transform.position = new Vector3(p.x, transform.position.y, p.z);
            }
            phased = false; phaseLeft = 0f; moving = false;
            ShowPhased(false);
            // an order given while in the Seam starts now, from where it came out
            if (order == OrderType.Move || order == OrderType.AttackMove) SetPath(destination);
            scanTimer = 0f;
            Fx.Play(FxType.Sparkle, Pos + Vector3.up * def.Height * 0.5f, owner.color, 1.4f, 10);
            Audio.Play(Sfx.Mine, Pos);
        }

        /// <summary>Hides the model while phased: its owner sees a faint shimmer, everyone else nothing (fog shows it again on re-emerging).</summary>
        void ShowPhased(bool on)
        {
            if (model != null) model.gameObject.SetActive(!on);
            if (phaseWisp != null) phaseWisp.SetActive(on);
            if (on && World.I != null && owner != World.I.local) SetVisible(false);
        }

        /// <summary>
        /// Puts a saved phase back: in the Seam for <paramref name="secondsLeft"/> more seconds, heading for <paramref name="to"/>,
        /// having gone in at <paramref name="from"/> (null for saves without it: where the unit is now).
        /// </summary>
        public void RestorePhase(float secondsLeft, Vector3 to, Vector3? from = null)
        {
            var a = Ability;
            if (a == null || a.kind != AbilityKind.Phase || !(secondsLeft > 0f)) return;
            var w = World.I;
            to.x = Mathf.Clamp(to.x, 0.5f, w.width - 0.5f); to.z = Mathf.Clamp(to.z, 0.5f, w.height - 0.5f);
            phased = true;
            phaseLeft = Mathf.Min(secondsLeft, a.duration);
            // older saves don't have where it went in: the way back then runs to where it is now
            Vector3 f = from ?? Pos;
            if (float.IsNaN(f.x) || float.IsInfinity(f.x) || float.IsNaN(f.z) || float.IsInfinity(f.z)) f = Pos;
            f.x = Mathf.Clamp(f.x, 0.5f, w.width - 0.5f); f.z = Mathf.Clamp(f.z, 0.5f, w.height - 0.5f);
            phaseFrom = new Vector3(f.x, 0f, f.z);
            phaseTo = new Vector3(to.x, 0f, to.z);
            ShowPhased(true);
        }

        /// <summary>Puts a saved recharge back, never longer than the ability's own cooldown.</summary>
        public void RestoreAbilityCooldown(float seconds)
        {
            if (Ability == null || !(seconds > 0f)) return;
            abilityCd = Mathf.Min(seconds, Ability.cooldown);
        }

        /// <summary>Drifts a phased unit toward where it will re-emerge, through anything in the way; it comes out when its time is up.</summary>
        void TickPhase(float dt)
        {
            phaseLeft -= dt;
            // a structure placed on the exit mid-phase: pick a new exit on the way back
            if (World.I.grid.IsBlockedWorld(phaseTo)) phaseTo = AbilityRules.PhaseLanding(phaseFrom, phaseTo, OpenExit);
            Vector3 to = phaseTo - Pos; to.y = 0f;
            float d = to.magnitude;
            if (d > 0.01f)
            {
                float step = Mathf.Min(d, def.speed * Ability.multiplier * dt);
                transform.position += to / d * step;
                Face(phaseTo);
                moving = true;
            }
            else moving = false;
            if (phaseLeft <= 0f) Emerge();
        }

        // ---------- Resonance fields ----------

        void TickField(float dt)
        {
            fieldTimer -= dt;
            if (fieldTimer <= 0f)
            {
                fieldTimer = 0.25f;
                inField = World.I != null && World.I.InField(owner, Pos);
            }
            if (inField && hp < maxHp) Heal(FieldRules.RegenPerSecond(owner.faction, maxHp, true) * dt);
        }

        void StartLeap(Vector3 to, float time, Entity t)
        {
            leaping = true; leapFrom = Pos; leapTo = new Vector3(to.x, 0f, to.z);
            leapT = 0f; leapTime = Mathf.Max(0.05f, time); leapTarget = t;
            Face(leapTo);
        }

        /// <summary>Ticks timers. Returns true when the unit can't act this frame (stunned, mid-leap or phased).</summary>
        bool TickAbilities(float dt)
        {
            abilityCd = AbilityRules.Tick(abilityCd, dt);
            overclockTimer = AbilityRules.Tick(overclockTimer, dt);
            anchorLock = AbilityRules.Tick(anchorLock, dt);
            slowTimer = AbilityRules.Tick(slowTimer, dt);
            armor = UpgradeRules.Armor(def, owner.faction.armor, owner.ArmorLevel);

            // in the Seam: no attacks and no orders until it re-emerges (orders given meanwhile wait)
            if (phased) { TickPhase(dt); return true; }
            // inside a Gate Anchor: likewise out of reach and waiting to come out at the other end
            if (inGate) { TickGate(dt); return true; }

            // a stun lands even mid-leap: the leap stops where it is, without the pounce hit
            if (leaping && stunTimer > 0f) { leaping = false; leapTarget = null; moving = false; }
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
                        // the leap lands where the target was when it started: it strikes only if the target is still there,
                        // otherwise the pouncer just goes after it
                        if (t.EdgeDistance(Pos) - radius <= AbilityTuning.PounceContact)
                        {
                            Fx.Play(FxType.Sparks, t.ClosestPoint(Pos) + Vector3.up * 0.6f, owner.color, 1.5f, 12);
                            Audio.Play(Sfx.Melee, Pos);
                            t.TakeDamage(ComputeDamage(Ability.amount, false, 0f, ArmorType.Light, t), this);
                        }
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
            if (anchored) EnforceAnchorHold();
            return false;
        }

        /// <summary>An anchored unit is always on Hold. It keeps its target only while that is in range.</summary>
        void EnforceAnchorHold()
        {
            if (order == OrderType.Hold) return;
            var keep = target != null && World.I.IsValidTarget(this, target) && target.EdgeDistance(Pos) - radius <= Range ? target : null;
            ClearOrder();
            gatherNode = null;
            order = OrderType.Hold;
            target = keep;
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
            ChaseTo(t, dt);
        }

        /// <summary>Anchored shots also hit other enemy units near the target.</summary>
        void Splash(Entity mainTarget, float baseDamage)
        {
            var a = Ability;
            if (!anchored || a == null || a.kind != AbilityKind.Anchor) return;
            Vector3 c = mainTarget.Pos;
            var hits = scratchUnits;
            hits.Clear();
            foreach (var u in World.I.units)
                if (u != mainTarget && u.alive && u.Targetable && owner.IsEnemy(u.owner) && Dist2D(u.Pos, c) - u.radius <= a.radius) hits.Add(u);
            if (hits.Count > 0) Fx.Play(FxType.Explosion, c + Vector3.up * 0.4f, owner.color, a.radius * 0.5f, 6);
            foreach (var u in hits) u.TakeDamage(ComputeDamage(baseDamage * a.amount, def.hasBonus, BonusDamage * a.amount, def.bonusVs, u), this);
            hits.Clear();
        }
    }
}

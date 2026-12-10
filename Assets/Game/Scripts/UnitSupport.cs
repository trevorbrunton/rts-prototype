using UnityEngine;

namespace RTS
{
    /// <summary>Pure numbers for support units' auras and boosts (testable without a scene).</summary>
    public static class AuraRules
    {
        /// <summary>Seconds between aura pulses. A boost lasts a little longer than one gap, so it holds while the unit stays near.</summary>
        public const float Pulse = 0.5f;
        public const float BoostHold = 0.75f;
        /// <summary>
        /// An unarmed unit backs off from a threat (an enemy that can fight, or a turret) within the threat's reach plus
        /// FleeMargin, and on attack-move waits once one is within its reach plus WaitMargin: just behind its own front line,
        /// where its aura still reaches the fighters.
        /// </summary>
        public const float FleeMargin = 1f, WaitMargin = 3f;
        public const float FleeStep = 5f;
        /// <summary>The most a unit's speed or fire rate can be raised by auras and boosts together.</summary>
        public const float MaxSpeedFactor = 1.4f, MinFireFactor = 0.7f;

        /// <summary>Whether a support unit's aura works now: a field-only aura needs the unit in one of its owner's fields.</summary>
        public static bool Active(UnitDef d, bool inField) => d != null && d.aura != AuraKind.None && d.auraRadius > 0f && (!d.auraFieldOnly || inField);

        /// <summary>Whether a friendly unit at that distance is covered (edge to centre, so big units are reached sooner).</summary>
        public static bool Covers(UnitDef d, float distance, float targetRadius) => distance - targetRadius <= d.auraRadius;

        /// <summary>Move speed factor from a Haste aura share and a Rally multiplier (1 when off), capped.</summary>
        public static float SpeedFactor(float hasteShare, float rally) => Mathf.Min(MaxSpeedFactor, (1f + Mathf.Max(0f, hasteShare)) * Mathf.Max(1f, rally));

        /// <summary>Fire-interval factor from a Tempo aura share and a Swell multiplier (1 when off), capped.</summary>
        public static float FireFactor(float tempoShare, float swell) =>
            Mathf.Max(MinFireFactor, 1f / (1f + Mathf.Max(0f, tempoShare)) * Mathf.Clamp(swell <= 0f ? 1f : swell, 0.1f, 1f));

        /// <summary>Where an unarmed unit backs off to: straight away from the threat, kept on the map.</summary>
        public static Vector3 FleePoint(Vector3 from, Vector3 threat, float width, float height)
        {
            Vector3 dir = from - threat; dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) dir = Vector3.back;
            Vector3 p = from + dir.normalized * FleeStep;
            return new Vector3(Mathf.Clamp(p.x, 1f, width - 1f), 0f, Mathf.Clamp(p.z, 1f, height - 1f));
        }
    }

    /// <summary>
    /// Support units (UnitRole.Support): no weapon, an aura on friendly units near them (Mend, Haste, Tempo) and an area
    /// ability (Overhaul, Rally, Swell). Every unit carries the receiving side: the boosts other units give it.
    /// </summary>
    public partial class Unit
    {
        float auraPulse;
        // an unarmed unit on attack-move with a threat ahead: it waits instead of walking on
        bool waitingClear;
        // where an unarmed unit was attack-moving to before it backed off: it carries on once clear
        Vector3? resumeTo;
        // boosts received from friendly support units: aura shares (best one counts) and ability multipliers, each with a timer
        float hasteShare, hasteLeft, tempoShare, tempoLeft, rallyFactor = 1f, rallyLeft, swellFactor = 1f, swellLeft;

        /// <summary>Move speed factor from support units right now (1 with none).</summary>
        public float SupportSpeedFactor => AuraRules.SpeedFactor(hasteLeft > 0f ? hasteShare : 0f, rallyLeft > 0f ? rallyFactor : 1f);
        /// <summary>Fire-interval factor from support units right now (1 with none; below 1 is faster).</summary>
        public float SupportFireFactor => AuraRules.FireFactor(tempoLeft > 0f ? tempoShare : 0f, swellLeft > 0f ? swellFactor : 1f);

        void TickSupport(float dt)
        {
            if (hasteLeft > 0f) hasteLeft -= dt;
            if (tempoLeft > 0f) tempoLeft -= dt;
            if (rallyLeft > 0f) rallyLeft -= dt;
            if (swellLeft > 0f) swellLeft -= dt;
            if (def.aura == AuraKind.None) return;
            auraPulse -= dt;
            if (auraPulse > 0f) return;
            auraPulse = AuraRules.Pulse;
            if (phased || inGate || !AuraRules.Active(def, inField) || World.I == null) return;
            foreach (var u in World.I.units)
            {
                if (!u.alive || u.owner != owner || !AuraRules.Covers(def, Dist2D(u.Pos, Pos), u.radius)) continue;
                switch (def.aura)
                {
                    case AuraKind.Mend:
                        if (u != this && u.hp < u.maxHp) u.Heal(def.auraAmount * AuraRules.Pulse);
                        break;
                    case AuraKind.Haste:
                        u.hasteShare = u.hasteLeft > 0f ? Mathf.Max(u.hasteShare, def.auraAmount) : def.auraAmount;
                        u.hasteLeft = AuraRules.BoostHold;
                        break;
                    case AuraKind.Tempo:
                        u.tempoShare = u.tempoLeft > 0f ? Mathf.Max(u.tempoShare, def.auraAmount) : def.auraAmount;
                        u.tempoLeft = AuraRules.BoostHold;
                        break;
                }
            }
        }

        /// <summary>Overhaul, Rally and Swell: every friendly unit within the ability's radius, this one included.</summary>
        void SupportBurst(AbilityDef a)
        {
            foreach (var u in World.I.units)
            {
                if (!u.alive || u.owner != owner || Dist2D(u.Pos, Pos) - u.radius > a.radius) continue;
                switch (a.kind)
                {
                    case AbilityKind.Overhaul: u.AddRegrowth(a.amount, a.duration); break;
                    case AbilityKind.Rally: u.rallyFactor = Mathf.Max(u.rallyLeft > 0f ? u.rallyFactor : 1f, a.multiplier); u.rallyLeft = a.duration; break;
                    case AbilityKind.Swell: u.swellFactor = Mathf.Min(u.swellLeft > 0f ? u.swellFactor : 1f, a.multiplier); u.swellLeft = a.duration; break;
                }
            }
            Color c = a.kind == AbilityKind.Overhaul ? new Color(0.5f, 0.85f, 1f) : a.kind == AbilityKind.Rally ? new Color(1f, 0.8f, 0.4f) : new Color(0.8f, 0.7f, 1f);
            Fx.Play(FxType.Sparkle, Pos + Vector3.up * def.Height, c, a.radius * 0.5f, 14);
            Audio.Play(Sfx.Construct, Pos);
        }

        /// <summary>
        /// An unarmed unit near threats: backs off from one whose reach it is in (or nearly), and holds where it is while one
        /// is a little farther off. Workers and ordinary structures are no threat and don't stop it.
        /// </summary>
        /// <returns>True if a threat is close enough that the unit should not walk on.</returns>
        bool KeepClear()
        {
            Entity worst = null; float worstMargin = float.MaxValue;
            var w = World.I;
            foreach (var u in w.units)
            {
                if (!owner.IsEnemy(u.owner) || !u.alive || u.IsWorker || !u.def.CanFight || !u.Targetable || !w.CanSee(owner, u)) continue;
                float margin = u.EdgeDistance(Pos) - radius - u.Range;
                if (margin < worstMargin) { worstMargin = margin; worst = u; }
            }
            foreach (var b in w.buildings)
            {
                if (!owner.IsEnemy(b.owner) || !b.alive || !b.complete || !b.def.IsTurret || !w.CanSee(owner, b)) continue;
                float margin = Dist2D(Pos, b.ClosestPoint(Pos)) - radius - b.def.range;
                if (margin < worstMargin) { worstMargin = margin; worst = b; }
            }
            if (worst == null || worstMargin > AuraRules.WaitMargin) return false;
            if (worstMargin <= AuraRules.FleeMargin) { FleeFrom(worst.Pos); return true; }
            moving = false; path = null;
            return true;
        }

        /// <summary>Backs off straight away from a point; an attack-move is taken up again once clear.</summary>
        void FleeFrom(Vector3 threat)
        {
            Vector3? carryOn = order == OrderType.AttackMove ? destination : resumeTo;
            MoveTo(AuraRules.FleePoint(Pos, threat, World.I.width, World.I.height));
            resumeTo = carryOn;
        }

        /// <summary>An unarmed unit standing idle after backing off: back on its attack-move once no threat is near.</summary>
        void ResumeIfClear()
        {
            if (resumeTo == null || KeepClear() || order != OrderType.Idle) return;
            var to = resumeTo.Value;
            AttackMoveTo(to);
        }
    }
}

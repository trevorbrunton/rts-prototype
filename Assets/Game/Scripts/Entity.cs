using UnityEngine;

namespace RTS
{
    /// <summary>The faction regeneration trait. Numbers come from FactionDef in Defs.cs.</summary>
    public static class RegenRules
    {
        /// <summary>Health per second regained after <paramref name="sinceDamaged"/> seconds out of combat (0 before the delay).</summary>
        public static float PerSecond(FactionDef f, float maxHp, float sinceDamaged) =>
            f == null || !f.regenerates || sinceDamaged <= f.regenDelay ? 0f : maxHp * f.regenPercent + f.regenFlat;
    }

    /// <summary>The Drift's salvage trait: a kill returns a share of the victim's cost as ore. Numbers come from FactionDef.</summary>
    public static class SalvageRules
    {
        /// <summary>Ore the killer's faction strips from a wreck worth <paramref name="value"/> (only from enemies).</summary>
        public static float Ore(FactionDef killer, float value, bool victimIsEnemy) =>
            killer == null || !victimIsEnemy || value <= 0f ? 0f : value * killer.salvageShare;

        public static float Value(UnitDef u) => u.ore + u.flux;
        /// <summary>A structure under construction is worth what has gone into it so far.</summary>
        public static float Value(BuildingDef b, bool complete, float progress) =>
            (b.ore + b.flux) * (complete ? 1f : Mathf.Clamp01(progress));
    }

    /// <summary>
    /// The Seamkin's resonance fields: their main base and Sounding Posts project a field once complete. Their own units
    /// inside one deal more damage and mend; outside they get nothing. Numbers come from FactionDef and BuildingDef.
    /// </summary>
    public static class FieldRules
    {
        /// <summary>Whether a structure of this type and state, centred at <paramref name="center"/>, covers a point.</summary>
        public static bool Covers(BuildingDef d, bool complete, Vector3 center, Vector3 pos)
        {
            if (!complete || d.fieldRadius <= 0f) return false;
            float dx = pos.x - center.x, dz = pos.z - center.z;
            return dx * dx + dz * dz <= d.fieldRadius * d.fieldRadius;
        }

        /// <summary>Damage multiplier for a unit of this faction, inside one of its own fields or not.</summary>
        public static float DamageFactor(FactionDef f, bool inField) => inField && f != null ? 1f + f.fieldDamageBonus : 1f;

        /// <summary>Health mended per second inside a field (0 outside).</summary>
        public static float RegenPerSecond(FactionDef f, float maxHp, bool inField) => inField && f != null ? maxHp * f.fieldRegenPercent : 0f;

        /// <summary>Whether any structure of this faction projects a field (other factions skip the lookup).</summary>
        public static bool HasFields(FactionDef f)
        {
            if (f == null) return false;
            foreach (var b in f.buildings.Values) if (b.fieldRadius > 0f) return true;
            return false;
        }
    }

    /// <summary>Anything with an owner and hit points: units and buildings.</summary>
    public abstract class Entity : MonoBehaviour
    {
        public Player owner;
        /// <summary>Unique number for this entity within the session (for AI memory keyed by entity).</summary>
        public readonly int uid = ++lastUid;
        static int lastUid;
        public float hp, maxHp, armor;
        public ArmorType armorType;
        public float vision = 8f;
        public float radius = 0.5f;
        public bool alive = true;
        public bool visibleToLocal = true;
        public bool seenByLocal;          // structures stay on screen once discovered
        public float lastDamagedTime = -99f;
        /// <summary>
        /// Someone paid for this: a unit that came out of production or a structure a worker started. Only these give salvage;
        /// starting units and structures, scripted spawns and raid waves cost nothing.
        /// </summary>
        public bool paid;
        public GameObject selectionRing;
        Renderer[] renderers;

        public abstract string DisplayName { get; }
        public abstract string Description { get; }
        /// <summary>What a wreck of this is worth to a salvaging faction (SalvageRules).</summary>
        public abstract float SalvageValue { get; }
        public Vector3 Pos => transform.position;
        public bool IsOwnedBy(Player p) => owner == p;
        /// <summary>False while out of reach (a Seamkin unit phased into the Seam): nothing can target, see, hurt or stun it.</summary>
        public virtual bool Targetable => true;

        protected void CacheRenderers() => renderers = GetComponentsInChildren<Renderer>(true);

        /// <summary>Closest point of this entity's footprint to a world position (for range checks).</summary>
        public virtual Vector3 ClosestPoint(Vector3 from) => Pos;

        public float EdgeDistance(Vector3 from)
        {
            Vector3 c = ClosestPoint(from);
            c.y = 0; from.y = 0;
            float d = Vector3.Distance(from, c);
            return this is Unit ? d - radius : d;
        }

        public virtual void TakeDamage(float amount, Entity source) => TakeDamage(amount, source, source != null ? source.owner : null);

        /// <summary>Damage from a player with no unit or structure behind it (a faction power): the kill still counts for them.</summary>
        public void TakeDamageFrom(float amount, Player by) => TakeDamage(amount, null, by);

        void TakeDamage(float amount, Entity source, Player by)
        {
            if (!alive || !Targetable) return;   // a shot already on its way, splash or a stomp can't reach into the Seam
            hp -= amount;
            lastDamagedTime = World.I.elapsed;
            World.I.NotifyAttacked(this, source);
            if (source != null) OnAttacked(source);
            if (hp <= 0f)
            {
                if (by != null)
                {
                    var killer = by;
                    killer.kills++;
                    float salvage = SalvageRules.Ore(killer.faction, paid ? SalvageValue : 0f, killer.IsEnemy(owner));
                    if (salvage > 0f) { killer.ore += salvage; killer.salvaged += salvage; }
                    // faction power: the Compact for kills near their own structures, the Drift with salvage
                    if (killer.IsEnemy(owner)) FactionPowers.Earn(killer, FactionPowers.KillEarn(killer.faction, World.I.NearOwnStructure(killer, Pos, FactionPowers.DefenceRadius), salvage));
                }
                Die();
            }
        }

        protected virtual void OnAttacked(Entity source) { }

        public virtual void Die()
        {
            if (!alive) return;
            alive = false;
            hp = 0;
            Fx.Play(FxType.Explosion, Pos + Vector3.up * 0.6f, Color.white, Mathf.Clamp(radius * 1.6f, 0.8f, 4f));
            Audio.Play(this is Building ? Sfx.ExplodeBig : Sfx.Explode, Pos);
            World.I.Remove(this);
            Destroy(gameObject);
        }

        public void SetSelected(bool on)
        {
            if (selectionRing != null) selectionRing.SetActive(on && alive);
        }

        public void SetVisible(bool v)
        {
            if (visibleToLocal == v) return;
            visibleToLocal = v;
            if (renderers == null) CacheRenderers();
            foreach (var r in renderers)
                if (r != null && (selectionRing == null || r.gameObject != selectionRing)) r.enabled = v;
        }

        float regrowLeft, regrowRate;

        /// <summary>Restores health at once, up to the maximum.</summary>
        public void Heal(float amount)
        {
            if (!alive || amount <= 0f) return;
            hp = Mathf.Min(maxHp, hp + amount);
        }

        /// <summary>Restores <paramref name="total"/> health spread over <paramref name="seconds"/>.</summary>
        public void AddRegrowth(float total, float seconds)
        {
            if (seconds <= 0f) { Heal(total); return; }
            regrowRate = total / seconds; regrowLeft = seconds;
        }

        protected void Regenerate(float dt)
        {
            if (regrowLeft > 0f)
            {
                float step = Mathf.Min(dt, regrowLeft);
                regrowLeft -= step;
                Heal(regrowRate * step);
            }
            if (owner != null && hp < maxHp)
            {
                float rate = RegenRules.PerSecond(owner.faction, maxHp, World.I.elapsed - lastDamagedTime);
                if (rate > 0f) hp = Mathf.Min(maxHp, hp + rate * dt);
            }
        }

        /// <summary>Applies armour and bonus damage.</summary>
        public static float ComputeDamage(float baseDamage, bool hasBonus, float bonus, ArmorType bonusVs, Entity target) =>
            ComputeDamage(baseDamage, hasBonus, bonus, bonusVs, target.armorType, target.armor);

        /// <summary>The same rule from plain numbers, for planning without a target in the scene.</summary>
        public static float ComputeDamage(float baseDamage, bool hasBonus, float bonus, ArmorType bonusVs, ArmorType targetType, float targetArmor)
        {
            float dmg = baseDamage + (hasBonus && targetType == bonusVs ? bonus : 0f) - targetArmor;
            return Mathf.Max(0.5f, dmg);
        }
    }
}

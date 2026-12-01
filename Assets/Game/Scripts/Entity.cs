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
        public GameObject selectionRing;
        Renderer[] renderers;

        public abstract string DisplayName { get; }
        public abstract string Description { get; }
        public Vector3 Pos => transform.position;
        public bool IsOwnedBy(Player p) => owner == p;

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

        public virtual void TakeDamage(float amount, Entity source)
        {
            if (!alive) return;
            hp -= amount;
            lastDamagedTime = World.I.elapsed;
            World.I.NotifyAttacked(this, source);
            if (source != null) OnAttacked(source);
            if (hp <= 0f)
            {
                if (source != null && source.owner != null) source.owner.kills++;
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

using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    /// <summary>
    /// Adds up fighting power and what it is made of. Power is the square root of hit points times damage per second,
    /// so two groups compare roughly the way they would trade in a fight. Reused every think, so it never allocates.
    /// </summary>
    public sealed class ArmyTally
    {
        public float power, armoredPower;
        public float bonusVsLightPower, bonusVsArmoredPower;
        float lightArmorSum, armoredArmorSum;
        float unitPower, speedSum;   // units only (turrets don't move): power-weighted speed
        public int supply, count;

        public bool Known => power > 0f;
        public float ArmoredShare => power > 0f ? armoredPower / power : 0f;
        public float LightShare => power > 0f ? 1f - ArmoredShare : 0f;
        public float BonusVsLightShare => power > 0f ? bonusVsLightPower / power : 0f;
        public float BonusVsArmoredShare => power > 0f ? bonusVsArmoredPower / power : 0f;
        public float LightArmor => power - armoredPower > 0f ? lightArmorSum / (power - armoredPower) : 0f;
        public float ArmoredArmor => armoredPower > 0f ? armoredArmorSum / armoredPower : 0f;
        /// <summary>The units' speed, weighted by power (0 with no units): how fast the group as a whole can move.</summary>
        public float Speed => unitPower > 0f ? speedSum / unitPower : 0f;

        public void Clear()
        {
            power = armoredPower = bonusVsLightPower = bonusVsArmoredPower = lightArmorSum = armoredArmorSum = unitPower = speedSum = 0f;
            supply = count = 0;
        }

        public void Add(UnitDef def, float hp)
        {
            float p = CombatMath.Power(def, hp);
            power += p;
            unitPower += p; speedSum += p * def.speed;
            supply += def.supply; count++;
            if (def.armorType == ArmorType.Armored) { armoredPower += p; armoredArmorSum += def.armor * p; }
            else lightArmorSum += def.armor * p;
            if (def.hasBonus)
            {
                if (def.bonusVs == ArmorType.Light) bonusVsLightPower += p;
                else if (def.bonusVs == ArmorType.Armored) bonusVsArmoredPower += p;
            }
        }

        /// <summary>Makes this tally a copy of another.</summary>
        public void CopyFrom(ArmyTally o)
        {
            power = o.power; armoredPower = o.armoredPower; bonusVsLightPower = o.bonusVsLightPower; bonusVsArmoredPower = o.bonusVsArmoredPower;
            lightArmorSum = o.lightArmorSum; armoredArmorSum = o.armoredArmorSum; supply = o.supply; count = o.count;
            unitPower = o.unitPower; speedSum = o.speedSum;
        }

        /// <summary>A defensive structure: adds to power, not to the unit mix.</summary>
        public void AddTurret(BuildingDef def, float hp, float rangeBonus) => power += CombatMath.TurretPower(def, hp, rangeBonus);
    }

    public static class CombatMath
    {
        /// <summary>Damage per second against one armour type and armour value, bonus included.</summary>
        public static float Dps(UnitDef a, ArmorType vs, float armor) =>
            Entity.ComputeDamage(a.damage, a.hasBonus, a.bonusDamage, a.bonusVs, vs, armor) / Mathf.Max(0.1f, a.cooldown);

        /// <summary>
        /// Fighting value of one unit at the given hit points (plain damage, no bonus). Range counts: a clump of ranged
        /// units all fire at once while melee units queue up, so comparisons between factions stay fair.
        /// </summary>
        public static float Power(UnitDef d, float hp)
        {
            if (hp <= 0f) return 0f;
            return Mathf.Sqrt(hp * (1f + d.armor * 0.1f) * d.damage / Mathf.Max(0.1f, d.cooldown)) * (1f + 0.08f * d.range);
        }

        public static float TurretPower(BuildingDef b, float hp, float rangeBonus)
        {
            if (!b.IsTurret || hp <= 0f) return 0f;
            return Mathf.Sqrt(hp * b.damage / Mathf.Max(0.1f, b.cooldown)) * (1f + 0.05f * (b.range + rangeBonus - 6f));
        }
    }

    /// <summary>Picks units and production structures that answer the enemy army the AI has seen.</summary>
    public static class CounterPicker
    {
        /// <summary>Fighting value per resource spent against this enemy mix. Unknown enemies count as mostly light.</summary>
        public static float Value(UnitDef mine, ArmyTally enemy)
        {
            float armored = enemy.Known ? enemy.ArmoredShare : 0.25f;
            float lightArmor = enemy.Known ? enemy.LightArmor : 0.3f, heavyArmor = enemy.Known ? enemy.ArmoredArmor : 1.5f;
            float vsMyArmor = enemy.Known ? (mine.armorType == ArmorType.Armored ? enemy.BonusVsArmoredShare : enemy.BonusVsLightShare) : 0.25f;
            float dps = (1f - armored) * CombatMath.Dps(mine, ArmorType.Light, lightArmor) + armored * CombatMath.Dps(mine, ArmorType.Armored, heavyArmor);
            float hp = mine.hp * (1f + mine.armor * 0.1f) / (1f + 0.5f * vsMyArmor);
            return Mathf.Sqrt(hp * dps) / Mathf.Max(1f, mine.ore + mine.flux);
        }

        /// <summary>The best unit this structure can train against the enemy mix.</summary>
        public static UnitDef Best(FactionDef f, BuildingDef b, ArmyTally enemy)
        {
            UnitDef best = null; float bestV = float.MinValue;
            foreach (var id in b.trains)
            {
                var u = f.Unit(id);
                float v = Value(u, enemy);
                if (v > bestV) { bestV = v; best = u; }
            }
            return best;
        }

        /// <summary>Share of spending that should go to heavy (anti-armour) units.</summary>
        public static float HeavyShare(ArmyTally enemy)
        {
            if (!enemy.Known) return 0.3f;
            return Mathf.Clamp(0.2f + 0.7f * enemy.ArmoredShare, 0.15f, 0.85f);
        }

        public static int DesiredFoundries(ArmyTally enemy, AIProfile p, int bases)
        {
            int n = 1;
            if (p.counterPick && enemy.Known && enemy.ArmoredShare > 0.35f) n++;
            if (bases >= 3) n++;
            return Mathf.Clamp(n, 1, p.maxFoundries);
        }
    }

    public static class RetreatLogic
    {
        /// <summary>Retreat when the fight nearby is lost: our power below the enemy's times the ratio.</summary>
        public static bool ShouldRetreat(float mine, float enemy, float ratio) => enemy > 0f && mine < enemy * ratio;

        /// <summary>Enemies this much faster than us run a retreat down (AIProfile.escapeCheck).</summary>
        public const float OutrunMargin = 1.05f;
        /// <summary>A retreat this close to home reaches the defences before it is caught.</summary>
        public const float SafeRetreatDistance = 18f;

        /// <summary>
        /// Whether pulling back from a lost fight saves the army (AIProfile.escapeCheck): yes when we are about as fast
        /// as the enemy units in the fight, or home is close. Otherwise the retreat is run down from behind and every
        /// unit dies without firing, so the army does better to fight it out. Unknown speeds (0) never block a retreat.
        /// </summary>
        public static bool CanEscape(float ourSpeed, float enemySpeed, float distanceHome) =>
            ourSpeed <= 0f || enemySpeed <= 0f || enemySpeed <= ourSpeed * OutrunMargin || distanceHome <= SafeRetreatDistance;

        /// <summary>Attack with enough units and, if the enemy army has been seen, a clear edge over it.</summary>
        /// <summary>
        /// Recent enough knowledge to attack on: their army seen within 'freshness' seconds, or their base looked at
        /// within half that (an empty base is news too).
        /// </summary>
        public static bool IntelFresh(float now, float armySeenAt, float baseSeenAt, float freshness) =>
            now - armySeenAt <= freshness || now - baseSeenAt <= freshness * 0.5f;

        public static bool ReadyToAttack(float mine, float knownEnemy, int supply, int needSupply, float ratio) =>
            supply >= needSupply && (knownEnemy <= 0f || mine >= knownEnemy * ratio);
    }

    /// <summary>Defending at home (AIProfile.holdAtDefences).</summary>
    public static class DefenceLogic
    {
        /// <summary>
        /// Hold at the main base's defences instead of walking out: the attack is outside the main base's reach (beyond
        /// the threat radius, so it is at an outlying structure or on its way) and stronger than the home army with the
        /// main base's turrets. Once it comes close, or we are strong enough, everyone fights as usual.
        /// </summary>
        public static bool ShouldHold(float homeArmy, float homeWithDefences, float threat, float threatDistanceFromMain, float threatRadius) =>
            homeArmy > 0f && threat > homeWithDefences && threatDistanceFromMain > threatRadius * 0.75f;
    }

    public static class ExpansionPlanner
    {
        public static bool ShouldExpand(int workers, int bases, int pendingBases, AIProfile p, float elapsed, float ore, bool underThreat)
        {
            if (underThreat || pendingBases > 0 || bases >= p.maxBases || elapsed < p.expandAfter) return false;
            return workers >= bases * p.workersPerBase * 0.85f || ore >= p.expandOreBank;
        }

        /// <summary>
        /// Keeping ore back for a new base: while waiting to set off, and for the whole trip until the HQ is placed,
        /// whether or not it is affordable right now (spending would make it unaffordable on arrival).
        /// </summary>
        public static bool SavingForBase(bool tripActive, bool waitingToSetOff) => tripActive || waitingToSetOff;

        /// <summary>While saving, production spends only what is over the HQ's price, unless the base is under attack.</summary>
        public static bool MaySpend(bool saving, bool threat, float ore, float cost, float hqOre) =>
            !saving || threat || ore - cost >= hqOre;

        /// <summary>Index of the nearest free site that is closer to home than to the enemy, or -1.</summary>
        public static int ChooseSite(IReadOnlyList<Vector3> sites, IReadOnlyList<bool> free, Vector3 home, Vector3? enemy)
        {
            int best = -1; float bestD = float.MaxValue;
            for (int i = 0; i < sites.Count; i++)
            {
                if (!free[i]) continue;
                float dHome = Unit.Dist2D(sites[i], home);
                if (enemy.HasValue && Unit.Dist2D(sites[i], enemy.Value) < dHome) continue;
                if (dHome < bestD) { bestD = dHome; best = i; }
            }
            return best;
        }
    }

    public static class MicroLogic
    {
        /// <summary>Lower is a better target: quick to kill, dangerous, close.</summary>
        public static float FocusScore(UnitDef attacker, UnitDef target, float targetHp, float distance)
        {
            float ttk = targetHp / Mathf.Max(0.1f, CombatMath.Dps(attacker, target.armorType, target.armor));
            float threat = Mathf.Max(0.5f, target.damage / Mathf.Max(0.1f, target.cooldown));
            return ttk / threat + distance * 0.15f;
        }

        public static bool ShouldPullBack(float hp, float maxHp, bool threatened) => ShouldPullBack(hp, maxHp, threatened, 0.3f);
        public static bool ShouldPullBack(float hp, float maxHp, bool threatened, float hpFraction) => threatened && hp < maxHp * hpFraction;

        /// <summary>A unit pulled out of a fight rejoins once it has healed or the fight near it is over.</summary>
        public static bool ReleasePulledBack(float hp, float maxHp, float secondsAway, bool enemyNear, float minSeconds) =>
            secondsAway >= minSeconds && (hp >= maxHp * 0.7f || !enemyNear);
    }
}

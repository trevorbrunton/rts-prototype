using UnityEngine;

namespace RTS
{
    public enum AnchorAction { Keep, Anchor, Unanchor }

    /// <summary>Which upgrade the AI researches next, and when it can afford to.</summary>
    public static class ResearchPlanner
    {
        /// <summary>As below, with armour before weapons when <paramref name="armorFirst"/> (Armour 1, Weapons 1, Armour 2, Weapons 2).</summary>
        public static UpgradeType? Next(int weaponLevel, int armorLevel, bool weaponBusy, bool armorBusy, int maxLevel, bool armorFirst)
        {
            if (!armorFirst) return Next(weaponLevel, armorLevel, weaponBusy, armorBusy, maxLevel);
            // the same order with the two lines swapped: Armour 1, Weapons 1, Armour 2, Weapons 2
            var swapped = Next(armorLevel, weaponLevel, armorBusy, weaponBusy, maxLevel);
            return swapped == null ? (UpgradeType?)null : swapped == UpgradeType.Weapons ? UpgradeType.Armor : UpgradeType.Weapons;
        }

        /// <summary>
        /// The next research to start: the lowest level first, weapons before armour on a tie (Weapons 1, Armour 1,
        /// Weapons 2, Armour 2). Lines already being researched or at <paramref name="maxLevel"/> are skipped. Null: nothing.
        /// </summary>
        public static UpgradeType? Next(int weaponLevel, int armorLevel, bool weaponBusy, bool armorBusy, int maxLevel)
        {
            bool w = !weaponBusy && weaponLevel < maxLevel, a = !armorBusy && armorLevel < maxLevel;
            if (w && (!a || weaponLevel <= armorLevel)) return UpgradeType.Weapons;
            if (a) return UpgradeType.Armor;
            return null;
        }

        /// <summary>Start only with the cost plus a reserve in the bank, and never while saving ore for a new base.</summary>
        public static bool CanStart(int ore, int flux, float haveOre, float haveFlux, float reserve, bool saving) =>
            !saving && haveOre >= ore + reserve && haveFlux >= flux + reserve;

        /// <summary>Ore and flux kept back after paying for a level: level 2s wait for a fuller bank.</summary>
        public static float Reserve(AIProfile p, int level) => level <= 1 ? p.researchReserve : p.researchReserve * 2f + 50f;
    }

    /// <summary>Simple rules for when the AI uses its units' abilities. The controller supplies what each unit sees.</summary>
    public static class AbilityAI
    {
        /// <summary>Whether a unit can be mended or repaired: hurt (by the ability's own full-health test) and targetable, so not in the Seam.</summary>
        public static bool CanTreat(float hp, float maxHp, bool targetable) => targetable && hp < maxHp - 0.5f;

        /// <summary>Overclock with a target in range, and only with at least half health left after paying for it.</summary>
        public static bool ShouldOverclock(float hp, float maxHp, float hpCost, bool targetInRange) =>
            targetInRange && hp - hpCost >= maxHp * 0.5f;

        /// <summary>
        /// Anchor when holding ground (defending or in a standing fight) with enemies in anchored reach; unanchor when
        /// nothing is left in reach or the army is moving (an anchored unit can't follow, or retreat).
        /// </summary>
        /// <summary>An enemy that counts toward anchoring: a fighter within anchored reach. Workers (a scout) never do.</summary>
        public static bool InAnchorReach(bool isWorker, float edgeDistance, float reach) => !isWorker && edgeDistance <= reach;


        public static AnchorAction Anchor(bool anchored, int enemiesInAnchoredRange, bool holding, bool moving)
        {
            if (anchored) return enemiesInAnchoredRange == 0 || moving ? AnchorAction.Unanchor : AnchorAction.Keep;
            return enemiesInAnchoredRange > 0 && holding && !moving ? AnchorAction.Anchor : AnchorAction.Keep;
        }

        /// <summary>
        /// Target choice for Barbed Volley and Pounce, lower is better: a target the strike kills, then a heavy
        /// (<paramref name="preferHeavy"/>: Barbed Volley slows it) or, for Pounce, anything but a heavy, then the weakest,
        /// then the nearest.
        /// </summary>
        public static float StrikeScore(UnitDef target, float hp, float amount, float distance, bool preferHeavy = true) =>
            (hp <= amount ? 0f : 1000f) + ((target.role == UnitRole.Heavy) == preferHeavy ? 0f : 500f) + hp + distance * 0.5f;

        /// <summary>Dash to close a gap the unit can't shoot across yet but one dash will cross.</summary>
        public static bool ShouldDash(float distance, float attackRange, float dashRange) =>
            distance > attackRange + 1.5f && distance <= attackRange + dashRange;

        public static bool ShouldStomp(int enemiesInRadius, int minimum) => enemiesInRadius >= minimum;

        /// <summary>
        /// A support unit's area ability, from other friendly units in its radius (near; hurt = under 70% health) and enemy fighters
        /// within 10. Overhaul: two hurt. Rally: three near and in a fight or pulling back. Swell: two near and a fight on (self-play
        /// round support-1: with three, Overhaul came 1.3 times a match and Swell 0.7, as support units keep back from the front).
        /// </summary>
        public static bool ShouldBoost(AbilityKind kind, int near, int hurt, int foes, bool fleeing)
        {
            switch (kind)
            {
                case AbilityKind.Overhaul: return hurt >= 2;
                case AbilityKind.Rally: return near >= 3 && (foes >= 2 || fleeing);
                case AbilityKind.Swell: return near >= 2 && foes >= 1 && !fleeing;
                default: return false;
            }
        }

        /// <summary>Phase out of a fight that is killing the unit: under a third of its health with enemies close.</summary>
        public static bool ShouldPhaseEscape(float hp, float maxHp, int enemiesNear) => enemiesNear > 0 && hp < maxHp * 0.35f;

        /// <summary>Phase onto a ranged unit it can't reach yet but one phase will: it re-emerges beside it, unshot on the way.</summary>
        public static bool ShouldPhaseDive(float distance, float attackRange, float phaseRange, bool targetIsRanged) =>
            targetIsRanged && distance > attackRange + 1.5f && distance <= phaseRange;

        /// <summary>Worth a heal: missing three quarters of what the heal restores, or 40% of its health.</summary>
        public static bool NeedsHeal(float hp, float maxHp, float amount) => maxHp - hp >= Mathf.Min(amount * 0.75f, maxHp * 0.4f);

        /// <summary>
        /// Which hurt unit to heal (x = hp, y = max hp): the one missing the most health among those worth a heal of
        /// <paramref name="amount"/> (NeedsHeal). -1: none is. A bigger unit with a scratch never blocks a smaller one.
        /// </summary>
        public static int BestPatient(System.Collections.Generic.IReadOnlyList<Vector2> hurt, float amount)
        {
            int best = -1; float worst = 0f;
            for (int i = 0; i < hurt.Count; i++)
            {
                float missing = hurt[i].y - hurt[i].x;
                if (missing > worst && NeedsHeal(hurt[i].x, hurt[i].y, amount)) { worst = missing; best = i; }
            }
            return best;
        }
    }

    /// <summary>When an army waiting at home should go out anyway.</summary>
    /// <summary>What the army at home does this think: nothing, wait for a look at the enemy, or launch (and why).</summary>
    public enum LaunchKind { None, HoldForLook, Attack, MoveOut, Push }

    public static class MoveOutLogic
    {
        /// <summary>
        /// Whether to launch an attack, and which kind. Nothing while <paramref name="locked"/> (before the first attack
        /// time, in the lock after a retreat, defending, or already out). An ordinary attack needs the cooldown over;
        /// a move-out (idled or grown big) or a push (just beat off a real attack) skips it, whether or not the army is
        /// also ready. Any launch on stale news (<paramref name="needLook"/>) waits for a look at the enemy first.
        /// </summary>
        public static LaunchKind Launch(bool locked, bool ready, bool cooldownOver, bool moveOut, bool push, bool needLook)
        {
            if (locked) return LaunchKind.None;
            var kind = ready && cooldownOver ? LaunchKind.Attack : moveOut ? LaunchKind.MoveOut : push ? LaunchKind.Push : LaunchKind.None;
            return kind != LaunchKind.None && needLook ? LaunchKind.HoldForLook : kind;
        }

        /// <summary>
        /// Move out once the army at home is big enough to go whatever the odds, or has idled for <paramref name="idleLimit"/>
        /// seconds and isn't hopelessly outmatched by what we know of the enemy.
        /// </summary>
        public static bool ShouldMoveOut(int homeSupply, int moveOutSupply, float idleFor, float idleLimit, int minSupply, float mine, float knownEnemy, float minRatio) =>
            homeSupply >= minSupply && (homeSupply >= moveOutSupply || idleFor >= idleLimit && (knownEnemy <= 0f || mine >= knownEnemy * minRatio));

        /// <summary>Just beat off an attack at home: push on while still stronger than what we know of them.</summary>
        public static bool PushOn(float now, float defenceEndedAt, float window, int homeSupply, int minSupply, float mine, float knownEnemy) =>
            defenceEndedAt >= 0f && now - defenceEndedAt <= window && homeSupply >= minSupply && mine >= knownEnemy;
    }

    /// <summary>How long something has been idle without a break.</summary>
    public sealed class IdleClock
    {
        float since = -1f;

        /// <summary>Seconds idle so far (0 when not idle, or just become idle).</summary>
        public float Update(float now, bool idle)
        {
            if (!idle) { since = -1f; return 0f; }
            if (since < 0f) since = now;
            return now - since;
        }

        public void Reset() => since = -1f;

        /// <summary>Seconds idle as of the last Update, without changing anything (0 when not idle).</summary>
        public float Peek(float now) => since < 0f ? 0f : now - since;
    }
}

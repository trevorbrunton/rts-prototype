using UnityEngine;

namespace RTS
{
    public enum FightCall { Commit, Hold, Retreat }

    /// <summary>
    /// H5: a quick estimate of who wins a fight, from the same power numbers the AI already keeps (ArmyTally).
    /// A unit's power is sqrt(hp x dps), so a side's summed power squared is its fighting strength under Lanchester's
    /// square law (every unit can shoot, so numbers count twice). The odds are a logistic curve over the log of the
    /// strength ratio; stale knowledge of the enemy counts their side a little stronger. Pure: no random numbers.
    /// </summary>
    public static class FightPredictor
    {
        /// <summary>How sharply odds move with the strength ratio. 4 gives 67% at 1.2x power, 83% at 1.5x, 94% at 2x. Checked against 878 self-play fights (round fights-1, docs/research/arxiv/build-plan.md item E): a fitted 2.94 did no better on held-out fights.</summary>
        public const float Steep = 4f;
        /// <summary>The most stale intel adds to the enemy's estimated power (at twice the profile's intel freshness).</summary>
        public const float MaxUncertainty = 0.3f;

        /// <summary>Chance our side wins: 1 with nobody against us, 0 with nothing of ours there.</summary>
        public static float WinChance(float ours, float theirs, float uncertainty = 0f)
        {
            if (theirs <= 0f) return ours > 0f ? 1f : 0.5f;
            if (ours <= 0f) return 0f;
            float x = Mathf.Log(ours / (theirs * (1f + Mathf.Max(0f, uncertainty))));
            return 1f / (1f + Mathf.Exp(-Steep * x));
        }

        /// <summary>Share of our power left when we win (square law: sqrt(1 - (theirs/ours)^2)); 0 when we lose.</summary>
        public static float Survivors(float ours, float theirs)
        {
            if (ours <= 0f) return 0f;
            if (theirs <= 0f) return 1f;
            float r = theirs / ours;
            return r >= 1f ? 0f : Mathf.Sqrt(1f - r * r);
        }

        /// <summary>How much stale news of the enemy army inflates it: 0 when fresh, up to MaxUncertainty. 0 when freshness is 0 (Easy doesn't check).</summary>
        public static float Uncertainty(float intelAge, float freshness)
        {
            if (freshness <= 0f) return 0f;
            return MaxUncertainty * Mathf.Clamp01(intelAge / (2f * freshness));
        }

        /// <summary>Commit at or above <paramref name="commitAt"/>, retreat below <paramref name="retreatBelow"/>, hold between.</summary>
        public static FightCall Call(float winChance, float commitAt, float retreatBelow) =>
            winChance < retreatBelow ? FightCall.Retreat : winChance >= commitAt ? FightCall.Commit : FightCall.Hold;

        /// <summary>The retreat bar for a faction whose kills pay salvage back (the Drift): lower, as AIKnobs.RetreatRatio does for the ratio.</summary>
        public static float RetreatBar(float retreatBelow, bool salvageTrades, float salvageShare) =>
            salvageTrades ? retreatBelow * (1f - Mathf.Clamp01(salvageShare)) : retreatBelow;
    }
}

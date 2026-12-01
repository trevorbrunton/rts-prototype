using UnityEngine;

namespace RTS
{
    /// <summary>
    /// The rules behind the extra AIProfile knobs (greed, grudge, mood, reaction delay, mistakes, flanking, home guard,
    /// map control, faction know-how). Pure numbers, no scene. Each rule is the identity at the knob's default, so the
    /// classic AI is unchanged until a knob is set.
    /// </summary>
    public static class AIKnobs
    {
        /// <summary>
        /// Greed -1..1. Greedy: expands sooner (expandAfter down to 60%), on a smaller bank, to one more base at 0.5 or
        /// above, with up to 6 more workers. Cautious: the reverse, and one base fewer (never below one) at -0.5 or below.
        /// </summary>
        public static void ApplyGreed(AIProfile p, float greed)
        {
            greed = Mathf.Clamp(greed, -1f, 1f);
            p.greed = greed;
            if (greed == 0f) return;
            p.expandAfter *= 1f - 0.4f * greed;
            p.expandOreBank *= 1f - 0.3f * greed;
            if (greed >= 0.5f) p.maxBases += 1;
            else if (greed <= -0.5f) p.maxBases = Mathf.Max(1, p.maxBases - 1);
            p.maxWorkers = Mathf.Max(8, p.maxWorkers + Mathf.RoundToInt(6f * greed));
        }

        /// <summary>
        /// How the match feels to the AI, -1 (losing badly) to 1 (winning big), from what it knows: army supply against
        /// the enemy supply it has seen, and bases against the enemy bases it has seen.
        /// </summary>
        public static float Mood(int mySupply, int enemySupply, int myBases, int enemyBases)
        {
            float army = (mySupply - enemySupply) / (float)Mathf.Max(20, mySupply + enemySupply);
            return Mathf.Clamp(army * 1.5f + 0.25f * (myBases - enemyBases), -1f, 1f);
        }

        /// <summary>"desperate", "cocky" or "steady", for logs and later for taunts.</summary>
        public static string MoodName(float mood) => mood <= -0.5f ? "desperate" : mood >= 0.5f ? "cocky" : "steady";

        /// <summary>
        /// How far a rival's hold bar drops with its mood: nothing while steady (|mood| under 0.5), then up to 0.2 x swing
        /// when desperate (throws what it has) and 0.12 x swing when cocky (overconfident). Never negative.
        /// </summary>
        public static float MoodHoldDrop(float mood, float swing)
        {
            if (swing <= 0f) return 0f;
            float excess = Mathf.Max(0f, Mathf.Abs(mood) - 0.5f) * 2f;   // 0 at 0.5, 1 at 1
            return swing * excess * (mood < 0f ? 0.2f : 0.12f);
        }

        /// <summary>Whether the army answers an attack at home yet: at once with no delay, else once it has lasted the delay.</summary>
        public static bool Responds(bool threat, float threatSince, float now, float delay) =>
            threat && (delay <= 0f || now - threatSince >= delay);

        /// <summary>Units of a launching army that stay home (homeGuardShare) or go at a second target (flankShare), rounded down.</summary>
        public static int ShareOf(int count, float share) => share <= 0f ? 0 : Mathf.Clamp(Mathf.FloorToInt(count * Mathf.Min(share, 0.5f)), 0, count);

        /// <summary>
        /// How far from the main base the army waits: 9 (today) plus mapControl times half the way to the map centre.
        /// </summary>
        public static float RallyDistance(float mapControl, float homeToCentre) =>
            9f + Mathf.Clamp01(mapControl) * Mathf.Max(0f, homeToCentre * 0.5f - 9f);

        /// <summary>Salvage trades: a Drift army that strips its kills accepts worse odds before retreating (ratio x (1 - share)).</summary>
        public static float RetreatRatio(float ratio, bool salvageTrades, float salvageShare) =>
            salvageTrades ? ratio * (1f - Mathf.Clamp01(salvageShare)) : ratio;

        /// <summary>Field fighting: power counts the field's damage bonus inside our own field (power grows with the root of damage).</summary>
        public static float FieldPower(float power, bool fieldFighting, bool inField, float damageBonus) =>
            fieldFighting && inField && damageBonus > 0f ? power * Mathf.Sqrt(1f + damageBonus) : power;

        /// <summary>
        /// Grudge: a target near where we were last hurt counts up to (1 + grudge) times, fading over
        /// <see cref="GrudgeMemory"/> seconds and over 12 units of distance.
        /// </summary>
        public static float GrudgeFactor(float grudge, float distanceToHurt, float secondsSince)
        {
            if (grudge <= 0f || secondsSince < 0f || secondsSince > GrudgeMemory || distanceToHurt > 12f) return 1f;
            return 1f + grudge * (1f - secondsSince / GrudgeMemory) * (1f - distanceToHurt / 12f);
        }

        public const float GrudgeMemory = 180f;
    }
}

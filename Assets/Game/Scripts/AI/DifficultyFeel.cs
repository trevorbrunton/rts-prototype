using UnityEngine;

namespace RTS
{
    /// <summary>
    /// ML phase 4: how a difficulty feels, set by human-like limits instead of resource cheats. Reaction delay (how long
    /// an attack at home goes unanswered), mistake rate (thinks where it forgets to top up production or misses the
    /// moment to launch), adaptation delay (how far its counter-picks lag behind what it has seen) and a later first
    /// scout. Opt-in: the classic difficulties are unchanged until a feel is applied (self-play: -rts-feel / FEEL=1),
    /// so balance baselines don't move. The numbers here are starting points for training round T4 to tune.
    /// </summary>
    public struct DifficultyFeel
    {
        public float reactionDelay, mistakeRate, adaptDelay, scoutDelay;

        public DifficultyFeel(float reactionDelay, float mistakeRate, float adaptDelay, float scoutDelay)
        {
            this.reactionDelay = reactionDelay; this.mistakeRate = mistakeRate; this.adaptDelay = adaptDelay; this.scoutDelay = scoutDelay;
        }

        /// <summary>The starting feel for each difficulty: Easy is slow and forgetful, Hard nearly sharp.</summary>
        public static DifficultyFeel For(Difficulty d)
        {
            switch (d)
            {
                case Difficulty.Easy: return new DifficultyFeel(6f, 0.15f, 0f, 20f);   // Easy doesn't counter-pick, so no adaptation to delay
                case Difficulty.Hard: return new DifficultyFeel(1f, 0.02f, 15f, 0f);
                default: return new DifficultyFeel(3f, 0.06f, 45f, 10f);
            }
        }

        /// <summary>Sets the profile's knobs to this feel (the first scout leaves scoutDelay seconds later).</summary>
        public void Apply(AIProfile p)
        {
            p.reactionDelay = Mathf.Max(0f, reactionDelay);
            p.mistakeRate = Mathf.Clamp01(mistakeRate);
            p.adaptDelay = Mathf.Max(0f, adaptDelay);
            p.scoutTime += Mathf.Max(0f, scoutDelay);
        }

        public override string ToString()
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            return "delay=" + reactionDelay.ToString("0.#", inv) + " mistakes=" + mistakeRate.ToString("0.##", inv) +
                   " adapt=" + adaptDelay.ToString("0", inv) + " scoutDelay=" + scoutDelay.ToString("0", inv);
        }
    }

    /// <summary>
    /// A simple skill estimate for picking the next mission's difficulty: an Elo-style rating that rises with wins and
    /// falls with losses, weighed by how hard the opponent was. Each difficulty has a rating; the suggestion is the one
    /// the player beats closest to <see cref="TargetWinChance"/> of the time. Pure numbers, saved as one float.
    /// </summary>
    public static class SkillEstimate
    {
        public const float Start = 1000f;
        public const float TargetWinChance = 0.6f;

        /// <summary>The rating each difficulty plays at.</summary>
        public static float RatingOf(Difficulty d) => d == Difficulty.Easy ? 850f : d == Difficulty.Hard ? 1200f : 1000f;

        /// <summary>The chance a player of this rating beats that difficulty.</summary>
        public static float WinChance(float rating, Difficulty d) => 1f / (1f + Mathf.Pow(10f, (RatingOf(d) - rating) / 400f));

        /// <summary>
        /// The rating after one result: win 1, loss 0 (a quit counts as a loss). Moves faster over the first 5
        /// missions, so a new player finds their level quickly.
        /// </summary>
        public static float Update(float rating, Difficulty d, bool won, int missionsPlayed)
        {
            float k = missionsPlayed < 5 ? 64f : 32f;
            return rating + k * ((won ? 1f : 0f) - WinChance(rating, d));
        }

        /// <summary>The difficulty whose win chance is closest to the target (ties go to the easier one).</summary>
        public static Difficulty Suggest(float rating)
        {
            var best = Difficulty.Easy; float gap = float.MaxValue;
            foreach (var d in new[] { Difficulty.Easy, Difficulty.Normal, Difficulty.Hard })
            {
                float g = Mathf.Abs(WinChance(rating, d) - TargetWinChance);
                if (g < gap - 1e-6f) { gap = g; best = d; }
            }
            return best;
        }
    }
}

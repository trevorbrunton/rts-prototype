using UnityEngine;

namespace RTS
{
    public enum CurveShape { Linear, Smooth, Logistic }

    /// <summary>
    /// A response curve: maps one input (a power ratio, a share of a target, seconds idle over a limit) to a 0..1 desire.
    /// Linear and Smooth rise from 0 at <see cref="from"/> to 1 at <see cref="to"/> (Smooth eases in and out); Logistic
    /// is an S around the midpoint whose steepness is <see cref="steep"/>. A curve with from &gt; to falls instead of rising;
    /// one with from == to is a rising step at that point.
    /// Plain numbers, so a rival's curves can be tuned like any other profile value.
    /// </summary>
    public struct UtilityCurve
    {
        public CurveShape shape;
        public float from, to, steep;

        public UtilityCurve(CurveShape shape, float from, float to, float steep = 8f)
        {
            this.shape = shape; this.from = from; this.to = to; this.steep = steep;
        }

        public static UtilityCurve Linear(float from, float to) => new UtilityCurve(CurveShape.Linear, from, to);
        public static UtilityCurve Smooth(float from, float to) => new UtilityCurve(CurveShape.Smooth, from, to);
        public static UtilityCurve Logistic(float from, float to, float steep = 8f) => new UtilityCurve(CurveShape.Logistic, from, to, steep);

        public float Eval(float x)
        {
            if (Mathf.Approximately(from, to)) return x >= to ? 1f : 0f;
            float t = (x - from) / (to - from);
            switch (shape)
            {
                case CurveShape.Smooth:
                    t = Mathf.Clamp01(t);
                    return t * t * (3f - 2f * t);
                case CurveShape.Logistic:
                    // S around t = 0.5, scaled so t = 0 and t = 1 land on (almost) 0 and 1
                    return Mathf.Clamp01(1f / (1f + Mathf.Exp(-steep * (t - 0.5f))));
                default:
                    return Mathf.Clamp01(t);
            }
        }

        public override string ToString() => shape.ToString().ToLowerInvariant() + "(" + from.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + ".." +
                                             to.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + ")";
    }

    /// <summary>
    /// Utility scoring: an option's score is the product of its considerations (each 0..1), so any one at zero vetoes
    /// it. Products of many factors sink toward zero, so the product is compensated for the number of factors
    /// (Dave Mark's make-up factor) and options with different numbers of considerations still compare fairly.
    /// </summary>
    public static class Utility
    {
        public static float Combine(float a, float b) => Compensate(a * b, 2);
        public static float Combine(float a, float b, float c) => Compensate(a * b * c, 3);

        public static float Compensate(float product, int factors)
        {
            if (factors <= 1 || product <= 0f) return Mathf.Clamp01(product);
            float mod = 1f - 1f / factors;
            float makeUp = (1f - product) * mod;
            return Mathf.Clamp01(product + makeUp * product);
        }

        /// <summary>
        /// Picks one of the first <paramref name="count"/> scores. Temperature 0 (or less) takes the best (the first on
        /// a tie); above 0 any option may be picked, the better ones more often (softmax): 0.05 is nearly always the best,
        /// 0.5 is close to even. Draws one random number when the temperature is above 0 and there is more than one option, none otherwise.
        /// </summary>
        public static int SoftPick(float[] scores, int count, float temperature, System.Random rng)
        {
            if (count <= 0) return -1;
            int best = 0;
            for (int i = 1; i < count; i++) if (scores[i] > scores[best]) best = i;
            if (temperature <= 0f || count == 1) return best;
            float max = scores[best], sum = 0f;
            for (int i = 0; i < count; i++) sum += Mathf.Exp((scores[i] - max) / temperature);
            double roll = rng.NextDouble() * sum;
            for (int i = 0; i < count; i++)
            {
                roll -= Mathf.Exp((scores[i] - max) / temperature);
                if (roll <= 0) return i;
            }
            return count - 1;
        }
    }
}

using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace RTS
{
    /// <summary>
    /// The parts of a self-play match that can be randomised (domain randomisation), so tuning doesn't fit one
    /// fixed map, one fixed opening and two perfect opponents. Map: a few extra rocks, mirrored. Starts: who gets
    /// which corner. Resources: starting ore and the ore at each base site. Noise: human-like slips. Builds: an
    /// opening from a pool. Personality: aggression, risk and patience. Jitter: every unit and structure stat moved
    /// up to 5% (training only). Events: mid-match surprises that hit both sides alike.
    /// </summary>
    [System.Flags]
    public enum PerturbKind
    {
        None = 0, Map = 1, Starts = 2, Resources = 4, Noise = 8, Builds = 16, Personality = 32, Jitter = 64, Events = 128,
    }

    public static class PerturbKinds
    {
        /// <summary>Evaluation: everything that keeps the game's own rules (no stat jitter, no events).</summary>
        public const PerturbKind Eval = PerturbKind.Map | PerturbKind.Starts | PerturbKind.Resources | PerturbKind.Noise | PerturbKind.Builds | PerturbKind.Personality;
        public const PerturbKind Train = Eval | PerturbKind.Jitter | PerturbKind.Events;

        /// <summary>"off", "eval", "train" or a comma list such as "map,starts,noise". Null or empty is off.</summary>
        public static PerturbKind Parse(string s)
        {
            if (string.IsNullOrEmpty(s) || s == "off" || s == "none") return PerturbKind.None;
            if (s == "eval") return Eval;
            if (s == "train") return Train;
            var k = PerturbKind.None;
            foreach (var part in s.Split(','))
            {
                var name = part.Trim();
                if (name.Length == 0) continue;
                bool found = false;
                foreach (PerturbKind v in System.Enum.GetValues(typeof(PerturbKind)))
                    if (v != PerturbKind.None && string.Equals(v.ToString(), name, System.StringComparison.OrdinalIgnoreCase)) { k |= v; found = true; }
                if (!found) throw new System.ArgumentException("unknown perturbation '" + name + "' (map, starts, resources, noise, builds, personality, jitter, events, or eval/train/off)");
            }
            return k;
        }
    }

    /// <summary>One match's variations, all drawn from its seed. Sample(None, seed) is the classic match.</summary>
    public sealed class MatchVariation
    {
        /// <summary>Read by Scenarios.BuildSkirmish while a self-play match is set up; null otherwise.</summary>
        public static MatchVariation Current;

        /// <summary>Base site pairs on Ridgeline: the two main bases, then three pairs of expansions.</summary>
        public const int SitePairs = 4;

        public PerturbKind kinds;
        public int seed;
        public bool swapStarts;
        public int extraRocks;
        public readonly float[] startOre = { 50f, 50f };
        /// <summary>Ore multiplier per site pair: sites 2i and 2i+1 (each side's copy) share siteOreScale[i].</summary>
        public readonly float[] siteOreScale = { 1f, 1f, 1f, 1f };
        public readonly OpponentNoise[] noise = new OpponentNoise[2];
        public readonly int[] buildOrder = new int[2];
        public readonly Personality[] personality = new Personality[2];
        public readonly List<MatchEvent> events = new List<MatchEvent>();

        public bool Has(PerturbKind k) => (kinds & k) != 0;
        public float OreScaleForSite(int siteIndex) => siteIndex / 2 < siteOreScale.Length ? siteOreScale[siteIndex / 2] : 1f;

        /// <summary>A random stream per part, so turning one part on or off never reshuffles another.</summary>
        public static System.Random Stream(int seed, int salt) => new System.Random(unchecked(seed * 7349 + salt * 104729 + 101));

        public System.Random MapStream() => Stream(seed, 1);
        public System.Random JitterStream() => Stream(seed, 7);

        public static MatchVariation Sample(PerturbKind kinds, int seed)
        {
            var v = new MatchVariation { kinds = kinds, seed = seed };
            if (v.Has(PerturbKind.Map)) v.extraRocks = Stream(seed, 2).Next(0, 5);
            if (v.Has(PerturbKind.Starts)) v.swapStarts = Stream(seed, 3).NextDouble() < 0.5;
            if (v.Has(PerturbKind.Resources))
            {
                var r = Stream(seed, 4);
                for (int i = 0; i < 2; i++) v.startOre[i] = 30 + 5 * r.Next(0, 13);   // 30..90 in steps of 5
                v.siteOreScale[0] = Range(r, 0.9f, 1.1f);
                for (int i = 1; i < SitePairs; i++) v.siteOreScale[i] = Range(r, 0.75f, 1.25f);
            }
            if (v.Has(PerturbKind.Noise))
            {
                var r = Stream(seed, 5);
                for (int i = 0; i < 2; i++) v.noise[i] = OpponentNoise.Sample(r);
            }
            if (v.Has(PerturbKind.Builds))
            {
                var r = Stream(seed, 6);
                for (int i = 0; i < 2; i++) v.buildOrder[i] = r.Next(0, BuildOrderPool.Names.Length);
            }
            if (v.Has(PerturbKind.Personality))
            {
                var r = Stream(seed, 8);
                for (int i = 0; i < 2; i++) v.personality[i] = Personality.Sample(r);
            }
            if (v.Has(PerturbKind.Events)) v.events.AddRange(MatchEvents.Schedule(Stream(seed, 9)));
            return v;
        }

        static float Range(System.Random r, float lo, float hi) => (float)System.Math.Round(lo + (hi - lo) * r.NextDouble(), 3);

        /// <summary>One token per part, for the result line ("none" for the classic match).</summary>
        public string Describe()
        {
            var inv = CultureInfo.InvariantCulture;
            var parts = new List<string>();
            if (Has(PerturbKind.Map)) parts.Add("rocks=" + extraRocks);
            if (Has(PerturbKind.Starts)) parts.Add("swap=" + (swapStarts ? 1 : 0));
            if (Has(PerturbKind.Resources))
            {
                parts.Add("ore=" + startOre[0].ToString("0", inv) + "/" + startOre[1].ToString("0", inv));
                var s = new string[siteOreScale.Length];
                for (int i = 0; i < s.Length; i++) s[i] = siteOreScale[i].ToString("0.00", inv);
                parts.Add("sites=" + string.Join("/", s));
            }
            if (Has(PerturbKind.Noise)) parts.Add("noise=" + noise[0].Level.ToString("0.00", inv) + "/" + noise[1].Level.ToString("0.00", inv));
            if (Has(PerturbKind.Builds)) parts.Add("build=" + BuildOrderPool.Names[buildOrder[0]] + "/" + BuildOrderPool.Names[buildOrder[1]]);
            if (Has(PerturbKind.Personality) || !personality[0].IsNeutral || !personality[1].IsNeutral) parts.Add("pers=" + personality[0] + "/" + personality[1]);
            if (Has(PerturbKind.Jitter)) parts.Add("jitter=1");
            if (Has(PerturbKind.Events) || events.Count > 0) parts.Add("events=" + MatchEvents.Describe(events));
            return parts.Count == 0 ? "none" : string.Join(" ", parts);
        }
    }

    /// <summary>
    /// Human-like slips for a computer player: a slower, uneven reaction (extra delay before each decision), misclicks
    /// (army orders land up to misclickRadius off), sloppy micro (some decisions skip micro and abilities) and worker
    /// lapses (some decisions forget workers). The default value has none of them.
    /// </summary>
    public struct OpponentNoise
    {
        public const float MaxReactionDelay = 1.5f;
        public float reactionDelay;     // up to this many extra seconds before each decision
        public float misclickChance, misclickRadius;
        public float microLapse;        // chance a decision skips micro and abilities
        public float workerLapse;       // chance a decision skips worker training and management

        public bool Active => reactionDelay > 0f || misclickChance > 0f || microLapse > 0f || workerLapse > 0f;
        /// <summary>0 (sharp) to 1 (sloppy), for logs.</summary>
        public float Level => Mathf.Clamp01(reactionDelay / MaxReactionDelay);

        /// <summary>A random player: one sloppiness level drives every slip, so sloppy players are sloppy everywhere.</summary>
        public static OpponentNoise Sample(System.Random r)
        {
            float level = (float)r.NextDouble();
            return new OpponentNoise
            {
                reactionDelay = level * MaxReactionDelay,
                misclickChance = level * 0.25f, misclickRadius = 4f,
                microLapse = level * 0.4f, workerLapse = level * 0.3f,
            };
        }

        public float ThinkDelay(System.Random r) => reactionDelay > 0f ? reactionDelay * (float)r.NextDouble() : 0f;

        public static bool Lapse(System.Random r, float chance) => chance > 0f && r.NextDouble() < chance;

        public Vector3 Misclick(System.Random r, Vector3 p)
        {
            if (misclickChance <= 0f || r.NextDouble() >= misclickChance) return p;
            double a = r.NextDouble() * System.Math.PI * 2, d = System.Math.Sqrt(r.NextDouble()) * misclickRadius;
            return new Vector3(p.x + (float)(System.Math.Cos(a) * d), p.y, p.z + (float)(System.Math.Sin(a) * d));
        }
    }

    /// <summary>
    /// Commander personality dials, each -1..1 (0 is the difficulty's own play). Aggression: attacks sooner and
    /// moves out with less. Risk: attacks and stays in fights at worse odds, expands sooner. Patience: waits longer
    /// between attacks and idles longer before moving out, with a bigger first army.
    /// </summary>
    public struct Personality
    {
        public float aggression, risk, patience;

        public Personality(float aggression, float risk, float patience)
        {
            this.aggression = Mathf.Clamp(aggression, -1f, 1f);
            this.risk = Mathf.Clamp(risk, -1f, 1f);
            this.patience = Mathf.Clamp(patience, -1f, 1f);
        }

        public bool IsNeutral => aggression == 0f && risk == 0f && patience == 0f;

        public static Personality Sample(System.Random r) =>
            new Personality(Round((float)(r.NextDouble() * 2 - 1)), Round((float)(r.NextDouble() * 2 - 1)), Round((float)(r.NextDouble() * 2 - 1)));

        static float Round(float x) => Mathf.Round(x * 100f) / 100f;

        /// <summary>"a,r,p", e.g. "0.5,-1,0". Values are clamped to -1..1.</summary>
        public static bool TryParse(string s, out Personality p)
        {
            p = default;
            if (string.IsNullOrEmpty(s)) return false;
            var parts = s.Split(',');
            if (parts.Length != 3) return false;
            var v = new float[3];
            for (int i = 0; i < 3; i++)
                if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i]) || float.IsNaN(v[i]) || float.IsInfinity(v[i])) return false;
            p = new Personality(v[0], v[1], v[2]);
            return true;
        }

        public void Apply(AIProfile p)
        {
            if (IsNeutral) return;
            p.firstAttackTime *= 1f - 0.25f * aggression;
            p.moveOutSupply = Mathf.Max(p.moveOutMinSupply, Mathf.RoundToInt(p.moveOutSupply * (1f - 0.2f * aggression)));
            p.attackSupplyStep = Mathf.Max(1, Mathf.RoundToInt(p.attackSupplyStep * (1f - 0.3f * aggression)));
            if (aggression > 0.5f && p.harassTime > 0f) p.harassInterval *= 1f - 0.3f * aggression;

            p.attackPowerRatio *= 1f - 0.2f * risk;
            p.retreatRatio *= 1f - 0.25f * risk;
            p.expandAfter *= 1f - 0.3f * risk;
            p.moveOutRatio *= 1f - 0.2f * risk;

            p.idleMoveOut *= 1f + 0.4f * patience;
            p.attackCooldown *= 1f + 0.3f * patience;
            p.firstAttackSupply = Mathf.Max(4, Mathf.RoundToInt(p.firstAttackSupply * (1f + 0.3f * patience)));
        }

        public override string ToString() =>
            aggression.ToString("0.##", CultureInfo.InvariantCulture) + "," + risk.ToString("0.##", CultureInfo.InvariantCulture) + "," + patience.ToString("0.##", CultureInfo.InvariantCulture);
    }

    /// <summary>Openings a computer player can be handed for a match. Index 0 is the difficulty's own.</summary>
    public static class BuildOrderPool
    {
        public static readonly string[] Names = { "standard", "fast-expand", "two-rax", "tech", "turtle" };

        public static void Apply(AIProfile p, int index)
        {
            switch (index <= 0 || index >= Names.Length ? "standard" : Names[index])
            {
                case "fast-expand":   // greedy: second base early, production later
                    p.expandAfter *= 0.55f;
                    p.barracksAtWorkers += 2;
                    p.secondBarracksAtWorkers += 3;
                    p.firstAttackTime *= 1.15f;
                    break;
                case "two-rax":       // early pressure: two barracks quickly, an early, smaller first attack
                    p.barracksAtWorkers = Mathf.Max(6, p.barracksAtWorkers - 2);
                    p.secondBarracksAtWorkers = Mathf.Min(p.secondBarracksAtWorkers, p.barracksAtWorkers + 1);
                    p.maxBarracks = Mathf.Max(p.maxBarracks, 2);
                    p.firstAttackTime *= 0.75f;
                    p.firstAttackSupply = Mathf.Max(6, Mathf.RoundToInt(p.firstAttackSupply * 0.75f));
                    p.foundryAtWorkers += 4;
                    break;
                case "tech":          // heavy units and research first
                    p.foundryAtWorkers = Mathf.Max(p.barracksAtWorkers, p.foundryAtWorkers - 3);
                    p.prioritiseResearch = p.researchMaxLevel > 0;
                    p.researchAfter = 0f;
                    p.firstAttackTime *= 1.1f;
                    break;
                case "turtle":        // defend, then one big push
                    p.turretsPerBase += 1;
                    p.firstAttackTime *= 1.3f;
                    p.firstAttackSupply = Mathf.RoundToInt(p.firstAttackSupply * 1.4f);
                    p.idleMoveOut *= 1.3f;
                    break;
            }
        }
    }
}

using UnityEngine;

namespace RTS
{
    /// <summary>The big choice an AI makes each think when the strategy layer is on (H2).</summary>
    public enum Stance { BuildUp, Attack, Expand, Tech, Raid, Defend }

    /// <summary>What the strategy layer looks at. Plain numbers, filled by AIController each think.</summary>
    public struct StrategyInputs
    {
        /// <summary>Our home army's power over the known enemy's (power and turrets at part weight), over the profile's attack ratio; 2 when nothing is known.</summary>
        public float edge;
        /// <summary>The fight predictor's chance that our home army wins against what we know (H5); negative when the predictor is off.</summary>
        public float winChance;
        /// <summary>Home army supply over the supply the next attack waits for.</summary>
        public float armyFill;
        /// <summary>Seconds the home army has idled, over the profile's idleMoveOut.</summary>
        public float idle;
        public int armySupply, minArmySupply;
        /// <summary>An attack is allowed now: no first-attack wait, retreat lock, cooldown or defence in the way.</summary>
        public bool attackOpen;
        public string attackLock;
        /// <summary>An enemy attack at home that the army answers, and its power over what defends there.</summary>
        public bool threat;
        public float threatShare;
        /// <summary>Workers over the workers our bases can use (bases x workersPerBase).</summary>
        public float saturation;
        /// <summary>Ore in the bank over the profile's expandOreBank.</summary>
        public float bank;
        /// <summary>A new base can be started: below the base cap, none on the way, late enough, a free site.</summary>
        public bool canExpand;
        public string expandLock;
        /// <summary>A research level can be started now (a free research structure, a level left, late enough).</summary>
        public bool canResearch;
        public string researchLock;
        /// <summary>Raiders ready at home, raids allowed, and the enemy base known.</summary>
        public bool canRaid;
        public string raidLock;
        /// <summary>Seconds since the last raid went out, over the profile's harassInterval.</summary>
        public float sinceRaid;
        /// <summary>The army is maxed out or past moveOutSupply: it goes whatever the odds (as the classic AI does).</summary>
        public bool mustMoveOut;
        /// <summary>boredMoveOut: the home army has idled past idleMoveOut with at least moveOutRatio of the known enemy's power,
        /// so it goes whatever the odds (the classic AI's idle move-out). Only set when the profile turns it on.</summary>
        public bool boredOut;
    }

    /// <summary>
    /// A personality for the strategy layer: one weight per stance (how much it likes that stance, all else equal).
    /// The considerations are the same for everyone; a rival differs by its weights, so self-play search tunes six
    /// numbers per rival instead of hand-written rules. Weights near 1 keep the scores comparable with the
    /// confidence thresholds.
    /// </summary>
    public sealed class StrategyPreset
    {
        public string name;
        public float buildUp = 1f, attack = 1f, expand = 1f, tech = 1f, raid = 1f, defend = 1f;

        public float Weight(Stance s)
        {
            switch (s)
            {
                case Stance.Attack: return attack;
                case Stance.Expand: return expand;
                case Stance.Tech: return tech;
                case Stance.Raid: return raid;
                case Stance.Defend: return defend;
                default: return buildUp;
            }
        }

        /// <summary>
        /// This preset with the profile's stance tilts applied (each weight times its tilt). All tilts at 1 (the default)
        /// return this same preset, so nothing changes. Defending is never tilted.
        /// </summary>
        public StrategyPreset Tilted(AIProfile p)
        {
            if (p.stanceBuildUp == 1f && p.stanceAttack == 1f && p.stanceExpand == 1f && p.stanceTech == 1f && p.stanceRaid == 1f) return this;
            return new StrategyPreset
            {
                name = name + "*", buildUp = buildUp * p.stanceBuildUp, attack = attack * p.stanceAttack, expand = expand * p.stanceExpand,
                tech = tech * p.stanceTech, raid = raid * p.stanceRaid, defend = defend,
            };
        }

        public static readonly StrategyPreset Classic = new StrategyPreset { name = "classic" };
        public static readonly StrategyPreset Unsung = new StrategyPreset { name = "unsung", attack = 1.3f, expand = 0.75f, tech = 0.6f, buildUp = 0.8f };
        public static readonly StrategyPreset Dane = new StrategyPreset { name = "dane", attack = 0.8f, expand = 1.05f, tech = 1.3f, buildUp = 1.15f };
        public static readonly StrategyPreset Rhee = new StrategyPreset { name = "rhee", raid = 1.4f, expand = 1.2f, attack = 0.9f };

        /// <summary>The preset for a rival id (Rivals.cs); the classic AI and unknown ids get even weights.</summary>
        public static StrategyPreset For(string rivalId)
        {
            switch (rivalId)
            {
                case "unsung": return Unsung;
                case "dane": return Dane;
                case "rhee": return Rhee;
                default: return Classic;
            }
        }
    }

    /// <summary>
    /// H2: scores the six stances from response curves (UtilityAI), aava-style. Hard filters first: a stance that can't
    /// happen now scores 0 with the reason why. Then each survivor is the compensated product of its considerations,
    /// times the preset's weight. Pure: no random numbers, no state.
    /// </summary>
    public static class StrategyLayer
    {
        public const int Count = 6;
        static readonly string[] Names = { "build up", "attack", "expand", "tech", "raid", "defend" };
        public static string Name(Stance s) => Names[(int)s];

        // the considerations (shared by every preset)
        static readonly UtilityCurve EdgeAttack = UtilityCurve.Logistic(0.6f, 1.6f, 8f);      // win odds, from the power ratio
        static readonly UtilityCurve WinAttack = UtilityCurve.Smooth(0.35f, 0.8f);            // win odds, from the fight predictor
        static readonly UtilityCurve Fill = UtilityCurve.Smooth(0.3f, 1f);                    // enough army for the attack
        static readonly UtilityCurve Boredom = UtilityCurve.Smooth(0.5f, 1.5f);               // idle too long: go anyway
        static readonly UtilityCurve Saturated = UtilityCurve.Smooth(0.55f, 1f);              // workers fill our bases
        static readonly UtilityCurve Banked = UtilityCurve.Smooth(0.4f, 1.2f);                // ore piling up
        static readonly UtilityCurve SafeEdge = UtilityCurve.Smooth(0.3f, 1.1f);              // safe enough to invest
        static readonly UtilityCurve RaidDue = UtilityCurve.Smooth(0.5f, 1.2f);               // time for another raid
        static readonly UtilityCurve Behind = UtilityCurve.Linear(1.6f, 0.4f);                // weaker: build up
        static readonly UtilityCurve ThreatSize = UtilityCurve.Smooth(0f, 0.8f);              // how serious the attack at home is

        /// <summary>Fills <paramref name="scores"/> (6, by Stance) and <paramref name="why"/> (6, the reason for each).</summary>
        public static void Score(in StrategyInputs s, StrategyPreset p, float[] scores, string[] why)
        {
            // defend: only when attacked at home, and then it wins
            if (!s.threat) Set(scores, why, Stance.Defend, 0f, "no threat at home");
            else Set(scores, why, Stance.Defend, p.Weight(Stance.Defend) * Mathf.Max(0.85f, ThreatSize.Eval(s.threatShare)), "attacked at home");

            // attacked at home: nothing leaves or spends on a new base until it is over
            if (s.threat)
            {
                Set(scores, why, Stance.Attack, 0f, "attacked at home");
                Set(scores, why, Stance.Expand, 0f, "attacked at home");
                Set(scores, why, Stance.Raid, 0f, "attacked at home");
            }
            // attack: open, an army big enough to move out, then odds and size (or boredom)
            else if (!s.attackOpen) Set(scores, why, Stance.Attack, 0f, s.attackLock ?? "locked");
            else if (s.armySupply < s.minArmySupply) Set(scores, why, Stance.Attack, 0f, "army " + s.armySupply + " < " + s.minArmySupply + " supply");
            else
            {
                float odds = s.mustMoveOut || s.boredOut ? 1f : s.winChance >= 0f ? WinAttack.Eval(s.winChance) : EdgeAttack.Eval(s.edge);
                float size = Mathf.Max(Fill.Eval(s.armyFill), Boredom.Eval(s.idle) * 0.8f);
                Set(scores, why, Stance.Attack, p.Weight(Stance.Attack) * Utility.Combine(odds, size),
                    (s.mustMoveOut ? "maxed out, goes whatever the odds" : s.boredOut ? "idled too long, goes whatever the odds" : s.winChance >= 0f ? "win " + Pct(s.winChance) : "edge " + F(s.edge)) + ", fill " + F(s.armyFill));
            }

            // expand: possible, then saturation or bank, and safety
            if (s.threat) { }
            else if (!s.canExpand) Set(scores, why, Stance.Expand, 0f, s.expandLock ?? "can't expand");
            else Set(scores, why, Stance.Expand, p.Weight(Stance.Expand) * Utility.Combine(Mathf.Max(Saturated.Eval(s.saturation), Banked.Eval(s.bank)), SafeEdge.Eval(s.edge)),
                     "saturation " + F(s.saturation) + ", bank " + F(s.bank));

            // tech: a level we can start, money for it, safe enough
            if (!s.canResearch) Set(scores, why, Stance.Tech, 0f, s.researchLock ?? "nothing to research");
            else Set(scores, why, Stance.Tech, p.Weight(Stance.Tech) * 0.85f * Utility.Combine(Banked.Eval(s.bank + 0.3f), SafeEdge.Eval(s.edge)),
                     "bank " + F(s.bank) + ", edge " + F(s.edge));

            // raid: raiders at hand, due
            if (s.threat) { }
            else if (!s.canRaid) Set(scores, why, Stance.Raid, 0f, s.raidLock ?? "no raid");
            else Set(scores, why, Stance.Raid, p.Weight(Stance.Raid) * 0.8f * RaidDue.Eval(s.sinceRaid), "due " + F(s.sinceRaid));

            // build up: always open; stronger when we are behind
            Set(scores, why, Stance.BuildUp, p.Weight(Stance.BuildUp) * Mathf.Clamp(0.25f + 0.5f * Behind.Eval(s.edge), 0.25f, 0.75f),
                "edge " + F(s.edge));

            // attacked at home, defending wins for every preset: what is still open (build up, tech) counts half
            if (s.threat)
                for (int i = 0; i < Count; i++)
                    if (i != (int)Stance.Defend) scores[i] *= 0.5f;
        }

        static void Set(float[] scores, string[] why, Stance s, float score, string reason)
        {
            scores[(int)s] = Mathf.Max(0f, score);
            if (why != null) why[(int)s] = reason;
        }

        /// <summary>
        /// aava's confidence rule (scoring decision G6): high when the top score is over 0.75 and leads the second by over
        /// 0.10; low when the top is under 0.5; medium otherwise.
        /// </summary>
        public static string Confidence(float top, float second)
        {
            if (top < 0.5f) return "low";
            return top > 0.75f && top - second > 0.1f ? "high" : "medium";
        }

        static string F(float v) => v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        static string Pct(float v) => Mathf.RoundToInt(v * 100f) + "%";
    }

    /// <summary>
    /// The stance the AI holds, with rules against dithering (the aava roster builder's "keep what works"): a new stance
    /// must beat the current one by a margin, and a stance is held for a commitment window unless it is no longer
    /// possible. Defending is never delayed.
    /// </summary>
    public sealed class StanceKeeper
    {
        public Stance Current { get; private set; } = Stance.BuildUp;
        public float Since { get; private set; }
        public int Switches { get; private set; }
        public string Confidence { get; private set; } = "low";
        public float switchMargin = 0.1f, commitSeconds = 15f;

        /// <summary>Picks the stance for this think from 6 scores. Returns true when it changed.</summary>
        public bool Choose(float[] scores, float now)
        {
            int best = 0, second = -1;
            for (int i = 1; i < StrategyLayer.Count; i++)
                if (scores[i] > scores[best]) { second = best; best = i; }
                else if (second < 0 || scores[i] > scores[second]) second = i;
            Confidence = StrategyLayer.Confidence(scores[best], second >= 0 ? scores[second] : 0f);
            var pick = (Stance)best;
            if (pick == Current) return false;
            float held = scores[(int)Current];
            bool urgent = pick == Stance.Defend;
            bool gone = held <= 0f;
            bool clearlyBetter = scores[best] > held + switchMargin;
            bool committed = now - Since < commitSeconds;
            if (!urgent && !gone && (!clearlyBetter || committed)) return false;
            Current = pick; Since = now; Switches++;
            return true;
        }
    }
}

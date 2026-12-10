using UnityEngine;

namespace RTS
{
    /// <summary>
    /// The Seam Surge skirmish rule (arXiv build plan item C, paper 2405.19843): a neutral node opens mid-map after the
    /// first clash. Whoever holds it alone for <see cref="holdSeconds"/> gets an ore burst of <see cref="baseOre"/>, plus
    /// <see cref="gapOre"/> times the army gap when the capturer is the side behind. A side that is ahead gets the base
    /// alone, so the node never widens a lead by more than the base, and it still matters between even sides.
    /// Off by default. Turned on and tuned with objective.* lines (TuningOverrides), e.g. "objective.seamSurge = 1".
    /// </summary>
    public sealed class SeamSurgeRules
    {
        /// <summary>The rules a new skirmish copies at its start. Tuning changes these numbers for a run and puts them back after.</summary>
        public static readonly SeamSurgeRules Current = new SeamSurgeRules();

        public bool seamSurge;               // the rule is on (skirmish only)
        public float baseOre = 40f;          // the burst any capturer gets (run 3; run 2 had 75)
        public float gapOre = 350f;          // extra ore per unit of army gap (0..1), only for the side behind (run 3; run 2 had 250)
        public float holdSeconds = 6f;       // seconds a side must hold the node alone to capture it
        public float radius = 4.5f;          // how close a fighting unit must be to count as holding it
        public float afterClash = 20f;       // the node opens this long after the first unit is lost...
        public float earliest = 180f;        // ...but never before this...
        public float fallback = 330f;        // ...and by this time even if nobody has fought
        public float respawn = 75f;          // seconds closed after a capture before it opens again
        public float contestRatio = 0.5f;    // the AI contests it with a home army of at least this share of the enemy army it knows
        public int contestMinSupply = 6;     // ...and at least this much supply at home
        public float contestAhead = 1.3f;    // ...but not when its home army has over this many times the enemy army it knows (the leader attacks instead)

        /// <summary>
        /// The burst for a capture. <paramref name="capturerLead"/> is the capturer's army lead at that moment (FunMeter.Lead
        /// of its fighting power against the other side's: -1 far behind, 1 far ahead).
        /// </summary>
        public float Burst(float capturerLead) => Mathf.Max(0f, baseOre) + Mathf.Max(0f, gapOre) * Mathf.Clamp01(-capturerLead);

        /// <summary>
        /// Whether a computer player sends its home army to the open node: not while attacked at home, with enough supply,
        /// not hopelessly outgunned by what it knows of the enemy army, and not clearly ahead of it (unknown counts as even).
        /// </summary>
        public bool Contest(bool open, bool threat, int homeSupply, float homePower, float enemyKnown) =>
            open && !threat && homeSupply >= contestMinSupply && homeSupply > 0 &&
            (enemyKnown <= 0f || homePower >= contestRatio * enemyKnown && homePower <= contestAhead * enemyKnown);

        /// <summary>A copy, so a match keeps the numbers it started with (a loaded save plays its own rule, not today's tuning).</summary>
        public SeamSurgeRules Clone() => (SeamSurgeRules)MemberwiseClone();
    }

    /// <summary>The node's state. Pure numbers and no scene, so the rule is tested on its own (SeamSurgeTests).</summary>
    public sealed class SeamSurgeNode
    {
        public enum Phase { Waiting, Open, Closed }

        readonly SeamSurgeRules rules;
        public Phase State { get; private set; } = Phase.Waiting;
        /// <summary>The side holding it alone (0 or 1), -1 nobody; progress is that side's seconds so far.</summary>
        public int Holder { get; private set; } = -1;
        public float Progress { get; private set; }
        public float OpensAt { get; private set; } = -1f;
        public float ClashAt { get; private set; } = -1f;
        /// <summary>Captures and ore by side, and captures made by the side that was behind at the time.</summary>
        public readonly int[] captures = new int[2];
        public readonly float[] ore = new float[2];
        public int capturesBehind;
        public float firstOpenAt = -1f;

        public SeamSurgeNode(SeamSurgeRules rules) { this.rules = rules; }

        public bool Open => State == Phase.Open;

        /// <summary>
        /// Advances the node by one step. <paramref name="lost"/>: units both sides have lost so far (the first loss is the
        /// first clash). <paramref name="near0"/>, <paramref name="near1"/>: each side's fighting units on the node.
        /// <paramref name="armyLead0"/>: slot 0's army lead (-1..1). Returns the side that captured it this step (-1: none)
        /// and the ore it earned.
        /// </summary>
        public int Step(float now, float dt, int lost, int near0, int near1, float armyLead0, out float burst)
        {
            burst = 0f;
            if (ClashAt < 0f && lost > 0) ClashAt = now;
            switch (State)
            {
                case Phase.Waiting:
                    if (OpensFor(now)) Reopen(now);
                    return -1;
                case Phase.Closed:
                    if (now >= OpensAt) Reopen(now);
                    return -1;
            }
            int side = near0 > 0 && near1 == 0 ? 0 : near1 > 0 && near0 == 0 ? 1 : -1;
            if (near0 > 0 && near1 > 0) return -1;            // contested: the holder's progress waits
            if (side < 0) { Holder = -1; Progress = 0f; return -1; }   // left empty: start again
            if (side != Holder) { Holder = side; Progress = 0f; }
            Progress += dt;
            if (Progress < rules.holdSeconds) return -1;
            float lead = side == 0 ? armyLead0 : -armyLead0;
            burst = rules.Burst(lead);
            captures[side]++;
            ore[side] += burst;
            if (lead < 0f) capturesBehind++;
            State = Phase.Closed;
            OpensAt = now + Mathf.Max(1f, rules.respawn);
            Holder = -1; Progress = 0f;
            return side;
        }

        /// <summary>
        /// Puts back a saved node (SurgeSave). Times are game seconds, like <c>World.elapsed</c>. Out-of-range values are
        /// pulled back in: an unknown phase loads as Waiting, a holder other than 0 or 1 holds nothing.
        /// </summary>
        public void Restore(int phase, int holder, float progress, float opensAt, float clashAt, float firstOpen,
                            int captures0, int captures1, float ore0, float ore1, int behind)
        {
            State = phase == (int)Phase.Open ? Phase.Open : phase == (int)Phase.Closed ? Phase.Closed : Phase.Waiting;
            Holder = State == Phase.Open && (holder == 0 || holder == 1) ? holder : -1;
            Progress = Holder >= 0 && Finite(progress) ? Mathf.Clamp(progress, 0f, rules.holdSeconds) : 0f;
            OpensAt = Finite(opensAt) ? opensAt : -1f;
            if (State == Phase.Closed && OpensAt < 0f) OpensAt = 0f;   // closed with no reopening time: opens at the next step
            ClashAt = Finite(clashAt) && clashAt >= 0f ? clashAt : -1f;
            firstOpenAt = Finite(firstOpen) && firstOpen >= 0f ? firstOpen : -1f;
            if (State != Phase.Waiting && firstOpenAt < 0f) firstOpenAt = 0f;
            captures[0] = Mathf.Max(0, captures0); captures[1] = Mathf.Max(0, captures1);
            ore[0] = Finite(ore0) ? Mathf.Max(0f, ore0) : 0f; ore[1] = Finite(ore1) ? Mathf.Max(0f, ore1) : 0f;
            capturesBehind = Mathf.Clamp(behind, 0, captures[0] + captures[1]);
        }

        static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        bool OpensFor(float now) =>
            now >= rules.fallback || ClashAt >= 0f && now >= Mathf.Max(rules.earliest, ClashAt + rules.afterClash);

        void Reopen(float now)
        {
            State = Phase.Open;
            Holder = -1; Progress = 0f;
            if (firstOpenAt < 0f) firstOpenAt = now;
        }

        /// <summary>For the self-play log: "captures0=1 captures1=2 ore0=75 ore1=240 behind=2 firstOpen=301".</summary>
        public string Summary()
        {
            var c = System.Globalization.CultureInfo.InvariantCulture;
            return "captures0=" + captures[0] + " captures1=" + captures[1] + " ore0=" + ore[0].ToString("0", c) + " ore1=" + ore[1].ToString("0", c) +
                   " behind=" + capturesBehind + " firstOpen=" + (firstOpenAt >= 0f ? firstOpenAt.ToString("0", c) : "never");
        }
    }
}

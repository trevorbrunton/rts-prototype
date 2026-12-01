using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace RTS
{
    /// <summary>
    /// Proxies for a fun match, measured in self-play: who was ahead over time, how often the lead changed hands, whether
    /// the winner came back from behind, and whether the match was still close three quarters of the way through.
    /// The lead is (score0 - score1) / (score0 + score1), from -1 (slot 1 far ahead) to 1 (slot 0 far ahead), sampled
    /// every <see cref="SampleEvery"/> seconds. Nothing before <see cref="Warmup"/> counts: both sides start level and
    /// early wobbles are noise. Pure numbers, no scene, so the rules are tested on their own.
    /// </summary>
    public sealed class FunMeter
    {
        public const float SampleEvery = 10f;
        /// <summary>Samples before this game time don't count toward lead changes, the deficit or the peak leads.</summary>
        public const float Warmup = 120f;
        /// <summary>A lead must pass this size to count as held, so a near-even match wobbling around 0 is not a lead change.</summary>
        public const float Deadband = 0.1f;
        /// <summary>The winner was behind by at least this much at some point: a comeback.</summary>
        public const float ComebackDeficit = 0.2f;
        /// <summary>The winner led by at most this much three quarters of the way through: a close match.</summary>
        public const float CloseLead = 0.25f;

        readonly List<float> times = new List<float>(), leads = new List<float>();
        float nextSample;
        int holder;   // who holds the lead outside the dead band: 1 slot 0, -1 slot 1, 0 nobody yet

        public int LeadChanges { get; private set; }
        /// <summary>The biggest lead slot 0 and slot 1 each held after the warm-up (0 or more).</summary>
        public float PeakLead0 { get; private set; }
        public float PeakLead1 { get; private set; }
        /// <summary>Game time of the first unit lost by either side (-1: none yet).</summary>
        public float FirstLossAt { get; private set; } = -1f;
        public int Samples => leads.Count;

        public static float Lead(float score0, float score1)
        {
            float sum = score0 + score1;
            return sum <= 0f ? 0f : Mathf.Clamp((score0 - score1) / sum, -1f, 1f);
        }

        /// <summary>Call every frame with the units both sides have lost so far: records when the first one fell.</summary>
        public void NoteLosses(float now, int losses)
        {
            if (FirstLossAt < 0f && losses > 0) FirstLossAt = now;
        }

        /// <summary>A sample is due (then work out both scores and call Sample).</summary>
        public bool Due(float now) => now >= nextSample;

        public void Sample(float now, float score0, float score1) => Sample(now, Lead(score0, score1));

        public void Sample(float now, float lead)
        {
            nextSample = now + SampleEvery;
            times.Add(now); leads.Add(lead);
            if (now < Warmup) return;
            if (lead > 0f) PeakLead0 = Mathf.Max(PeakLead0, lead); else PeakLead1 = Mathf.Max(PeakLead1, -lead);
            int side = lead >= Deadband ? 1 : lead <= -Deadband ? -1 : 0;
            if (side == 0) return;
            if (holder != 0 && side != holder) LeadChanges++;
            holder = side;
        }

        /// <summary>
        /// The match in numbers once it is over. <paramref name="winner"/> is "p0", "p1" or "draw"; the end time is the
        /// match length. A draw counts as close and never as a comeback.
        /// </summary>
        public FunSummary Summarise(string winner, float endTime)
        {
            float sign = winner == "p0" ? 1f : winner == "p1" ? -1f : 0f;
            var s = new FunSummary { leadChanges = LeadChanges, peak0 = PeakLead0, peak1 = PeakLead1, firstLoss = FirstLossAt };
            float lowest = 0f; bool any = false;
            for (int i = 0; i < leads.Count; i++)
            {
                if (times[i] < Warmup) continue;
                float mine = leads[i] * sign;
                if (!any || mine < lowest) { lowest = mine; any = true; }
            }
            s.winnerLowest = sign == 0f || !any ? 0f : Mathf.Min(0f, lowest);
            s.lead75 = sign == 0f ? 0f : LeadAt(endTime * 0.75f) * sign;
            s.comeback = sign != 0f && s.winnerLowest <= -ComebackDeficit;
            s.close = sign == 0f || s.lead75 <= CloseLead;
            return s;
        }

        /// <summary>The lead at the last sample taken at or before t (0 before the first).</summary>
        public float LeadAt(float t)
        {
            float lead = 0f;
            for (int i = 0; i < times.Count && times[i] <= t; i++) lead = leads[i];
            return lead;
        }
    }

    public struct FunSummary
    {
        public int leadChanges;
        public float peak0, peak1;
        /// <summary>The winner's worst position after the warm-up (0 or below; -0.3: behind by 0.3 at worst).</summary>
        public float winnerLowest;
        /// <summary>The winner's lead three quarters of the way through.</summary>
        public float lead75;
        public bool comeback, close;
        public float firstLoss;

        public override string ToString()
        {
            var c = CultureInfo.InvariantCulture;
            return "leadChanges=" + leadChanges + " close=" + (close ? 1 : 0) + " comeback=" + (comeback ? 1 : 0) +
                   " winnerLowest=" + winnerLowest.ToString("0.00", c) + " lead75=" + lead75.ToString("0.00", c) +
                   " peak0=" + peak0.ToString("0.00", c) + " peak1=" + peak1.ToString("0.00", c) +
                   " firstLoss=" + (firstLoss >= 0f ? firstLoss.ToString("0", c) : "none");
        }
    }
}

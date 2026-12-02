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

        // The army lead: the same sum on fighting power alone (units, no workers or structures), which swings with each
        // fight where the score above barely moves until structures fall. Fights swing it hard for a moment, so a
        // deficit counts only once it has lasted ArmyDeficitSamples samples in a row.
        /// <summary>The winner's army was behind by at least this much (outgunned about 2.3 to 1) for a while: an army comeback.</summary>
        public const float ArmyComebackDeficit = 0.4f;
        public const int ArmyDeficitSamples = 3;
        /// <summary>An army lead must pass this size to count as held, for army lead changes.</summary>
        public const float ArmyDeadband = 0.25f;

        readonly List<float> times = new List<float>(), leads = new List<float>();
        readonly List<float> armyTimes = new List<float>(), armyLeads = new List<float>();
        float nextSample;
        int holder;   // who holds the lead outside the dead band: 1 slot 0, -1 slot 1, 0 nobody yet
        int armyHolder;

        /// <summary>Times the army lead passed from one side to the other outside <see cref="ArmyDeadband"/>.</summary>
        public int ArmyLeadChanges { get; private set; }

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

        /// <summary>A sample of both the score and the fighting power on the field (see the army lead above).</summary>
        public void Sample(float now, float score0, float score1, float army0, float army1)
        {
            Sample(now, Lead(score0, score1));
            SampleArmy(now, Lead(army0, army1));
        }

        /// <summary>The army lead at this moment (-1..1); call with Sample, so both use the same moments.</summary>
        public void SampleArmy(float now, float lead)
        {
            armyTimes.Add(now); armyLeads.Add(lead);
            if (now < Warmup) return;
            int side = lead >= ArmyDeadband ? 1 : lead <= -ArmyDeadband ? -1 : 0;
            if (side == 0) return;
            if (armyHolder != 0 && side != armyHolder) ArmyLeadChanges++;
            armyHolder = side;
        }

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
            // the army lead: the winner's worst stretch of ArmyDeficitSamples samples in a row (its best sample in it)
            s.army = armyLeads.Count > 0;
            s.armyLeadChanges = ArmyLeadChanges;
            float worst = 0f;
            if (sign != 0f)
                for (int i = 0; i + ArmyDeficitSamples <= armyLeads.Count; i++)
                {
                    if (armyTimes[i] < Warmup) continue;
                    float best = float.MinValue;   // the winner's best moment in this stretch: behind at least this much throughout
                    for (int k = 0; k < ArmyDeficitSamples; k++) best = Mathf.Max(best, armyLeads[i + k] * sign);
                    worst = Mathf.Min(worst, best);
                }
            s.armyWinnerLowest = worst;
            s.armyComeback = sign != 0f && worst <= -ArmyComebackDeficit;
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
        /// <summary>Army lead (FunMeter.SampleArmy): whether it was sampled, the winner's worst lasting deficit (0 or below), lead changes, and an army comeback.</summary>
        public bool army, armyComeback;
        public float armyWinnerLowest;
        public int armyLeadChanges;

        public override string ToString()
        {
            var c = CultureInfo.InvariantCulture;
            return "leadChanges=" + leadChanges + " close=" + (close ? 1 : 0) + " comeback=" + (comeback ? 1 : 0) +
                   " winnerLowest=" + winnerLowest.ToString("0.00", c) + " lead75=" + lead75.ToString("0.00", c) +
                   " peak0=" + peak0.ToString("0.00", c) + " peak1=" + peak1.ToString("0.00", c) +
                   " firstLoss=" + (firstLoss >= 0f ? firstLoss.ToString("0", c) : "none") +
                   (army ? " armyComeback=" + (armyComeback ? 1 : 0) + " armyLowest=" + armyWinnerLowest.ToString("0.00", c) + " armyLeadChanges=" + armyLeadChanges : "");
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    /// <summary>Opening milestones (Civ report, feature B): each pays a little, once, in a match's first minutes.</summary>
    public enum Milestone { FirstSupply, FirstBarracks, FirstSoldier, EightWorkers, FirstResearch, SecondBase }

    /// <summary>
    /// Generous first minutes: "you almost cannot reward the player enough" early. Six small rewards, each once a match
    /// and only in the opening window, so the first quarter hour pays something every minute or two. Combat has no
    /// dice (damage, hits and abilities are deterministic), so the odds already read fair.
    /// </summary>
    public sealed class OpeningMilestones
    {
        public const float Window = 15f * 60f;
        readonly HashSet<Milestone> reached = new HashSet<Milestone>();

        public static int Reward(Milestone m) => m switch
        {
            Milestone.FirstSupply => 30,
            Milestone.FirstBarracks => 50,
            Milestone.FirstSoldier => 25,
            Milestone.EightWorkers => 40,
            Milestone.FirstResearch => 50,
            _ => 100,
        };

        public static string Name(Milestone m) => m switch
        {
            Milestone.FirstSupply => "First supply structure",
            Milestone.FirstBarracks => "First barracks",
            Milestone.FirstSoldier => "First soldier",
            Milestone.EightWorkers => "Eight workers",
            Milestone.FirstResearch => "First research",
            _ => "A second base",
        };

        /// <summary>The ore this milestone pays now (0 if already reached or past the opening).</summary>
        public int Reach(Milestone m, float elapsed) => elapsed <= Window && reached.Add(m) ? Reward(m) : 0;

        /// <summary>Records a milestone as already reached, paying nothing (a loaded save or a checkpoint).</summary>
        public void MarkReached(Milestone m) => reached.Add(m);
        public bool Has(Milestone m) => reached.Contains(m);
    }

    /// <summary>
    /// Decisive moments (Civ report, feature G): in a skirmish, once the enemy has no main base and its army is a
    /// fraction of yours for a while, offer "claim victory" or a final twist. The game never ends a match on its own here.
    /// </summary>
    public sealed class DecisiveMoment
    {
        /// <summary>Seconds the enemy must stay broken before the offer.</summary>
        public const float Hold = 10f;
        /// <summary>Their army at or under this share of yours counts as broken.</summary>
        public const float PowerShare = 0.2f;
        float broken;
        bool answered;

        public bool Update(float dt, bool enemyHasBase, float enemyPower, float myPower)
        {
            if (answered) return false;
            bool isBroken = !enemyHasBase && myPower > 0f && enemyPower <= myPower * PowerShare;   // both armies gone is no win to claim
            broken = isBroken ? broken + dt : 0f;
            return broken >= Hold;
        }

        public void Answered() => answered = true;
    }
}

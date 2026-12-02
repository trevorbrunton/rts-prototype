using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    /// <summary>Scouting: an early worker to the far base sites, later checks with a fast, cheap unit. A scout killed on the way counts as a failed look.</summary>
    public partial class AIController
    {
        Unit scout;
        bool scoutIsSoldier, scoutSent;
        int scoutStep;
        float nextRescout;
        readonly List<Vector3> scoutRoute = new List<Vector3>();
        // the last look a scout finished and the last it could not finish, each remembered for a while
        readonly LookMemory looks = new LookMemory();

        bool LookFailed(Vector3? p) => looks.At(p, now) == LookState.Unreachable;

        /// <summary>
        /// Whether we have a scout reference at all, alive or not. A destroyed unit compares equal to null in Unity, so a
        /// plain null check skipped the death check and the lost look was never recorded.
        /// </summary>
        bool HasScout => !ReferenceEquals(scout, null);
        Vector3 scoutLastPos;   // where the scout was at the last think, for how far it got if it dies

        /// <summary>The scout died on its way: record the point it was heading for as a lost look, then let it go.</summary>
        void ScoutLost()
        {
            if (scoutStep < scoutRoute.Count)
            {
                var target = scoutRoute[scoutStep];
                looks.RecordFailed(target, now, ScoutLogic.LostHoldSeconds(Unit.Dist2D(scoutLastPos, homePos), Unit.Dist2D(target, homePos)));
            }
            stats.scoutsLost++;
            scout = null;
        }

        /// <summary>The scout for a look from home: the cheapest of the fastest units (never a commander).</summary>
        Unit PickScout()
        {
            float maxSpeed = 0f;
            foreach (var u in home) if (!u.def.isCommander) maxSpeed = Mathf.Max(maxSpeed, u.def.speed);   // a commander costs nothing but never scouts
            Unit best = null;
            foreach (var u in home)
            {
                if (u.def.isCommander || !ScoutLogic.FastEnough(u.def.speed, maxSpeed)) continue;
                if (best == null || ScoutLogic.BetterScout(u.def.speed, u.def.ore + u.def.flux, best.def.speed, best.def.ore + best.def.flux)) best = u;
            }
            return best;
        }

        void Scouting()
        {
            if (HasScout)
            {
                if (scout != null && scout.alive) scoutLastPos = scout.Pos;
                if (scout == null || !scout.alive) ScoutLost();
                else if (scoutStep >= scoutRoute.Count) ReleaseScout();
                else if (ScoutLogic.Check(Unit.Dist2D(scout.Pos, scoutRoute[scoutStep]), scout.IsIdle, 5f) is var progress && progress != ScoutProgress.Travelling)
                {
                    // stopped short: the point can't be reached. Remember that, so we neither send the same look
                    // again at once nor hold the attack for it. Arrived: that is a finished look, even if nothing
                    // was there (no base sighting gets refreshed then), so it lets a held attack go for a while.
                    // Either way the route goes on to its next point.
                    if (progress == ScoutProgress.Failed) looks.RecordFailed(scoutRoute[scoutStep], now, ScoutLogic.FailedLookSeconds);
                    else looks.RecordArrived(scoutRoute[scoutStep], now, ScoutLogic.LookedHoldSeconds(profile.intelFreshness));
                    scoutStep++;
                    bool enough = scoutStep >= scoutRoute.Count || scoutIsSoldier || intel.baseFoundAt >= 0f && scoutStep >= 2;
                    if (enough) ReleaseScout();
                    else scout.MoveTo(scoutRoute[scoutStep]);
                }
            }

            if (!scoutSent && now >= profile.scoutTime)
            {
                var u = NearestWorker(homePos);
                if (u == null) return;
                scoutSent = true;
                scoutRoute.Clear();
                // the farthest sites first: the enemy's main is the most likely
                for (int k = 0; k < 3 && k < sites.Count; k++)
                {
                    int far = -1; float farD = -1f;
                    for (int i = 0; i < sites.Count; i++)
                    {
                        float d = Unit.Dist2D(sites[i], homePos);
                        if (d > farD && !scoutRoute.Contains(sites[i])) { farD = d; far = i; }
                    }
                    if (far >= 0) scoutRoute.Add(sites[far]);
                }
                StartScout(u, false);
                return;
            }

            if (!HasScout && profile.rescoutInterval > 0f && now >= nextRescout)
            {
                nextRescout = now + profile.rescoutInterval;
                var enemy = EnemyHome();
                int pick = -1; float oldest = float.MaxValue;
                for (int i = 0; i < sites.Count; i++)
                {
                    if (enemy.HasValue && Unit.Dist2D(sites[i], enemy.Value) > Unit.Dist2D(sites[i], homePos)) continue;
                    if (LookFailed(sites[i])) continue;   // try another point
                    if (siteSeenAt[i] < oldest) { oldest = siteSeenAt[i]; pick = i; }
                }
                if (pick < 0) return;
                var u = PickScout();
                if (u == null) return;
                scoutRoute.Clear();
                scoutRoute.Add(sites[pick]);
                StartScout(u, true);
            }
        }

        /// <summary>Sends a fast, cheap unit at home to look at where the enemy lives, if nobody is scouting already.</summary>
        void RequestLook()
        {
            if (HasScout) return;
            var target = EnemyHome();
            if (!target.HasValue || looks.At(target, now) != LookState.NotLooked) return;   // looked lately, or can't
            var u = PickScout();
            if (u == null) return;
            scoutRoute.Clear();
            scoutRoute.Add(target.Value);
            StartScout(u, true);
        }

        void StartScout(Unit u, bool soldier)
        {
            scout = u; scoutIsSoldier = soldier; scoutStep = 0;
            scoutLastPos = u.Pos;
            workers.Remove(u); army.Remove(u); home.Remove(u);
            u.MoveTo(scoutRoute[0]);
            stats.scoutsSent++;
        }

        /// <summary>With no base left: forget a dead scout, and bring a worker scout back so it counts (and can build) as a worker.</summary>
        void ScoutHome()
        {
            if (!HasScout) return;
            if (scout == null || !scout.alive) { ScoutLost(); return; }
            if (scoutIsSoldier) { scout = null; return; }   // finishes its look; the all-in picks it up once idle
            var u = scout;
            ReleaseScout();
            workers.Add(u);
        }

        void ReleaseScout()
        {
            if (scout == null) return;
            if (scoutIsSoldier) scout.AttackMoveTo(rally);
            else
            {
                var node = w.FindNearestResource(homePos, ResourceType.Ore, 14f);
                if (node != null) scout.Gather(node); else scout.MoveTo(homePos);
            }
            scout = null;
        }
    }
}

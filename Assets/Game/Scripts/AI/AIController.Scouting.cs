using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    /// <summary>Scouting: an early worker to the far base sites, later checks with a cheap unit.</summary>
    public partial class AIController
    {
        Unit scout;
        bool scoutIsSoldier, scoutSent;
        int scoutStep;
        float nextRescout;
        readonly List<Vector3> scoutRoute = new List<Vector3>();

        void Scouting()
        {
            if (scout != null)
            {
                if (!scout.alive) scout = null;
                else if (scoutStep < scoutRoute.Count && Unit.Dist2D(scout.Pos, scoutRoute[scoutStep]) < 5f || scout.IsIdle)
                {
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

            if (scout == null && profile.rescoutInterval > 0f && now >= nextRescout)
            {
                nextRescout = now + profile.rescoutInterval;
                var enemy = EnemyHome();
                int pick = -1; float oldest = float.MaxValue;
                for (int i = 0; i < sites.Count; i++)
                {
                    if (enemy.HasValue && Unit.Dist2D(sites[i], enemy.Value) > Unit.Dist2D(sites[i], homePos)) continue;
                    if (siteSeenAt[i] < oldest) { oldest = siteSeenAt[i]; pick = i; }
                }
                if (pick < 0) return;
                Unit cheapest = null;
                foreach (var u in home)
                    if (cheapest == null || u.def.ore + u.def.flux < cheapest.def.ore + cheapest.def.flux) cheapest = u;
                if (cheapest == null) return;
                scoutRoute.Clear();
                scoutRoute.Add(sites[pick]);
                StartScout(cheapest, true);
            }
        }

        /// <summary>Sends the cheapest unit at home to look at where the enemy lives, if nobody is scouting already.</summary>
        void RequestLook()
        {
            if (scout != null) return;
            var target = EnemyHome();
            if (!target.HasValue) return;
            Unit cheapest = null;
            foreach (var u in home)
                if (cheapest == null || u.def.ore + u.def.flux < cheapest.def.ore + cheapest.def.flux) cheapest = u;
            if (cheapest == null) return;
            scoutRoute.Clear();
            scoutRoute.Add(target.Value);
            StartScout(cheapest, true);
        }

        void StartScout(Unit u, bool soldier)
        {
            scout = u; scoutIsSoldier = soldier; scoutStep = 0;
            workers.Remove(u); army.Remove(u); home.Remove(u);
            u.MoveTo(scoutRoute[0]);
            stats.scoutsSent++;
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

using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    /// <summary>Where an idle worker should mine: pure rules, so they can be tested.</summary>
    public static class WorkerPlan
    {
        /// <summary>Seconds a worker may stand idle before automation puts it back to work.</summary>
        public const float IdleGrace = 3f;
        /// <summary>The wait for a worker the player moved or stopped on purpose (a scout, a builder waiting for money, one fleeing).</summary>
        public const float ParkedGrace = 30f;
        /// <summary>Workers per ore crystal before it counts as busy, and the most on one flux vent.</summary>
        public const int PerCrystal = 2, PerVent = 3;
        /// <summary>One worker in this many goes to flux once flux is wanted.</summary>
        public const int FluxShare = 3;
        /// <summary>Only nodes this close to a working drop-off are mined automatically.</summary>
        public const float BaseReach = 14f;

        public struct Node
        {
            public ResourceType type;
            public float distToBase;
            public int gatherers;
            /// <summary>Mined into the worker's own nearest base; another base's nodes are used only when its own are busy.</summary>
            public bool home;
        }

        public static bool ShouldResume(float idleFor, bool parked = false) => idleFor >= (parked ? ParkedGrace : IdleGrace);

        /// <summary>Index of the node to mine, or -1. Flux takes its share first; then a free node at home, a free one anywhere, the least crowded.</summary>
        public static int Choose(IList<Node> nodes, int oreWorkers, int fluxWorkers, bool wantFlux)
        {
            if (wantFlux && fluxWorkers < (oreWorkers + fluxWorkers + 1) / FluxShare)   // with this worker, up to one in three on flux
            {
                int vent = Best(nodes, ResourceType.Flux, PerVent);
                if (vent >= 0) return vent;
            }
            int ore = Best(nodes, ResourceType.Ore, int.MaxValue);
            if (ore >= 0) return ore;
            return wantFlux ? Best(nodes, ResourceType.Flux, PerVent) : -1;
        }

        static int Best(IList<Node> nodes, ResourceType type, int max)
        {
            int best = -1; float bestScore = float.MaxValue;
            int busyAt = type == ResourceType.Flux ? PerVent : PerCrystal;
            for (int i = 0; i < nodes.Count; i++)
            {
                var n = nodes[i];
                if (n.type != type || n.gatherers >= max) continue;
                bool busy = n.gatherers >= busyAt;
                // a free node at home, then a free one elsewhere, then the least crowded; distance breaks ties
                float score = (busy ? 1000000f + n.gatherers * 1000f : 0f) + (n.home ? 0f : 10000f) + n.gatherers * 100f + n.distToBase;
                if (score < bestScore) { bestScore = score; best = i; }
            }
            return best;
        }
    }

    /// <summary>
    /// Puts the player's idle workers back to work (SC2-lessons report: automate workers, mining and rallies).
    /// A worker idle for IdleGrace seconds (ParkedGrace if the player moved or stopped it) mines the best node near a
    /// working drop-off, keeping to its own base while that has room. Hold keeps one where it is. New workers from a
    /// structure without a rally point use the same choice. Ticked by GameManager.
    /// </summary>
    public sealed class WorkerAutomation
    {
        readonly World w;
        readonly Dictionary<Unit, (float since, int version)> idle = new Dictionary<Unit, (float, int)>();
        readonly List<Unit> stale = new List<Unit>();
        readonly List<Unit> due = new List<Unit>();
        // the mining picture, rebuilt once per pass and updated as workers are sent
        readonly List<ResourceNode> nodeRefs = new List<ResourceNode>();
        readonly List<Building> nodeBase = new List<Building>();
        readonly List<WorkerPlan.Node> nodes = new List<WorkerPlan.Node>();
        readonly Dictionary<ResourceNode, int> counts = new Dictionary<ResourceNode, int>();
        int ore, flux;
        float timer;

        public WorkerAutomation(World w) { this.w = w; }

        public void Tick(float dt)
        {
            timer -= dt;
            if (timer > 0f) return;
            timer = 0.5f;
            var me = w.local;
            if (me == null || !me.isHuman) return;
            float now = w.elapsed;
            stale.Clear();
            foreach (var kv in idle) if (kv.Key == null || !kv.Key.alive || !kv.Key.IsIdle || kv.Key.orderVersion != kv.Value.version) stale.Add(kv.Key);
            foreach (var u in stale) idle.Remove(u);
            due.Clear();
            foreach (var u in w.units)
            {
                if (u == null || !u.alive || u.owner != me || !u.IsWorker || !u.IsIdle) continue;
                if (!idle.TryGetValue(u, out var t)) { idle[u] = (now, u.orderVersion); continue; }
                if (WorkerPlan.ShouldResume(now - t.since, u.parkedByPlayer)) due.Add(u);
            }
            if (due.Count == 0) return;
            Survey(me);
            if (nodes.Count == 0) return;   // nothing to mine near a working base (none, or adrift): try again later
            foreach (var u in due)
            {
                var node = Pick(me, u.Pos);
                if (node == null) break;
                u.Gather(node);
                Count(node, +1);
                idle.Remove(u);
            }
        }

        /// <summary>The node a worker of this player should mine, or null (new workers from a structure).</summary>
        public ResourceNode PickFor(Player p, Vector3 from)
        {
            Survey(p);
            return Pick(p, from);
        }

        ResourceNode Pick(Player p, Vector3 from)
        {
            if (nodes.Count == 0) return null;
            var home = w.FindNearestDropOff(p, from);
            for (int i = 0; i < nodes.Count; i++)
            {
                var n = nodes[i];
                n.home = nodeBase[i] == home;
                counts.TryGetValue(nodeRefs[i], out n.gatherers);
                nodes[i] = n;
            }
            int k = WorkerPlan.Choose(nodes, ore, flux, w.HasComplete(p, p.faction.barracks));   // flux is wanted once a barracks stands
            return k >= 0 ? nodeRefs[k] : null;
        }

        void Survey(Player p)
        {
            nodes.Clear(); nodeRefs.Clear(); nodeBase.Clear(); counts.Clear();
            ore = flux = 0;
            foreach (var u in w.units)
            {
                if (u == null || !u.alive || u.owner != p || !u.IsWorker || u.gatherNode == null) continue;
                // builders keep their node and go back to it afterwards
                if (u.order != OrderType.Gather && u.order != OrderType.ReturnCargo && u.order != OrderType.Build) continue;
                Count(u.gatherNode, +1);
            }
            foreach (var r in w.resources)
            {
                if (r == null || r.depleted) continue;
                var drop = w.FindNearestDropOff(p, r.Pos);
                if (drop == null) continue;
                float d = Unit.Dist2D(drop.Center, r.Pos);
                if (d > WorkerPlan.BaseReach) continue;
                nodes.Add(new WorkerPlan.Node { type = r.type, distToBase = d });
                nodeRefs.Add(r); nodeBase.Add(drop);
            }
        }

        void Count(ResourceNode n, int by)
        {
            counts.TryGetValue(n, out var c); counts[n] = c + by;
            if (n.type == ResourceType.Flux) flux += by; else ore += by;
        }
    }
}

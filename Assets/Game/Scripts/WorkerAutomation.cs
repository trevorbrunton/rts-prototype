using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    /// <summary>Where an idle worker should mine: pure rules, so they can be tested.</summary>
    public static class WorkerPlan
    {
        /// <summary>Seconds a worker may stand idle before automation puts it back to work.</summary>
        public const float IdleGrace = 3f;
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
        }

        public static bool ShouldResume(float idleFor) => idleFor >= IdleGrace;

        /// <summary>Index of the node to mine, or -1. Flux takes its share first, then the emptiest, closest crystal.</summary>
        public static int Choose(IList<Node> nodes, int oreWorkers, int fluxWorkers, bool wantFlux)
        {
            if (wantFlux && fluxWorkers < (oreWorkers + fluxWorkers + 1) / FluxShare)   // with this worker, up to one in three on flux
            {
                int vent = Best(nodes, ResourceType.Flux, PerVent, true);
                if (vent >= 0) return vent;
            }
            int ore = Best(nodes, ResourceType.Ore, int.MaxValue, false);
            if (ore >= 0) return ore;
            return wantFlux ? Best(nodes, ResourceType.Flux, PerVent, true) : -1;
        }

        static int Best(IList<Node> nodes, ResourceType type, int max, bool vent)
        {
            int best = -1; float bestScore = float.MaxValue;
            for (int i = 0; i < nodes.Count; i++)
            {
                var n = nodes[i];
                if (n.type != type || n.gatherers >= max) continue;
                // crowding first (a crystal is "free" below PerCrystal), then distance
                int crowd = vent ? n.gatherers : Mathf.Max(0, n.gatherers - (PerCrystal - 1));
                float score = crowd * 1000f + n.gatherers * 100f + n.distToBase;
                if (score < bestScore) { bestScore = score; best = i; }
            }
            return best;
        }
    }

    /// <summary>
    /// Puts the player's idle workers back to work (SC2-lessons report: automate workers, mining and rallies).
    /// A worker idle for IdleGrace seconds mines the best node near a working drop-off; Hold keeps one where it is.
    /// New workers from a structure without a rally point use the same choice. Ticked by GameManager.
    /// </summary>
    public sealed class WorkerAutomation
    {
        readonly World w;
        readonly Dictionary<Unit, float> idleSince = new Dictionary<Unit, float>();
        readonly List<WorkerPlan.Node> nodes = new List<WorkerPlan.Node>();
        readonly List<ResourceNode> nodeRefs = new List<ResourceNode>();
        readonly List<Unit> stale = new List<Unit>();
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
            foreach (var kv in idleSince) if (kv.Key == null || !kv.Key.alive || !kv.Key.IsIdle) stale.Add(kv.Key);
            foreach (var u in stale) idleSince.Remove(u);
            foreach (var u in w.units)
            {
                if (u == null || !u.alive || u.owner != me || !u.IsWorker || !u.IsIdle) continue;
                if (!idleSince.TryGetValue(u, out var since)) { idleSince[u] = now; continue; }
                if (!WorkerPlan.ShouldResume(now - since)) continue;
                var node = PickFor(me, u.Pos);
                if (node == null) continue;
                u.Gather(node);
                idleSince.Remove(u);
            }
        }

        /// <summary>The node a worker of this player should mine, or null.</summary>
        public ResourceNode PickFor(Player p, Vector3 from)
        {
            nodes.Clear(); nodeRefs.Clear();
            var counts = new Dictionary<ResourceNode, int>();
            int ore = 0, flux = 0;
            foreach (var u in w.units)
            {
                if (u == null || !u.alive || u.owner != p || !u.IsWorker || u.gatherNode == null) continue;
                if (u.order != OrderType.Gather && u.order != OrderType.ReturnCargo) continue;
                counts.TryGetValue(u.gatherNode, out var c); counts[u.gatherNode] = c + 1;
                if (u.gatherNode.type == ResourceType.Flux) flux++; else ore++;
            }
            foreach (var r in w.resources)
            {
                if (r == null || r.depleted) continue;
                var drop = w.FindNearestDropOff(p, r.Pos);
                if (drop == null) continue;
                float d = Unit.Dist2D(drop.Center, r.Pos);
                if (d > WorkerPlan.BaseReach) continue;
                counts.TryGetValue(r, out var g);
                // a little weight on the walk from where the worker stands, so it keeps to its own base
                nodes.Add(new WorkerPlan.Node { type = r.type, distToBase = d + Unit.Dist2D(from, r.Pos) * 0.05f, gatherers = g });
                nodeRefs.Add(r);
            }
            bool wantFlux = WantsFlux(p);
            int i = WorkerPlan.Choose(nodes, ore, flux, wantFlux);
            return i >= 0 ? nodeRefs[i] : null;
        }

        /// <summary>Flux pays for the second tier: wanted once the player has a finished barracks.</summary>
        bool WantsFlux(Player p) => w.HasComplete(p, p.faction.barracks);
    }
}

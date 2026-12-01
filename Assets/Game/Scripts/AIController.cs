using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    /// <summary>
    /// Scripted computer opponent: follows a simple build order, keeps mining and producing,
    /// defends its base, and attacks in waves that grow over time.
    /// </summary>
    public class AIController
    {
        readonly World w;
        readonly Player me, foe;
        readonly Difficulty diff;
        readonly FactionDef f;
        float timer = 2f;
        int attackThreshold;
        float nextAttackAllowed;
        readonly List<Unit> attackers = new List<Unit>();

        float Think => diff == Difficulty.Easy ? 2.5f : 1.2f;
        int WorkerTarget => diff == Difficulty.Easy ? 14 : 20;

        public AIController(World w, Player me, Player foe, Difficulty diff)
        {
            this.w = w; this.me = me; this.foe = foe; this.diff = diff;
            f = me.faction;
            attackThreshold = diff == Difficulty.Easy ? 16 : 12;
            nextAttackAllowed = diff == Difficulty.Easy ? 420f : 300f;
        }

        public void Tick(float dt)
        {
            timer -= dt;
            if (timer > 0f) return;
            timer = Think;

            var hq = w.MainBase(me);
            if (hq == null) { AllIn(); return; }

            var workers = new List<Unit>();
            var army = new List<Unit>();
            foreach (var u in w.units)
            {
                if (u.owner != me || !u.alive) continue;
                if (u.IsWorker) workers.Add(u); else army.Add(u);
            }

            ManageWorkers(hq, workers);
            if (hq.complete && hq.queue.Count == 0 && workers.Count < WorkerTarget) hq.Enqueue(f.WorkerDef, out _);
            ManageSupply(hq, workers);
            ManageBuildings(hq, workers, army);
            ManageProduction();
            ManageArmy(hq, army);
        }

        // ---------- Economy ----------

        void ManageWorkers(Building hq, List<Unit> workers)
        {
            bool wantFlux = w.CountBuildings(me, f.barracks) > 0;
            int onFlux = workers.FindAll(u => u.order == OrderType.Gather && u.lastGatherType == ResourceType.Flux || u.carry > 0 && u.carryType == ResourceType.Flux).Count;
            foreach (var u in workers)
            {
                if (!u.IsIdle) continue;
                ResourceNode node = null;
                if (wantFlux && onFlux < 4) { node = w.FindNearestResource(hq.Center, ResourceType.Flux, 14f); if (node != null) onFlux++; }
                if (node == null) node = w.FindNearestResource(hq.Center, ResourceType.Ore, 16f) ?? w.FindNearestResource(u.Pos, ResourceType.Ore, 200f);
                if (node != null) u.Gather(node);
            }
            // move a couple of ore miners to flux once it's needed
            if (wantFlux && onFlux < 3)
            {
                var vent = w.FindNearestResource(hq.Center, ResourceType.Flux, 14f);
                if (vent != null)
                    foreach (var u in workers)
                        if (u.order == OrderType.Gather && u.lastGatherType == ResourceType.Ore && u.carry == 0) { u.Gather(vent); if (++onFlux >= 3) break; }
            }
        }

        void ManageSupply(Building hq, List<Unit> workers)
        {
            if (me.supplyCap >= Player.MaxSupply) return;
            int free = me.SupplyLimit - me.supplyUsed;
            int pending = 0;
            foreach (var b in w.buildings) if (b.owner == me && !b.complete && b.def.supplyProvided > 0) pending++;
            int want = me.supplyCap >= 30 ? 8 : 4;
            if (free <= want && pending == 0) TryBuild(f.Building(f.supply), hq, workers);
        }

        void ManageBuildings(Building hq, List<Unit> workers, List<Unit> army)
        {
            int rax = w.CountBuildings(me, f.barracks);
            int foundry = w.CountBuildings(me, f.foundry);
            int turrets = w.CountBuildings(me, f.turret);
            if (rax == 0 && workers.Count >= 10) { TryBuild(f.Building(f.barracks), hq, workers); return; }
            if (rax == 1 && workers.Count >= 15 && diff == Difficulty.Normal) { TryBuild(f.Building(f.barracks), hq, workers); return; }
            if (foundry == 0 && w.HasComplete(me, f.barracks) && workers.Count >= 14) { TryBuild(f.Building(f.foundry), hq, workers); return; }
            if (turrets < (diff == Difficulty.Normal ? 2 : 1) && army.Count >= 4) { TryBuild(f.Building(f.turret), hq, workers); return; }
            if (rax == 2 && foundry > 0 && me.ore > 500) TryBuild(f.Building(f.barracks), hq, workers);
        }

        void ManageProduction()
        {
            foreach (var b in w.buildings)
            {
                if (b.owner != me || !b.complete || b.def.trains.Count == 0 || b.def.dropOff) continue;
                if (b.queue.Count > 0) continue;
                UnitDef pick;
                if (b.def.trains.Count == 1) pick = f.Unit(b.def.trains[0]);
                else pick = f.Unit(b.def.trains[Random.value < 0.6f ? 0 : 1]);
                b.Enqueue(pick, out _);
                if (!b.hasRally) b.SetRally(w.MainBase(me) != null ? w.MainBase(me).Center + (foe != null ? (MapCenter() - w.MainBase(me).Center).normalized * 9f : Vector3.zero) : b.Center, null);
            }
        }

        Vector3 MapCenter() => new Vector3(w.width * 0.5f, 0, w.height * 0.5f);

        // ---------- Army ----------

        void ManageArmy(Building hq, List<Unit> army)
        {
            attackers.RemoveAll(u => u == null || !u.alive);

            // defend: any enemy near our structures pulls the home army
            Entity threat = null;
            foreach (var u in w.units)
            {
                if (u.owner == me || !u.alive) continue;
                foreach (var b in w.buildings)
                {
                    if (b.owner != me) continue;
                    if (Unit.Dist2D(u.Pos, b.Center) < 14f) { threat = u; break; }
                }
                if (threat != null) break;
            }
            if (threat != null)
            {
                foreach (var u in army)
                    if (!attackers.Contains(u) && (u.IsIdle || u.order == OrderType.Move)) u.AttackMoveTo(threat.Pos);
                if (attackers.Count == 0) return;
            }

            int armySupply = 0;
            foreach (var u in army) if (!attackers.Contains(u)) armySupply += u.def.supply;

            if (w.elapsed >= nextAttackAllowed && armySupply >= attackThreshold)
            {
                var target = PickTarget();
                if (target != null)
                {
                    foreach (var u in army)
                        if (!attackers.Contains(u)) { attackers.Add(u); u.AttackMoveTo(target.Value); }
                    attackThreshold = Mathf.Min(attackThreshold + 6, 40);
                    nextAttackAllowed = w.elapsed + (diff == Difficulty.Easy ? 150f : 90f);
                }
            }

            // keep attackers pushing once they've finished their current order
            if (attackers.Count > 0)
            {
                var t = PickTarget();
                foreach (var u in attackers) if (u.IsIdle && t != null) u.AttackMoveTo(t.Value);
            }
        }

        Vector3? PickTarget()
        {
            // the AI knows where buildings are; it heads for the nearest one to its army, or the player's base
            Building best = null; float bestD = float.MaxValue;
            var home = w.MainBase(me);
            Vector3 from = home != null ? home.Center : MapCenter();
            foreach (var b in w.buildings)
            {
                if (b.owner != foe) continue;
                float d = Unit.Dist2D(from, b.Center);
                if (d < bestD) { bestD = d; best = b; }
            }
            return best != null ? best.Center : (Vector3?)null;
        }

        void AllIn()
        {
            var t = PickTarget();
            if (t == null) return;
            foreach (var u in w.units) if (u.owner == me && u.IsIdle) u.AttackMoveTo(t.Value);
        }

        // ---------- Construction ----------

        bool TryBuild(BuildingDef def, Building hq, List<Unit> workers)
        {
            if (!me.CanAfford(def.ore, def.flux)) return false;
            if (!string.IsNullOrEmpty(def.requires) && !w.HasComplete(me, def.requires)) return false;
            var spot = FindSpot(def, hq);
            if (spot == null) return false;
            Unit builder = null; float bestD = float.MaxValue;
            Vector3 site = new Vector3(spot.Value.x + def.size * 0.5f, 0, spot.Value.y + def.size * 0.5f);
            foreach (var u in workers)
            {
                if (u.order == OrderType.Build || u.carry > 0) continue;
                float d = Unit.Dist2D(u.Pos, site);
                if (d < bestD) { bestD = d; builder = u; }
            }
            if (builder == null) return false;
            return w.TryStartBuilding(builder, def, spot.Value, out _);
        }

        Vector2Int? FindSpot(BuildingDef def, Building hq)
        {
            Vector3 c = hq.Center;
            Vector3 away = (MapCenter() - c).normalized;
            int s = def.size;
            for (int r = 5; r < 20; r++)
            {
                for (int k = 0; k < 24; k++)
                {
                    float a = Mathf.Atan2(away.z, away.x) + (k % 2 == 0 ? 1 : -1) * (k / 2) * 0.26f;
                    int x = Mathf.RoundToInt(c.x + Mathf.Cos(a) * r - s * 0.5f);
                    int y = Mathf.RoundToInt(c.z + Mathf.Sin(a) * r - s * 0.5f);
                    var cell = new Vector2Int(x, y);
                    if (!w.CanPlace(def, cell, me, out _)) continue;
                    if (!w.grid.IsRectFree(x - 1, y - 1, s + 2, s + 2)) continue;   // leave walking room
                    if (NearResources(x - 2, y - 2, s + 4)) continue;               // keep mining lines clear
                    return cell;
                }
            }
            return null;
        }

        bool NearResources(int x0, int y0, int size)
        {
            for (int y = y0; y < y0 + size; y++)
                for (int x = x0; x < x0 + size; x++)
                    if (w.grid.Kind(x, y) == 3) return true;
            return false;
        }
    }
}

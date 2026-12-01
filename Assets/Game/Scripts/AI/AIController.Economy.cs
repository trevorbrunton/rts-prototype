using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    /// <summary>Economy: workers, supply, structures, foundations, expansions and production.</summary>
    public partial class AIController
    {
        int[] oreAt = new int[4], fluxAt = new int[4];
        int startBases = -1;
        bool saving;
        Vector3 rally;

        // a base site we are walking a worker to before placing anything there (we only build where we can see)
        int expandSite = -1;
        Unit expandBuilder;
        float expandSince;

        // unfinished structures: last progress and when it last moved
        readonly List<Building> foundations = new List<Building>();
        readonly List<float> foundationProgress = new List<float>(), foundationMovedAt = new List<float>();

        // ---------- Foundations and losing every base ----------

        /// <summary>Keeps a worker on every unfinished structure and cancels ones that make no progress.</summary>
        void ManageFoundations()
        {
            for (int i = foundations.Count - 1; i >= 0; i--)
                if (foundations[i] == null || !foundations[i].alive || foundations[i].complete)
                { foundations.RemoveAt(i); foundationProgress.RemoveAt(i); foundationMovedAt.RemoveAt(i); }
            foreach (var b in myBuildings)
            {
                if (b.complete) continue;
                int k = foundations.IndexOf(b);
                if (k < 0) { foundations.Add(b); foundationProgress.Add(b.progress); foundationMovedAt.Add(now); continue; }
                if (b.progress > foundationProgress[k]) { foundationProgress[k] = b.progress; foundationMovedAt[k] = now; }
                bool hasBuilder = false;
                foreach (var u in w.units) if (u.owner == me && u.alive && u.order == OrderType.Build && u.buildTarget == b) { hasBuilder = true; break; }
                Unit free = hasBuilder ? null : NearestWorker(b.Center);
                switch (ConstructionLogic.ForFoundation(hasBuilder, free != null, now - foundationMovedAt[k], profile.foundationGiveUp))
                {
                    case FoundationAction.SendWorker: free.Build(b); break;
                    case FoundationAction.Cancel: b.CancelConstruction(); stats.foundationsCancelled++; break;
                }
            }
        }

        void HandleNoBase()
        {
            var hq = f.Building(f.hq);
            switch (BaseRecovery.WhenNoBase(pendingBases + (expandSite >= 0 ? 1 : 0), BaseRecovery.Builders(workers.Count, expandBuilder != null, false /* ScoutHome put a worker scout back in workers */), me.ore, me.flux, hq))
            {
                case NoBaseAction.WaitForBase:
                    stats.plan = "rebuild";
                    if (expandSite >= 0) ContinueExpansion(hq);
                    break;
                case NoBaseAction.RebuildBase:
                    stats.plan = "rebuild";
                    MarkFreeSites();
                    int pick = ExpansionPlanner.ChooseSite(sites, siteFree, homePos, EnemyHome());
                    if (pick < 0) pick = ExpansionPlanner.ChooseSite(sites, siteFree, homePos, null);
                    if (pick < 0 || !StartExpansion(pick)) { stats.plan = "all-in"; AllIn(); }
                    else stats.rebuilds++;
                    break;
                default:
                    stats.plan = "all-in";
                    AllIn();
                    break;
            }
        }

        // ---------- Workers ----------

        void ManageWorkers()
        {
            bool wantFlux = w.HasComplete(me, f.barracks);
            int perVent = me.flux > profile.fluxBank ? 1 : profile.fluxWorkersPerBase;   // flux piling up: mine ore instead
            if (oreAt.Length < bases.Count) { oreAt = new int[bases.Count * 2]; fluxAt = new int[bases.Count * 2]; }
            for (int i = 0; i < bases.Count; i++) { oreAt[i] = 0; fluxAt[i] = 0; }
            foreach (var u in workers)
            {
                if (u.gatherNode == null || u.order != OrderType.Gather && u.order != OrderType.ReturnCargo) continue;
                int bi = BaseNear(u.gatherNode.Pos, 14f);
                if (bi < 0) continue;
                if (u.gatherNode.type == ResourceType.Flux) fluxAt[bi]++; else oreAt[bi]++;
            }

            foreach (var u in workers)
            {
                if (!u.IsIdle) continue;
                ResourceNode node = null;
                int pick = -1; int best = int.MaxValue;
                for (int i = 0; i < bases.Count; i++)
                {
                    if (!bases[i].complete) continue;
                    if (wantFlux && fluxAt[i] < perVent && w.FindNearestResource(bases[i].Center, ResourceType.Flux, 12f) is ResourceNode vent)
                    { node = vent; fluxAt[i]++; break; }
                    if (oreAt[i] < best && w.FindNearestResource(bases[i].Center, ResourceType.Ore, 12f) != null) { best = oreAt[i]; pick = i; }
                }
                if (node == null && pick >= 0) { node = w.FindNearestResource(bases[pick].Center, ResourceType.Ore, 12f); oreAt[pick]++; }
                if (node == null) node = w.FindNearestResource(u.Pos, ResourceType.Ore, profile.workerSearchRadius);
                if (node != null) u.Gather(node);
            }

            // move miners from an oversaturated base to an undersaturated one, and keep flux vents worked
            for (int i = 0; i < bases.Count; i++)
            {
                if (!bases[i].complete) continue;
                int moveTo = -1;
                if (oreAt[i] > profile.workersPerBase)
                    for (int j = 0; j < bases.Count; j++)
                        if (j != i && bases[j].complete && oreAt[j] < profile.workersPerBase - 4 && w.FindNearestResource(bases[j].Center, ResourceType.Ore, 12f) != null) { moveTo = j; break; }
                ResourceNode vent = wantFlux && fluxAt[i] < perVent ? w.FindNearestResource(bases[i].Center, ResourceType.Flux, 12f) : null;
                if (fluxAt[i] > perVent) FluxToOre(i, fluxAt[i] - perVent);
                if (moveTo < 0 && vent == null) continue;
                int moved = 0;
                foreach (var u in workers)
                {
                    if (u.order != OrderType.Gather || u.carry > 0 || u.gatherNode == null || u.gatherNode.type != ResourceType.Ore) continue;
                    if (BaseNear(u.gatherNode.Pos, 14f) != i) continue;
                    if (vent != null && fluxAt[i] < perVent) { u.Gather(vent); fluxAt[i]++; oreAt[i]--; continue; }
                    if (moveTo >= 0 && moved < 3)
                    {
                        var node = w.FindNearestResource(bases[moveTo].Center, ResourceType.Ore, 12f);
                        if (node == null) break;
                        u.Gather(node); moved++; oreAt[i]--; oreAt[moveTo]++;
                    }
                    if ((vent == null || fluxAt[i] >= perVent) && (moveTo < 0 || moved >= 3)) break;
                }
            }
        }

        void FluxToOre(int baseIndex, int count)
        {
            var ore = w.FindNearestResource(bases[baseIndex].Center, ResourceType.Ore, 12f);
            if (ore == null) return;
            foreach (var u in workers)
            {
                if (count <= 0) return;
                if (u.order != OrderType.Gather || u.carry > 0 || u.gatherNode == null || u.gatherNode.type != ResourceType.Flux) continue;
                if (BaseNear(u.gatherNode.Pos, 14f) != baseIndex) continue;
                u.Gather(ore); count--; fluxAt[baseIndex]--; oreAt[baseIndex]++;
            }
        }

        void TrainWorkers()
        {
            int mining = 0;
            foreach (var b in bases) if (b.complete && w.FindNearestResource(b.Center, ResourceType.Ore, 12f) != null) mining++;
            if (profile.workersAhead && mining > 0 && (pendingBases > 0 || expandSite >= 0)) mining++;
            // no ore left near any base: no more workers until a new base is up
            int target = mining == 0 ? 0 : Mathf.Min(profile.maxWorkers, mining * (profile.workersPerBase + profile.fluxWorkersPerBase) + 2);
            int have = workers.Count + queuedWorkers + (scout != null && !scoutIsSoldier ? 1 : 0) + (expandBuilder != null ? 1 : 0);
            foreach (var b in bases)
            {
                if (have >= target) return;
                if (!b.complete || b.queue.Count >= profile.queueDepth) continue;
                if (b.Enqueue(f.WorkerDef, out _)) have++;
            }
        }

        void ManageSupply()
        {
            if (me.supplyCap >= Player.MaxSupply) return;
            int free = me.SupplyLimit - me.supplyUsed;
            int pending = 0, producers = 0;
            foreach (var b in myBuildings)
            {
                if (!b.complete && b.def.supplyProvided > 0) pending++;
                if (b.complete && b.def.trains.Count > 0) producers++;
            }
            int want = 2 + 2 * producers * profile.queueDepth;   // deeper queues use supply faster
            if (free <= want && pending < profile.maxPendingSupply) TryBuild(f.Building(f.supply), main);
        }

        // ---------- Expansions ----------

        void MarkFreeSites()
        {
            for (int i = 0; i < sites.Count; i++)
            {
                bool free = siteHasOre[i] && now >= siteBlockedUntil[i] && !intel.AnyStructureNear(sites[i], 7f);
                if (free) foreach (var b in myBuildings) if (Unit.Dist2D(b.Center, sites[i]) < 7f) { free = false; break; }
                if (free) foreach (var e in seenUnits) if (!e.IsWorker && Unit.Dist2D(e.Pos, sites[i]) < profile.threatRadius - 2f) { free = false; break; }
                siteFree[i] = free;
            }
        }

        void ManageExpansion()
        {
            var hqDef = f.Building(f.hq);
            bool waiting = false;
            if (expandSite >= 0) ContinueExpansion(hqDef);
            else if (ExpansionPlanner.ShouldExpand(workers.Count, completeBases, pendingBases, profile, now, me.ore, threat))
            {
                MarkFreeSites();
                int pick = ExpansionPlanner.ChooseSite(sites, siteFree, homePos, EnemyHome());
                if (pick >= 0)
                {
                    if (me.ore < hqDef.ore - 150) waiting = true;   // set off a little before it can be paid for
                    else StartExpansion(pick);
                }
            }
            // keep the HQ's ore for the whole trip, not just once the builder is there
            saving = ExpansionPlanner.SavingForBase(expandSite >= 0, waiting);
        }

        bool StartExpansion(int site)
        {
            var builder = NearestWorker(sites[site]);
            if (builder == null) return false;
            expandSite = site; expandBuilder = builder; expandSince = now;
            workers.Remove(builder);
            builder.MoveTo(sites[site]);
            return true;
        }

        /// <summary>Walks the builder to the site and places the base once the site is in view, so nothing unseen leaks out.</summary>
        void ContinueExpansion(BuildingDef hqDef)
        {
            int i = expandSite;
            if (expandBuilder == null || !expandBuilder.alive || now - expandSince > profile.expansionTrip)
            { siteBlockedUntil[i] = now + 60f; EndExpansion(); return; }
            if (vision == null || !vision.SeesRect(siteCells[i], hqDef.size) || Unit.Dist2D(expandBuilder.Pos, sites[i]) > 6f)
            {
                if (expandBuilder.IsIdle) expandBuilder.MoveTo(sites[i]);
                return;
            }
            if (!me.CanAfford(hqDef.ore, hqDef.flux)) return;   // keep saving (see ManageExpansion)
            if (w.CanPlace(hqDef, siteCells[i], me, out _) && w.TryStartBuilding(expandBuilder, hqDef, siteCells[i], out _)) { expandBuilder = null; EndExpansion(); return; }
            siteBlockedUntil[i] = now + 90f;   // something we can now see is in the way
            EndExpansion();
        }

        void EndExpansion()
        {
            if (expandBuilder != null && expandBuilder.alive)
            {
                var node = w.FindNearestResource(expandBuilder.Pos, ResourceType.Ore, profile.workerSearchRadius);
                if (node != null) expandBuilder.Gather(node); else expandBuilder.Stop();
            }
            expandBuilder = null; expandSite = -1;
        }

        // ---------- Structures ----------

        void ManageStructures()
        {
            int rax = w.CountBuildings(me, f.barracks), foundry = w.CountBuildings(me, f.foundry);
            bool raxDone = w.HasComplete(me, f.barracks);
            int n = workers.Count;
            if (rax == 0) { if (n >= profile.barracksAtWorkers) TryBuild(f.Building(f.barracks), main); return; }
            if (foundry == 0 && raxDone && n >= profile.foundryAtWorkers) { TryBuild(f.Building(f.foundry), main); return; }
            if (rax == 1 && n >= profile.secondBarracksAtWorkers && rax < profile.maxBarracks) { TryBuild(f.Building(f.barracks), main); return; }
            if (saving) return;
            if (foundry > 0 && foundry < CounterPicker.DesiredFoundries(enemyArmy, profile, completeBases) && raxDone && me.flux >= profile.foundryFlux) { TryBuild(f.Building(f.foundry), main); return; }
            if (army.Count >= 4 || threat)
            {
                var turret = f.Building(f.turret);
                foreach (var b in bases)
                {
                    if (!b.complete) continue;
                    int want = b == main ? profile.turretsPerBase : profile.turretsPerBase - 1;
                    if (CountNear(turret.id, b.Center, 12f) < want) { TryBuild(turret, b); return; }
                }
            }
            if (rax < profile.maxBarracks && me.ore > profile.extraBarracksOre && rax + foundry < 2 + 2 * completeBases) TryBuild(f.Building(f.barracks), main);
        }

        int CountNear(string id, Vector3 p, float r)
        {
            int c = 0;
            foreach (var b in myBuildings) if (b.def.id == id && Unit.Dist2D(b.Center, p) < r) c++;
            return c;
        }

        bool TryBuild(BuildingDef def, Building near)
        {
            if (near == null || !me.CanAfford(def.ore, def.flux)) return false;
            if (!string.IsNullOrEmpty(def.requires) && !w.HasComplete(me, def.requires)) return false;
            var spot = FindSpot(def, near);
            if (spot == null) return false;
            var builder = NearestWorker(new Vector3(spot.Value.x + def.size * 0.5f, 0, spot.Value.y + def.size * 0.5f));
            return builder != null && w.TryStartBuilding(builder, def, spot.Value, out _);
        }

        Vector2Int? FindSpot(BuildingDef def, Building near)
        {
            Vector3 c = near.Center;
            Vector3 away = Toward(c, MapCenter());
            int s = def.size;
            for (int r = 5; r < 20; r++)
            {
                for (int k = 0; k < 24; k++)
                {
                    float a = Mathf.Atan2(away.z, away.x) + (k % 2 == 0 ? 1 : -1) * (k / 2) * 0.26f;
                    int x = Mathf.RoundToInt(c.x + Mathf.Cos(a) * r - s * 0.5f);
                    int y = Mathf.RoundToInt(c.z + Mathf.Sin(a) * r - s * 0.5f);
                    var cell = new Vector2Int(x, y);
                    if (vision != null && !vision.SeesRect(cell, s)) continue;      // only build where we can see
                    if (!w.CanPlace(def, cell, me, out _)) continue;
                    if (!w.grid.IsRectFree(x - 1, y - 1, s + 2, s + 2)) continue;   // leave walking room
                    if (NearResources(x - 2, y - 2, s + 4)) continue;               // keep mining lines clear
                    if (BlocksSite(x, y, s)) continue;                              // keep base sites open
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

        /// <summary>True if a footprint would sit on a base site that, as far as we know, is still open.</summary>
        bool BlocksSite(int x, int y, int s)
        {
            for (int i = 0; i < siteCells.Count; i++)
            {
                var c = siteCells[i];
                if (!(x < c.x + 5 && x + s > c.x - 1 && y < c.y + 5 && y + s > c.y - 1)) continue;
                bool taken = intel.AnyStructureNear(sites[i], 3f);
                if (!taken) foreach (var b in myBuildings) if (b.def.dropOff && Unit.Dist2D(b.Center, sites[i]) < 3f) { taken = true; break; }
                if (!taken) return true;
            }
            return false;
        }

        // ---------- Production ----------

        void ManageProduction()
        {
            float heavyShare = profile.counterPick ? CounterPicker.HeavyShare(enemyArmy) : 0.3f;
            UnitDef heavy = null;
            int raidersHave = 0;
            foreach (var u in army) if (u.def.role == UnitRole.Raider) raidersHave++;
            foreach (var b in myBuildings)
                if (b.complete && b.def.id == f.foundry && b.queue.Count == 0 && b.def.trains.Count > 0) { heavy = f.Unit(b.def.trains[0]); break; }

            foreach (var b in myBuildings)
            {
                if (!b.complete || b.def.trains.Count == 0 || b.def.dropOff) continue;
                if (!b.hasRally || (b.rallyPoint - rally).sqrMagnitude > 1f) b.SetRally(rally, null);   // follows the main base
                while (b.queue.Count < profile.queueDepth)
                {
                    var pick = Choose(b.def, raidersHave);
                    // keep ore for heavy units when the enemy fields armour and the foundry is waiting
                    bool heavyFirst = heavyShare >= 0.5f;
                    if (heavy != null && heavyFirst && b.def.id != f.foundry && me.flux >= heavy.flux && me.ore - pick.ore < heavy.ore && !threat) break;
                    if (!ExpansionPlanner.MaySpend(saving, threat, me.ore, pick.ore, f.Building(f.hq).ore)) break;
                    if (!b.Enqueue(pick, out _)) break;
                    if (pick.role == UnitRole.Raider) raidersHave++;
                }
            }
        }

        UnitDef Choose(BuildingDef b, int raidersHave)
        {
            int n = b.trains.Count;
            if (n == 1) return f.Unit(b.trains[0]);
            if (profile.harass && raidersHave < 4)
                foreach (var id in b.trains) if (f.Unit(id).role == UnitRole.Raider) return f.Unit(id);
            bool best = rng.NextDouble() < profile.bestPickChance;
            if (profile.counterPick) return best ? CounterPicker.Best(f, b, enemyArmy) : f.Unit(b.trains[rng.Next(n)]);
            // no counter-picking: mostly the first option, otherwise any of the others
            return f.Unit(b.trains[best ? 0 : 1 + rng.Next(n - 1)]);
        }
    }
}

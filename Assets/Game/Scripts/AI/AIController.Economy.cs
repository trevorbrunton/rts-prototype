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
        bool rebuildTrip;   // the trip replaces a lost (or falling) main base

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
            int builders = BaseRecovery.Builders(workers.Count, expandBuilder != null, false /* ScoutHome put a worker scout back in workers */);
            bool underway = pendingBases > 0 || expandSite >= 0;
            // pick the site first: cancelling the queue is pointless with nowhere to build
            int pick = builders > 0 && !underway ? PickRebuildSite(true) : -1;
            // short of a new base's price: queued units and research are refunded in full when cancelled
            if (BaseRecovery.ShouldRaiseFunds(builders, underway, me.ore, QueuedOre(), hq, pick >= 0)) RaiseFunds();
            switch (BaseRecovery.WhenNoBase(pendingBases + (expandSite >= 0 ? 1 : 0), builders, me.ore, me.flux, hq))
            {
                case NoBaseAction.WaitForBase:
                    stats.plan = "rebuild";
                    if (expandSite >= 0) ContinueExpansion(hq);
                    break;
                case NoBaseAction.RebuildBase:
                    stats.plan = "rebuild";
                    if (pick < 0 || !StartExpansion(pick)) { stats.plan = "all-in"; AllIn(); }
                    else rebuildTrip = true;
                    break;
                default:
                    stats.plan = "all-in";
                    AllIn();
                    break;
            }
        }

        /// <summary>
        /// A site for a new main base: the nearest free one on our side, else anywhere free. Only with no base left
        /// (<paramref name="noBaseLeft"/>), when the rest are ruled out by recent failures or enemies seen near them,
        /// any site with ore and no known enemy structure (BaseRecovery.RebuildSite).
        /// </summary>
        int PickRebuildSite(bool noBaseLeft)
        {
            MarkFreeSites(false);
            int pick = ExpansionPlanner.ChooseSite(sites, siteFree, homePos, EnemyHome());
            if (pick < 0) pick = ExpansionPlanner.ChooseSite(sites, siteFree, homePos, null);
            return BaseRecovery.RebuildSite(pick, noBaseLeft, relaxedSitePick ??= RelaxedRebuildSite);
        }

        System.Func<int> relaxedSitePick;   // cached, so picking a site doesn't allocate

        int RelaxedRebuildSite()
        {
            MarkFreeSites(true);
            return ExpansionPlanner.ChooseSite(sites, siteFree, homePos, null);
        }

        float QueuedOre()
        {
            float sum = 0f;
            foreach (var b in myBuildings)
            {
                foreach (var q in b.queue) sum += q.ore;
                if (b.Researching) { UpgradeRules.Cost(b.research, b.ResearchLevel, out int o, out _, out _); sum += o; }
            }
            return sum;
        }

        void RaiseFunds()
        {
            var hq = f.Building(f.hq);
            foreach (var b in myBuildings)
            {
                if (me.ore >= hq.ore) return;
                while (b.queue.Count > 0 && me.ore < hq.ore) b.CancelLast();
                if (me.ore < hq.ore && b.Researching) b.CancelResearch();
            }
        }

        // ---------- Research ----------

        // ore and flux production leaves for research about to start (Hard holds production back for it)
        float researchHoldOre, researchHoldFlux;

        /// <summary>Weapons 1, Armour 1, then the level 2s, at an idle research structure, when the bank allows.</summary>
        void ManageResearch()
        {
            researchHoldOre = researchHoldFlux = 0f;
            if (profile.researchMaxLevel <= 0 || now < profile.researchAfter || keepRebuildFunds) return;
            var next = ResearchPlanner.Next(me.WeaponLevel, me.ArmorLevel, me.researching[(int)UpgradeType.Weapons], me.researching[(int)UpgradeType.Armor], profile.researchMaxLevel, profile.armorFirst);
            if (next == null) return;
            Building at = null;
            foreach (var b in myBuildings) if (b.complete && b.IsResearchBuilding && !b.Researching) { at = b; break; }
            if (at == null) return;
            int level = me.Level(next.Value) + 1;
            UpgradeRules.Cost(f.Upgrade(next.Value), level, out int ore, out int flux, out _);
            float reserve = ResearchPlanner.Reserve(profile, level);
            if (ResearchPlanner.CanStart(ore, flux, me.ore, me.flux, reserve, saving || threat))
            {
                if (at.TryResearch(next.Value, out _))
                {
                    stats.researchStarted++;
                    if (brain.Enabled) brain.Record(now, "research", next.Value.ToString().ToLowerInvariant() + " " + level, 0f, "bank " + N(me.ore) + " ore, " + N(me.flux) + " flux");
                }
                return;
            }
            if ((profile.prioritiseResearch || Holds(Stance.Tech)) && !saving && !threat) { researchHoldOre = ore + reserve; researchHoldFlux = flux + reserve; }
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
                    if (!bases[i].complete || bases[i].Adrift) continue;   // no mining around a base that is adrift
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
                if (!bases[i].complete || bases[i].Adrift) continue;   // no mining around a base that is adrift
                int moveTo = -1;
                if (oreAt[i] > profile.workersPerBase)
                    for (int j = 0; j < bases.Count; j++)
                        if (j != i && bases[j].complete && !bases[j].Adrift && oreAt[j] < profile.workersPerBase - 4 && w.FindNearestResource(bases[j].Center, ResourceType.Ore, 12f) != null) { moveTo = j; break; }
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

        /// <summary>Marks base sites we could build on. Relaxed: ignore recent failed trips and enemy units seen nearby.</summary>
        void MarkFreeSites(bool relaxed = false)
        {
            for (int i = 0; i < sites.Count; i++)
            {
                bool free = siteHasOre[i] && (relaxed || now >= siteBlockedUntil[i]) && !intel.AnyStructureNear(sites[i], 7f);
                if (free) foreach (var b in myBuildings) if (Unit.Dist2D(b.Center, sites[i]) < 7f) { free = false; break; }
                // an ally's base isn't ours to build on (chapter 4); with no ally this finds nothing
                if (free) foreach (var b in w.buildings) if (b.alive && b.owner != me && me.IsAlly(b.owner) && Unit.Dist2D(b.Center, sites[i]) < 7f) { free = false; break; }
                if (free && !relaxed) foreach (var e in seenUnits) if (!e.IsWorker && Unit.Dist2D(e.Pos, sites[i]) < profile.threatRadius - 2f) { free = false; break; }
                siteFree[i] = free;
            }
        }

        void ManageExpansion()
        {
            var hqDef = f.Building(f.hq);
            bool waiting = false;
            if (relocating != null || main.Adrift) ContinueRelocation();
            else if (expandSite >= 0) ContinueExpansion(hqDef);
            else if (BaseRecovery.EvacuateNow(pendingBases, overrun, me.ore, hqDef, workers.Count))
            {
                // the last base is falling: start the next one somewhere safer while we can still pay for it
                int pick = PickRebuildSite(false);
                if (pick >= 0 && StartExpansion(pick, SafestWorker(main.Center))) { rebuildTrip = true; stats.evacuations++; }
            }
            else if (profile.strategyLayer ? Holds(Stance.Expand) && !threat   // H2: the expand stance decides
                                           : ExpansionPlanner.ShouldExpand(workers.Count, completeBases, pendingBases, profile, now, me.ore, threat))
            {
                MarkFreeSites();
                int pick = ExpansionPlanner.ChooseSite(sites, siteFree, homePos, EnemyHome());
                if (pick >= 0)
                {
                    if (me.ore < hqDef.ore - 150) waiting = true;   // set off a little before it can be paid for
                    else if (StartExpansion(pick) && brain.Enabled)
                        brain.Record(now, "expand", "base " + (completeBases + 1), 0f, "workers " + workers.Count + "/" + completeBases * profile.workersPerBase + ", ore " + N(me.ore));
                }
            }
            // keep the HQ's ore for the whole trip, not just once the builder is there
            saving = ExpansionPlanner.SavingForBase(expandSite >= 0, waiting);
        }

        // ---------- Moorings: moving the main base ----------

        Building relocating;           // our main base, cast off and on its way to relocateSite
        int relocateSite = -1;
        float lastRelocation = -999f;

        /// <summary>Game time of the last move of our base (Moorings); saved so a load can't skip MooringTuning.RelocateGap.</summary>
        public float LastRelocation { get => lastRelocation; set => lastRelocation = value; }

        /// <summary>Our only base is overrun and can cast off: fly it to the safest free site and send the workers after it.</summary>
        bool TryRelocate()
        {
            int pick = PickRebuildSite(false);
            if (!BaseRecovery.RelocateNow(main.CanLift, overrun, relocating != null, pick >= 0, now, lastRelocation)) return false;
            if (!main.MoorAt(siteCells[pick], out _)) { siteBlockedUntil[pick] = now + 60f; return false; }
            relocating = main; relocateSite = pick; lastRelocation = now;
            stats.relocations++;
            foreach (var u in workers) if (u.order != OrderType.Build) u.MoveTo(sites[pick]);
            return true;
        }

        /// <summary>Keeps a base that is adrift heading somewhere it can moor; done once it has moored.</summary>
        void ContinueRelocation()
        {
            var b = relocating ?? main;
            if (b == null || !b.alive || !b.Adrift) { relocating = null; relocateSite = -1; return; }
            relocating = b;
            if (b.HasMoorSite) return;
            // its site was taken on the way (or a loaded save left it hovering): find another, else the nearest open ground
            Vector3? oldGoal = relocateSite >= 0 ? sites[relocateSite] : (Vector3?)null;
            if (relocateSite >= 0) siteBlockedUntil[relocateSite] = now + 90f;
            relocateSite = -1;
            int pick = PickRebuildSite(true);
            if (pick >= 0 && b.MoorAt(siteCells[pick], out _)) relocateSite = pick;
            else
            {
                var spot = w.FindLandingSpot(b, b.Center, 12);
                if (spot == null || !b.MoorAt(spot.Value, out _)) return;
            }
            // workers still walking to the old site follow the base; builders keep building
            if (oldGoal == null) return;
            var goal = b.DriftTarget;
            foreach (var u in workers)
                if (u.order == OrderType.Move && Unit.Dist2D(u.destination, oldGoal.Value) < 3f) u.MoveTo(goal);
        }

        bool StartExpansion(int site, Unit builder = null)
        {
            builder ??= NearestWorker(sites[site]);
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
            if (w.CanPlace(hqDef, siteCells[i], me, out _) && w.TryStartBuilding(expandBuilder, hqDef, siteCells[i], out _))
            {
                if (rebuildTrip) stats.rebuilds++;
                expandBuilder = null; EndExpansion(); return;
            }
            siteBlockedUntil[i] = now + 90f;   // something we can now see is in the way
            EndExpansion();
        }

        /// <summary>The free worker farthest from a danger, to slip away and start a base elsewhere.</summary>
        Unit SafestWorker(Vector3 danger)
        {
            Unit best = null; float bestD = -1f;
            foreach (var u in workers)
            {
                if (u.order == OrderType.Build) continue;
                float d = Unit.Dist2D(u.Pos, danger);
                if (d > bestD) { bestD = d; best = u; }
            }
            return best;
        }

        void EndExpansion()
        {
            if (expandBuilder != null && expandBuilder.alive)
            {
                var node = w.FindNearestResource(expandBuilder.Pos, ResourceType.Ore, profile.workerSearchRadius);
                if (node != null) expandBuilder.Gather(node); else expandBuilder.Stop();
            }
            expandBuilder = null; expandSite = -1; rebuildTrip = false;
        }

        // ---------- Structures ----------

        // keystones: one pick per tier, by this AI's own random numbers (so self-play rounds sample both)
        readonly System.Collections.Generic.Dictionary<int, KeystoneDef> keystonePick = new System.Collections.Generic.Dictionary<int, KeystoneDef>();
        static readonly int[] KeystoneTiers = { 2, 3 };

        void ManageKeystones()
        {
            if (keepRebuildFunds || saving || threat) return;   // money for a new base, an expansion or the fight comes first
            foreach (int tier in KeystoneTiers)
            {
                if (Keystones.ChosenAt(me, tier) != null || me.keystonePending.Contains(tier)) continue;
                if (!keystonePick.TryGetValue(tier, out var k)) keystonePick[tier] = k = Keystones.AIPick(f, tier, keystoneRng);
                // not at the expense of the army or of research the profile is holding money for
                if (me.ore - researchHoldOre < k.ore + 100 || me.flux - researchHoldFlux < k.flux) continue;
                foreach (var b in myBuildings)
                    if (b.def.id == Keystones.TierBuilding(f, tier).id && b.Working && b.TryKeystone(k, out _)) break;
            }
        }

        void ManageStructures()
        {
            ManageKeystones();
            int rax = w.CountBuildings(me, f.barracks), foundry = w.CountBuildings(me, f.foundry);
            bool raxDone = w.HasComplete(me, f.barracks);
            int n = workers.Count;
            if (rax == 0) { if (n >= profile.barracksAtWorkers) TryBuild(f.Building(f.barracks), main); return; }
            if (profile.prioritiseResearch && profile.researchMaxLevel > 0 && w.CountBuildings(me, f.researchAt) == 0 && raxDone)
            { TryBuild(f.Building(f.researchAt), main); return; }
            if (foundry == 0 && raxDone && n >= profile.foundryAtWorkers) { TryBuild(f.Building(f.foundry), main); return; }
            if (rax == 1 && n >= profile.secondBarracksAtWorkers && rax < profile.maxBarracks) { TryBuild(f.Building(f.barracks), main); return; }
            if (saving) return;
            if (foundry > 0 && foundry < CounterPicker.DesiredFoundries(CounterView(), profile, completeBases) && raxDone && me.flux >= profile.foundryFlux) { TryBuild(f.Building(f.foundry), main); return; }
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
            // Gate Anchors (the Compact): one at home and one at the farthest base, once there are two bases
            if (f.gate != null && completeBases >= 2 && !threat && TryBuildGate()) return;
            if (rax < profile.maxBarracks && me.ore > profile.extraBarracksOre && rax + foundry < 2 + 2 * completeBases) TryBuild(f.Building(f.barracks), main);
        }

        /// <summary>The first anchor goes up at the main base, the second at the finished base farthest from the first.</summary>
        bool TryBuildGate()
        {
            var gate = f.Building(f.gate);
            Building first = null;
            int have = 0;
            foreach (var b in myBuildings) if (b.def.id == gate.id) { have++; first ??= b; }
            if (gate.maxCount > 0 && have >= gate.maxCount) return false;
            Building at = null;
            if (first == null) at = main;
            else
            {
                float best = 25f;   // not worth a second anchor any closer
                foreach (var b in bases)
                {
                    if (!b.complete || b.Adrift) continue;
                    float d = Unit.Dist2D(b.Center, first.Center);
                    if (d > best) { best = d; at = b; }
                }
            }
            return at != null && TryBuild(gate, at);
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
            float heavyShare = profile.counterPick ? CounterPicker.HeavyShare(CounterView()) : 0.3f;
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
                    var pick = SupportPick(b) ?? Choose(b.def, raidersHave);
                    // keep ore for heavy units when the enemy fields armour and the foundry is waiting
                    bool heavyFirst = heavyShare >= 0.5f;
                    if (heavy != null && heavyFirst && b.def.id != f.foundry && me.flux >= heavy.flux && me.ore - pick.ore < heavy.ore && !threat) break;
                    if (!ExpansionPlanner.MaySpend(saving, threat, me.ore, pick.ore, f.Building(f.hq).ore)) break;
                    if (keepRebuildFunds && me.ore - pick.ore < f.Building(f.hq).ore) break;
                    // Hard: research about to start keeps its price (level 1s) or its price plus a reserve (level 2s)
                    if (researchHoldOre > 0f && (me.ore - pick.ore < researchHoldOre || pick.flux > 0 && me.flux - pick.flux < researchHoldFlux)) break;
                    if (!b.Enqueue(pick, out _)) break;
                    if (pick.role == UnitRole.Raider) raidersHave++;
                }
            }
        }

        readonly float[] pickScores = new float[8];
        readonly ArmyTally lagged = new ArmyTally();
        float laggedAt = float.NegativeInfinity;

        /// <summary>
        /// The enemy army as counter-picking sees it: what scouting knows now, or with adaptDelay a copy refreshed only
        /// that often, so a slow adapter keeps building against an old picture.
        /// </summary>
        ArmyTally CounterView()
        {
            if (profile.adaptDelay <= 0f) return enemyArmy;
            if (now - laggedAt >= profile.adaptDelay) { lagged.CopyFrom(enemyArmy); laggedAt = now; }
            return lagged;
        }

        /// <summary>
        /// A rival's unit choice (RivalLogic.UnitScore): its role weights times how well each unit answers the enemy army
        /// it has seen, picked softly so the mix varies. Without counter-picking (Easy) it knows no counters, only its tastes.
        /// </summary>
        UnitDef RivalChoose(BuildingDef b)
        {
            int n = Mathf.Min(Fighters(b), pickScores.Length);
            float bestValue = 0f;
            var seen = CounterView();
            for (int i = 0; i < n; i++)
            {
                pickScores[i] = profile.counterPick ? CounterPicker.Value(f.Unit(b.trains[i]), seen) : 1f;
                bestValue = Mathf.Max(bestValue, pickScores[i]);
            }
            for (int i = 0; i < n; i++)
            {
                var u = f.Unit(b.trains[i]);
                pickScores[i] = RivalLogic.UnitScore(rival, u.role, bestValue > 0f ? pickScores[i] / bestValue : 1f, u.id);
            }
            int pick = Utility.SoftPick(pickScores, n, profile.counterPick ? rival.pickTemperature : rival.pickTemperature * 2f, rng);
            return f.Unit(b.trains[pick]);
        }

        /// <summary>How many of a structure's units fight. Support units come after them in its list (Factions.AddSupport).</summary>
        int Fighters(BuildingDef b)
        {
            int n = 0;
            foreach (var id in b.trains) if (f.Unit(id).CanFight) n++;
            return n;
        }

        /// <summary>
        /// A support unit from this structure while the army has fewer than profile.supportShare of them per fighter
        /// (queued ones count), once what it needs stands. Null otherwise, and then the usual pick runs.
        /// </summary>
        UnitDef SupportPick(Building b)
        {
            if (profile.supportShare <= 0f) return null;
            UnitDef support = null;
            foreach (var id in b.def.trains) { var u = f.Unit(id); if (u.IsSupport) { support = u; break; } }
            if (support == null || !b.CanTrain(support, out _)) return null;
            // the same purse checks as any other unit, so an unaffordable support unit never holds up the fighters
            if (!ExpansionPlanner.MaySpend(saving, threat, me.ore, support.ore, f.Building(f.hq).ore)) return null;
            if (keepRebuildFunds && me.ore - support.ore < f.Building(f.hq).ore) return null;
            if (researchHoldOre > 0f && (me.ore - support.ore < researchHoldOre || support.flux > 0 && me.flux - support.flux < researchHoldFlux)) return null;
            int have = 0, fighters = 0;
            foreach (var u in army) { if (!u.alive) continue; if (u.def.IsSupport) have++; else fighters++; }
            foreach (var mb in myBuildings) foreach (var q in mb.queue) if (q.IsSupport) have++;
            return have < Mathf.FloorToInt(fighters * profile.supportShare) ? support : null;
        }

        UnitDef Choose(BuildingDef b, int raidersHave)
        {
            int n = Fighters(b);
            if (n == 1) return f.Unit(b.trains[0]);
            if (profile.harass && raidersHave < profile.raidSize)
                foreach (var id in b.trains) if (f.Unit(id).role == UnitRole.Raider) return f.Unit(id);
            if (rival != null) return RivalChoose(b);
            bool best = rng.NextDouble() < profile.bestPickChance;
            if (profile.counterPick) return best ? CounterPicker.Best(f, b, CounterView()) : f.Unit(b.trains[rng.Next(n)]);
            // no counter-picking: mostly the first option, otherwise any of the others
            return f.Unit(b.trains[best ? 0 : 1 + rng.Next(n - 1)]);
        }
    }
}

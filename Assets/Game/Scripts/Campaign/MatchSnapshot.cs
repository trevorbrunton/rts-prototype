using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    /// <summary>
    /// Turns the running match into a SaveGame and back. Restoring rebuilds the scenario's map as usual, then replaces
    /// every unit, structure and resource node with the saved ones. Orders come back in simple form: idle, move,
    /// attack-move, hold, gather, return cargo or build; a direct attack becomes an attack-move to where the target was.
    /// Ability recharges and a unit's time in the Seam (Phasing) come back as they were.
    /// </summary>
    public static class MatchSnapshot
    {
        static int FactionIndex(FactionDef f, int fallback)
        {
            int i = System.Array.IndexOf(Factions.All, f);
            return i >= 0 ? i : fallback;
        }

        public static SaveGame Capture(GameManager gm, World w)
        {
            var s = new SaveGame
            {
                gameVersion = Application.version,
                savedAt = System.DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                scenario = gm.scenario.ToString(),
                missionId = gm.scenario == ScenarioId.Campaign && gm.missionIndex >= 0 && gm.missionIndex < CampaignDefs.Missions.Count ? CampaignDefs.Missions[gm.missionIndex].id : "",
                // a campaign mission picks its own factions: save the ones it was built with, so it rebuilds the same way
                factionIndex = gm.scenario == ScenarioId.Campaign ? FactionIndex(w.local?.faction, gm.factionIndex) : gm.factionIndex,
                enemyFactionIndex = gm.scenario == ScenarioId.Campaign ? FactionIndex(gm.enemy?.faction, gm.enemyFactionIndex) : gm.enemyFactionIndex,
                difficulty = (int)gm.difficulty,
                crewStructure = gm.crewStructure,
                shipHealth = gm.shipPerks.health, shipSight = gm.shipPerks.sight, shipGather = gm.shipPerks.gather,
                doctrine = gm.doctrine.ToString(),
                mutation = gm.mutation != null ? gm.mutation.id : null, mutationWeek = gm.mutation != null ? gm.mutationWeek : null,
                armySize = (int)gm.armySize,
                fog = gm.fogEnabled,
                elapsed = w.elapsed,
            };
            foreach (var p in w.players)
                s.players.Add(new PlayerSave { ore = p.ore, flux = p.flux, oreGathered = p.oreGathered, fluxGathered = p.fluxGathered, unitsBuilt = p.unitsBuilt, unitsLost = p.unitsLost, kills = p.kills, salvaged = p.salvaged, oreFromDebris = p.oreFromDebris, upgrades = (int[])p.upgradeLevel.Clone() });
            // the computer's last base move (Moorings), so a load doesn't let it move again at once
            foreach (var p in w.players) if (p.id < s.players.Count) s.players[p.id].team = p.team;
            foreach (var ai in new List<AIController>(gm.moreAIs) { gm.ai, gm.localAI })
                if (ai != null && ai.Owner != null && ai.Owner.id < s.players.Count) s.players[ai.Owner.id].lastRelocation = ai.LastRelocation;
            // a fallen commander's remaining wait, so a load doesn't restart it
            if (gm.commanders != null)
                foreach (var p in w.players) if (p.id < s.players.Count) s.players[p.id].commanderRespawn = gm.commanders.RespawnLeft(p);
            foreach (var p in w.players)
            {
                if (p.id >= s.players.Count) continue;
                // a strike that hasn't landed isn't saved: its cost and its use come back
                float power = p.power; int uses = p.powerUses;
                for (int k = gm.PendingPowersFor(p); k > 0 && uses > 0; k--) { uses--; power += FactionPowers.Cost(uses); }
                s.players[p.id].power = Mathf.Min(FactionPowers.Cap, power); s.players[p.id].powerUses = uses;
            }
            foreach (var p in w.players) if (p.id < s.players.Count) s.players[p.id].keystones = new List<string>(p.keystones);
            // a keystone being dedicated isn't saved either: its cost comes back
            foreach (var b in w.buildings)
                if (b != null && b.alive && b.keystone != null && b.owner != null && b.owner.id < s.players.Count)
                { s.players[b.owner.id].ore += b.keystone.ore; s.players[b.owner.id].flux += b.keystone.flux; }
            // research in progress isn't saved: give its cost back in the save so loading never loses resources
            foreach (var b in w.buildings)
            {
                if (b == null || !b.alive || !b.Researching || b.owner == null || b.owner.id >= s.players.Count) continue;
                UpgradeRules.Cost(b.research, b.ResearchLevel, out int ore, out int flux, out _);
                s.players[b.owner.id].ore += ore;
                s.players[b.owner.id].flux += flux;
            }

            foreach (var u in w.units)
            {
                if (u == null || !u.alive) continue;
                var us = new UnitSave
                {
                    def = u.def.id, owner = u.owner.id, x = u.Pos.x, z = u.Pos.z, rotY = u.transform.eulerAngles.y, hp = u.hp,
                    order = u.order.ToString(), destX = u.destination.x, destZ = u.destination.z,
                    carry = u.carry, carryType = (int)u.carryType, gatherType = (int)u.lastGatherType,
                    wave = gm.waves != null && gm.waves.IsWaveUnit(u),
                    phaseLeft = u.PhaseTimeLeft, phaseX = u.PhaseTarget.x, phaseZ = u.PhaseTarget.z, abilityCd = u.AbilityCooldownLeft,
                    hasPhaseFrom = u.Phased, phaseFromX = u.Phased ? u.PhaseOrigin.x : 0f, phaseFromZ = u.Phased ? u.PhaseOrigin.z : 0f,
                    shipBoosted = u.shipBoosted,
                    paid = u.paid, anchored = u.Anchored, heldBeforeAnchor = u.HeldBeforeAnchor,
                    follows = u.followsCommander,
                };
                if (u.order == OrderType.Attack)
                {
                    var t = u.target != null && u.target.alive ? u.target.Pos : u.Pos;
                    us.order = nameof(OrderType.AttackMove); us.destX = t.x; us.destZ = t.z;
                }
                if (u.gatherNode != null && !u.gatherNode.depleted) { us.nodeX = u.gatherNode.cell.x; us.nodeY = u.gatherNode.cell.y; }
                if (u.buildTarget != null && u.buildTarget.alive) { us.buildX = u.buildTarget.cell.x; us.buildY = u.buildTarget.cell.y; }
                // Gate Anchors: the anchor it is walking to, or the trip it is on (anchors never cast off, so a cell names one)
                if (u.TransitAnchor != null && u.TransitAnchor.alive) { us.anchorX = u.TransitAnchor.cell.x; us.anchorY = u.TransitAnchor.cell.y; }
                if (u.InGate)
                {
                    us.gateLeft = u.GateTimeLeft;
                    if (u.GateDestination != null && u.GateDestination.alive) { us.gateX = u.GateDestination.cell.x; us.gateY = u.GateDestination.cell.y; }
                    if (u.GateEntry != null && u.GateEntry.alive) { us.gateFromX = u.GateEntry.cell.x; us.gateFromY = u.GateEntry.cell.y; }
                }
                s.units.Add(us);
            }

            foreach (var b in w.buildings)
            {
                if (b == null || !b.alive) continue;
                var bs = new BuildingSave
                {
                    def = b.def.id, owner = b.owner.id, cellX = b.cell.x, cellY = b.cell.y, hp = b.hp,
                    complete = b.complete, progress = b.progress, prodTimer = b.prodTimer, seen = b.seenByLocal,
                    hasRally = b.hasRally, rallyX = b.rallyPoint.x, rallyZ = b.rallyPoint.z, paid = b.paid, debrisUsed = b.debrisUsed,
                    settle = b.SettleLeft, gateCd = b.GateCooldownLeft, relocated = b.Relocated,
                };
                if (b.Adrift)
                {
                    // Moorings: where the hulk is, where it is going and where it will moor
                    bs.adrift = true; bs.x = b.Center.x; bs.z = b.Center.z; bs.driftX = b.DriftTarget.x; bs.driftZ = b.DriftTarget.z;
                    if (b.HasMoorSite) { bs.moorX = b.MoorSite.x; bs.moorY = b.MoorSite.y; }
                }
                if (b.rallyNode != null && !b.rallyNode.depleted) { bs.rallyNodeX = b.rallyNode.cell.x; bs.rallyNodeY = b.rallyNode.cell.y; }
                foreach (var q in b.queue) bs.queue.Add(q.id);
                s.buildings.Add(bs);
            }

            foreach (var r in w.resources)
                if (r != null && !r.depleted) s.resources.Add(new ResourceSave { type = (int)r.type, cellX = r.cell.x, cellY = r.cell.y, amount = r.amount, seen = r.seenByLocal });

            if (w.fog != null) s.fogExplored = FogCodec.Encode(w.fog.ExploredMask());
            if (gm.waves != null) s.waves = new WaveSave { present = true, wave = gm.waves.wave, nextWaveAt = gm.waves.nextWaveAt };
            if (gm.mission != null) s.mission = gm.mission.Capture();
            if (gm.surge != null) s.surge = SurgeSave.From(gm.surge.Rules, gm.surge.node, gm.surge.Position);
            return s;
        }

        /// <summary>
        /// Replaces the freshly built scenario's entities with the saved ones. Entities whose type this build doesn't know
        /// are skipped and counted in the returned warning (null when everything came back).
        /// </summary>
        public static string Restore(GameManager gm, World w, SaveGame s)
        {
            int skipped = 0;
            w.ClearEntities();

            var nodes = new Dictionary<Vector2Int, ResourceNode>();
            foreach (var rs in s.resources)
            {
                if (rs.amount <= 0 || !InMap(w, rs.cellX, rs.cellY) || (rs.type != 0 && rs.type != 1)) { skipped++; continue; }
                var cell = new Vector2Int(rs.cellX, rs.cellY);
                if (nodes.ContainsKey(cell)) { skipped++; continue; }
                var n = ResourceNode.Create((ResourceType)rs.type, cell, rs.amount);
                n.seenByLocal = rs.seen;
                nodes[cell] = n;
            }

            var byCell = new Dictionary<Vector2Int, Building>();
            // An older save can hold a structure adrift that no longer casts off (since 2 Dec 2026 only the Mooring does).
            // Those come last, so they moor on ground nothing else saved claims: the nearest open site to where they hovered.
            var ordered = new List<BuildingSave>(s.buildings.Count);
            foreach (var bs in s.buildings) if (!bs.adrift || !SaveMigration.FormerlyLifted(bs.def)) ordered.Add(bs);
            foreach (var bs in s.buildings) if (bs.adrift && SaveMigration.FormerlyLifted(bs.def)) ordered.Add(bs);
            // ground saved hulks are heading for, kept clear so a stranded structure doesn't take a Mooring's site
            var reserved = new List<RectInt>();
            foreach (var bs in s.buildings)
                if (bs.adrift && bs.moorX >= 0 && bs.moorY >= 0 && bs.owner >= 0 && bs.owner < w.players.Count
                    && w.players[bs.owner].faction.buildings.TryGetValue(bs.def, out var hd) && hd.liftSpeed > 0f)
                    reserved.Add(new RectInt(bs.moorX, bs.moorY, hd.size, hd.size));
            int noRoom = 0;
            foreach (var bs in ordered)
            {
                if (bs.owner < 0 || bs.owner >= w.players.Count) { skipped++; continue; }
                var owner = w.players[bs.owner];
                if (!owner.faction.buildings.TryGetValue(bs.def, out var def) || !InMap(w, bs.cellX, bs.cellY)) { skipped++; continue; }
                var cell = new Vector2Int(bs.cellX, bs.cellY);
                if (bs.adrift && bs.complete && def.liftSpeed <= 0f)
                {
                    // where it was told to moor, if that is still good ground, else the nearest good ground to where it hovered
                    var moor = new Vector2Int(bs.moorX, bs.moorY);
                    var site = bs.moorX >= 0 && bs.moorY >= 0 && OpenSite(w, def.size, moor, reserved) ? moor
                        : NearestOpenSite(w, def.size, new Vector3(bs.x, 0f, bs.z), reserved)
                          // a crowded spot: look across the whole map rather than lose the structure
                          ?? NearestOpenSite(w, def.size, new Vector3(bs.x, 0f, bs.z), reserved, Mathf.Max(w.width, w.height));
                    if (site == null) { noRoom++; continue; }
                    cell = site.Value;
                }
                // a hulk adrift claims no cells: it may hover over rocks or other structures
                bool adrift = bs.adrift && bs.complete && def.liftSpeed > 0f;
                var b = w.SpawnBuilding(def, owner, cell, bs.complete, !adrift);
                if (adrift) b.RestoreAdrift(new Vector3(bs.x, 0f, bs.z), new Vector3(bs.driftX, 0f, bs.driftZ), bs.moorX >= 0 && bs.moorY >= 0, new Vector2Int(bs.moorX, bs.moorY));
                else b.RestoreSettle(bs.settle);
                b.RestoreGateCooldown(bs.gateCd);
                b.RestoreRelocated(bs.relocated);
                b.hp = Mathf.Clamp(bs.hp, 1f, b.maxHp);
                if (!bs.complete) b.SetConstructionProgress(bs.progress);
                foreach (var q in bs.queue)
                    if (q != null && owner.faction.units.TryGetValue(q, out var ud) && b.queue.Count < 5) b.queue.Add(ud);
                b.prodTimer = Mathf.Max(0f, bs.prodTimer);
                if (bs.hasRally) b.SetRally(new Vector3(bs.rallyX, 0, bs.rallyZ), Node(nodes, bs.rallyNodeX, bs.rallyNodeY));
                b.seenByLocal = bs.seen;
                b.paid = bs.paid;
                b.debrisUsed = Mathf.Clamp(bs.debrisUsed, 0f, def.debrisPool);
                if (!adrift) byCell[cell] = b;   // a hulk adrift has no cell of its own
            }

            var restored = new List<(Unit u, UnitSave us)>();
            foreach (var us in s.units)
            {
                if (us.owner < 0 || us.owner >= w.players.Count) { skipped++; continue; }
                var owner = w.players[us.owner];
                var def = owner.faction.FindUnit(us.def);   // the trainable roster, or the side's commander
                if (def == null) { skipped++; continue; }
                var pos = new Vector3(Mathf.Clamp(us.x, 0.5f, w.width - 0.5f), 0f, Mathf.Clamp(us.z, 0.5f, w.height - 0.5f));
                var u = w.SpawnUnit(def, owner, pos);
                if (us.shipBoosted && s.shipHealth > 0f)
                {
                    // the ship's perks, as the mission started with them, before the saved health is put back
                    u.maxHp *= s.shipHealth; u.vision *= Mathf.Max(1f, s.shipSight); u.shipBoosted = true;
                }
                u.transform.rotation = Quaternion.Euler(0f, us.rotY, 0f);
                u.paid = us.paid;
                u.hp = Mathf.Clamp(us.hp, 1f, u.maxHp);
                u.carry = Mathf.Max(0, us.carry);
                u.carryType = us.carryType == 1 ? ResourceType.Flux : ResourceType.Ore;
                u.lastGatherType = us.gatherType == 1 ? ResourceType.Flux : ResourceType.Ore;
                u.followsCommander = us.follows;
                restored.Add((u, us));
            }

            // orders once everything they can point at exists
            foreach (var (u, us) in restored)
            {
                var dest = new Vector3(us.destX, 0f, us.destZ);
                var node = Node(nodes, us.nodeX, us.nodeY);
                var order = ParseOrder(us.order);
                switch (order)
                {
                    case OrderType.Move: u.MoveTo(dest); break;
                    case OrderType.AttackMove: case OrderType.Attack: u.AttackMoveTo(dest); break;
                    case OrderType.Hold: u.HoldPosition(); break;
                    case OrderType.Gather:
                    case OrderType.ReturnCargo:
                        if (node == null) node = w.FindNearestResource(u.Pos, u.lastGatherType, 16f);
                        if (node != null) u.Gather(node);
                        if (order == OrderType.ReturnCargo || node == null) u.ReturnCargo();
                        break;
                    case OrderType.Build:
                        if (byCell.TryGetValue(new Vector2Int(us.buildX, us.buildY), out var site) && !site.complete)
                        {
                            if (node != null) u.Gather(node);   // back to mining afterwards
                            u.Build(site);
                        }
                        break;
                    case OrderType.Transit:
                        if (byCell.TryGetValue(new Vector2Int(us.anchorX, us.anchorY), out var anchor)) u.Transit(anchor);
                        break;
                }
                if (us.anchored) u.RestoreAnchor(us.heldBeforeAnchor);
                // in a Gate Anchor: comes out at the saved anchor, or where it went in if that one is gone
                if (us.gateLeft > 0f)
                    u.RestoreGate(us.gateLeft,
                        byCell.TryGetValue(new Vector2Int(us.gateFromX, us.gateFromY), out var entry) && entry.IsGate ? entry : null,
                        byCell.TryGetValue(new Vector2Int(us.gateX, us.gateY), out var exit) && exit.IsGate ? exit : null);
                if (us.wave && gm.waves != null) gm.waves.Adopt(u);
                // after its order: a unit in the Seam carries on toward where it re-emerges (orders wait until then)
                u.RestoreAbilityCooldown(us.abilityCd);
                u.RestorePhase(us.phaseLeft, new Vector3(us.phaseX, 0f, us.phaseZ), us.hasPhaseFrom ? new Vector3(us.phaseFromX, 0f, us.phaseFromZ) : (Vector3?)null);
            }

            // stats last: spawning counts as "built"
            for (int i = 0; i < w.players.Count && i < s.players.Count; i++)
            {
                var p = w.players[i]; var ps = s.players[i];
                if (ps.team >= 0) p.team = ps.team;
                p.ore = Mathf.Max(0f, ps.ore); p.flux = Mathf.Max(0f, ps.flux);
                p.oreGathered = ps.oreGathered; p.fluxGathered = ps.fluxGathered;
                p.power = Mathf.Clamp(ps.power, 0f, FactionPowers.Cap); p.powerUses = Mathf.Max(0, ps.powerUses);
                p.unitsBuilt = ps.unitsBuilt; p.unitsLost = ps.unitsLost; p.kills = ps.kills; p.salvaged = ps.salvaged; p.oreFromDebris = Mathf.Max(0f, ps.oreFromDebris);
                // researched upgrade levels (older saves have none); research in progress isn't saved and restarts from zero
                if (ps.upgrades != null)
                    for (int u = 0; u < p.upgradeLevel.Length && u < ps.upgrades.Length; u++) p.upgradeLevel[u] = Mathf.Max(0, ps.upgrades[u]);
                p.keystones.Clear(); p.keystonePending.Clear();
                if (ps.keystones != null)
                    foreach (var id in ps.keystones)
                    {
                        var k = System.Array.Find(p.faction.keystones, x => x.id == id);   // an id this build doesn't know is skipped
                        if (k != null && Keystones.ChosenAt(p, k.tier) == null) p.keystones.Add(id);   // one per tier, whatever the file says
                    }
                p.RefreshKeystones();
            }

            w.elapsed = s.elapsed;
            if (gm.waves != null && s.waves != null && s.waves.present)
            {
                gm.waves.wave = Mathf.Clamp(s.waves.wave, 0, gm.waves.totalWaves);
                gm.waves.nextWaveAt = s.waves.nextWaveAt;
            }
            string warning = null;
            if (gm.mission != null && !gm.mission.Restore(s.mission)) warning = "Mission objectives could not be restored and start over.";
            if (w.fog != null)
            {
                var mask = FogCodec.Decode(s.fogExplored, w.width * w.height);
                if (mask != null) w.fog.LoadExplored(mask);
                else if (!string.IsNullOrEmpty(s.fogExplored)) warning = (warning == null ? "" : warning + " ") + "Explored map could not be restored.";
                w.fog.Refresh();
            }
            // the computer opponent starts afresh on top of its restored base
            if (gm.ai != null)
            {
                gm.ai = Scenarios.CreateAI(gm, w, gm.enemy, w.local);
                if (gm.ai.Owner != null && gm.ai.Owner.id < s.players.Count) gm.ai.LastRelocation = s.players[gm.ai.Owner.id].lastRelocation;
            }
            for (int i = 0; i < gm.moreAIs.Count; i++)
            {
                var old = gm.moreAIs[i];
                gm.moreAIs[i] = Scenarios.CreateAI(gm, w, old.Owner, old.Foe);
                gm.moreAIs[i].foeIsACamp = old.foeIsACamp;
                if (old.foeIsACamp) foreach (var b in w.buildings) if (b.owner == old.Foe) gm.moreAIs[i].KnowOf(b);   // still briefed on the camp
                if (old.Owner != null && old.Owner.id < s.players.Count) gm.moreAIs[i].LastRelocation = s.players[old.Owner.id].lastRelocation;
            }

            var hq = w.MainBase(w.local);
            if (hq != null && CameraRig.I != null) CameraRig.I.JumpTo(hq.Center);
            if (skipped > 0) warning = (warning == null ? "" : warning + " ") + skipped + " saved item(s) were not recognised and were left out.";
            if (noRoom > 0) warning = (warning == null ? "" : warning + " ") + noRoom + " saved structure(s) adrift that can no longer cast off (a Berth, Slipway, Wreckyard or Gun Mast) found no open ground anywhere on the map to moor on and were left out.";
            return warning;
        }

        /// <summary>Order by name; numbers and names this build doesn't know (another branch's orders) load as Idle.</summary>
        static OrderType ParseOrder(string name)
        {
            if (string.IsNullOrEmpty(name) || int.TryParse(name, out _)) return OrderType.Idle;
            return System.Enum.TryParse(name, false, out OrderType o) && System.Enum.IsDefined(typeof(OrderType), o) ? o : OrderType.Idle;
        }

        static bool InMap(World w, int x, int y) => x >= 0 && y >= 0 && x < w.width && y < w.height;

        /// <summary>
        /// Whether a size x size footprint with its corner on <paramref name="c"/> is good ground to put a structure down on
        /// while loading: inside the map's 1-cell margin, open, joined to the main ground (not a sealed pocket) and clear
        /// of <paramref name="reserved"/> (the sites saved hulks are heading for). The same tests as World.CanLand.
        /// </summary>
        internal static bool OpenSite(World w, int size, Vector2Int c, List<RectInt> reserved)
        {
            if (c.x < 1 || c.y < 1 || c.x + size > w.width - 1 || c.y + size > w.height - 1) return false;
            if (!w.grid.IsRectFree(c.x, c.y, size, size) || !w.grid.OnMainGround(c)) return false;
            var r = new RectInt(c.x, c.y, size, size);
            if (reserved != null) foreach (var o in reserved) if (o.Overlaps(r)) return false;
            return true;
        }

        /// <summary>
        /// The corner cell of the OpenSite footprint nearest a hulk centred at <paramref name="center"/>, searched in rings
        /// up to <paramref name="maxR"/> cells out; null if there is none.
        /// </summary>
        internal static Vector2Int? NearestOpenSite(World w, int size, Vector3 center, List<RectInt> reserved = null, int maxR = 24)
        {
            var c0 = new Vector2Int(Mathf.RoundToInt(center.x - size * 0.5f), Mathf.RoundToInt(center.z - size * 0.5f));
            for (int r = 0; r <= maxR; r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Mathf.Abs(dx) != r && Mathf.Abs(dy) != r) continue;
                        var c = new Vector2Int(c0.x + dx, c0.y + dy);
                        if (OpenSite(w, size, c, reserved)) return c;
                    }
            return null;
        }

        static ResourceNode Node(Dictionary<Vector2Int, ResourceNode> nodes, int x, int y) =>
            x >= 0 && nodes.TryGetValue(new Vector2Int(x, y), out var n) ? n : null;
    }
}

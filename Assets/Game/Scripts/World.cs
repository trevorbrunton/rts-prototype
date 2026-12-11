using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    /// <summary>Holds everything in the current match: the map grid, players, units, buildings and resources.</summary>
    public class World : MonoBehaviour
    {
        public static World I;
        public static Transform Root => I.transform;

        [System.NonSerialized] public MapGrid grid;
        public int width, height;
        public readonly List<Player> players = new List<Player>();
        [System.NonSerialized] public Player local;
        public readonly List<Unit> units = new List<Unit>();
        public readonly List<Building> buildings = new List<Building>();
        public readonly List<ResourceNode> resources = new List<ResourceNode>();
        /// <summary>Main-base footprint cell (4x4) of every base and expansion on the map, for computer players.</summary>
        public readonly List<Vector2Int> expansionSites = new List<Vector2Int>();
        /// <summary>Sites the computer players leave alone (a mission's moor ground or contested middle). Empty in a skirmish.</summary>
        public readonly List<Vector2Int> aiSkipsSites = new List<Vector2Int>();
        public readonly List<Entity> selection = new List<Entity>();
        [System.NonSerialized] public FogOfWar fog;
        public float elapsed;
        /// <summary>
        /// Seed for gameplay randomness in the next world. Automated runs set it (and SeedFixed) for repeatable matches;
        /// normal play picks a new one per match so the computer doesn't make the same choices every game.
        /// </summary>
        public static int Seed = 1;
        public static bool SeedFixed;
        /// <summary>Gameplay randomness only. Effects, sound and model variety use UnityEngine.Random, so they can't change a match.</summary>
        [System.NonSerialized] public System.Random rng;
        readonly List<VisionMap> visions = new List<VisionMap>();
        float visionTimer;
        [System.NonSerialized] public Vector3? lastAlertPos;
        float lastAttackAlert = -99f;

        public static World Create(int w, int h)
        {
            var go = new GameObject("World");
            var world = go.AddComponent<World>();
            I = world;
            world.width = w; world.height = h;
            world.grid = new MapGrid(w, h);
            if (!SeedFixed) Seed = System.Environment.TickCount & 0x7fffffff;
            world.rng = new System.Random(Seed);
            return world;
        }

        void OnDestroy()
        {
            fog?.Dispose();
            if (I == this) I = null;
        }

        public Player AddPlayer(string name, FactionDef faction, Color color, bool human)
        {
            var p = new Player(players.Count, name, faction, color, human);
            players.Add(p);
            visions.Add(new VisionMap(width, height));
            if (human && local == null) local = p;
            return p;
        }

        // ---------- Spawning ----------

        /// <summary>Called for every unit that enters the match (weekly mutations scale them).</summary>
        public System.Action<Unit> unitSpawned;
        /// <summary>Called for every structure placed or spawned (the opening doctrine scales the player's).</summary>
        public System.Action<Building> buildingSpawned;

        /// <summary>
        /// Puts a unit on the map. <paramref name="trained"/>: it came out of production, so it counts in units built
        /// and gives salvage when killed (scenario spawns such as the starting workers, waves and restored saves don't).
        /// </summary>
        public Unit SpawnUnit(UnitDef def, Player owner, Vector3 pos, bool trained = false)
        {
            var u = Unit.Create(def, owner, pos);
            u.paid = trained;
            if (trained)
            {
                owner.unitsBuilt++;
                owner.builtByType.TryGetValue(def.id, out var n);
                owner.builtByType[def.id] = n + 1;
            }
            if (owner != local) u.SetVisible(false);
            unitSpawned?.Invoke(u);
            return u;
        }

        /// <summary><paramref name="claimCells"/> false: a hulk restored adrift (Moorings), which holds no cells.</summary>
        public Building SpawnBuilding(BuildingDef def, Player owner, Vector2Int cell, bool complete, bool claimCells = true)
        {
            var b = Building.Create(def, owner, cell, complete, claimCells);
            if (owner != local) b.SetVisible(false);
            buildingSpawned?.Invoke(b);
            return b;
        }

        public bool CanPlace(BuildingDef def, Vector2Int cell, Player p, out string reason)
        {
            reason = null;
            if (cell.x < 1 || cell.y < 1 || cell.x + def.size > width - 1 || cell.y + def.size > height - 1) { reason = "Too close to the map edge"; return false; }
            if (!grid.IsRectFree(cell.x, cell.y, def.size, def.size)) { reason = "Can't build there"; return false; }
            if (p == local && fog != null && !fog.IsExplored(cell)) { reason = "You haven't explored there"; return false; }
            if (!string.IsNullOrEmpty(def.requires) && !HasComplete(p, def.requires)) { reason = "Requires " + p.faction.Building(def.requires).name; return false; }
            if (def.maxCount > 0 && CountBuildings(p, def.id) >= def.maxCount) { reason = "You can have only " + def.maxCount + " " + def.name + "s"; return false; }
            return true;
        }

        /// <summary>
        /// Whether a structure that can cast off may moor with its corner on <paramref name="site"/>: inside the map, on
        /// open ground (its own current footprint counts as open) and, for the human, on explored ground. Units in the way
        /// are pushed aside, as when building.
        /// </summary>
        public bool CanLand(Building b, Vector2Int site, out string reason)
        {
            reason = null;
            int s = b.def.size;
            if (site.x < 1 || site.y < 1 || site.x + s > width - 1 || site.y + s > height - 1) { reason = "Too close to the map edge"; return false; }
            for (int y = site.y; y < site.y + s; y++)
                for (int x = site.x; x < site.x + s; x++)
                {
                    bool own = !b.Adrift && x >= b.cell.x && x < b.cell.x + s && y >= b.cell.y && y < b.cell.y + s;
                    if (grid.IsBlocked(x, y) && !own) { reason = "Not open ground"; return false; }
                }
            // ground troops must be able to get at it: not a sealed rock pocket (its own old footprint is fine: rock-free)
            if (!grid.OnMainGround(site)) { reason = "Ground troops couldn't reach it there"; return false; }
            if (b.owner == local && fog != null && !fog.IsExplored(site)) { reason = "You haven't explored there"; return false; }
            return true;
        }

        /// <summary>The nearest site within <paramref name="maxR"/> cells of a point where this structure could moor, or null.</summary>
        public Vector2Int? FindLandingSpot(Building b, Vector3 near, int maxR)
        {
            int s = b.def.size;
            var c0 = new Vector2Int(Mathf.RoundToInt(near.x - s * 0.5f), Mathf.RoundToInt(near.z - s * 0.5f));
            for (int r = 0; r <= maxR; r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Mathf.Abs(dx) != r && Mathf.Abs(dy) != r) continue;
                        var c = new Vector2Int(c0.x + dx, c0.y + dy);
                        if (CanLand(b, c, out _)) return c;
                    }
            return null;
        }

        /// <summary>The Gate Anchor linked to this one: its owner's other finished, living anchor (null if none).</summary>
        public Building GatePartner(Building a)
        {
            if (a == null || !a.alive || !a.complete || !a.def.gateLink) return null;
            foreach (var b in buildings)
                if (b != a && b.alive && b.complete && b.owner == a.owner && b.def.gateLink) return b;
            return null;
        }

        /// <summary>Spends resources, lays the foundation and sends the worker to build it.</summary>
        public bool TryStartBuilding(Unit worker, BuildingDef def, Vector2Int cell, out string reason)
        {
            var p = worker.owner;
            if (!CanPlace(def, cell, p, out reason)) return false;
            if (p.ore < def.ore) { reason = "Not enough ore"; if (p == local) Audio.Sting(Alert.NotEnough); return false; }
            if (p.flux < def.flux) { reason = "Not enough flux"; if (p == local) Audio.Sting(Alert.NotEnough); return false; }
            p.Spend(def.ore, def.flux);
            var b = SpawnBuilding(def, p, cell, false);
            b.paid = true;
            worker.Build(b);
            return true;
        }

        /// <summary>
        /// Removes every unit, structure and resource node without death effects or stats, and frees their grid cells.
        /// Terrain stays. Used to rebuild a match from a saved game.
        /// </summary>
        public void ClearEntities()
        {
            static void Kill(GameObject go) { go.SetActive(false); RuntimeObjects.Destroy(go); }
            selection.Clear();
            foreach (var u in units) { if (u == null) continue; u.alive = false; Kill(u.gameObject); }
            foreach (var b in buildings)
            {
                if (b == null) continue;
                if (!b.Adrift) grid.SetRect(b.cell.x, b.cell.y, b.def.size, b.def.size, 0);   // a hulk holds no cells
                b.alive = false; Kill(b.gameObject);
            }
            foreach (var r in resources)
            {
                if (r == null) continue;
                grid.SetRect(r.cell.x, r.cell.y, 1, 1, 0);
                Kill(r.gameObject);
            }
            units.Clear(); buildings.Clear(); resources.Clear();
        }

        public void OnBuildingComplete(Building b)
        {
            if (b.owner == local) { HUD.Message(b.def.name + " complete"); Audio.Sting(Alert.StructureComplete); }
        }

        public void Remove(Entity e)
        {
            selection.Remove(e);
            if (e is Unit u) units.Remove(u);
            else if (e is Building b) buildings.Remove(b);
        }

        public void NotifyAttacked(Entity victim, Entity source)
        {
            if (source == null || victim.owner == null || !victim.owner.IsEnemy(source.owner)) return;
            // nearby idle soldiers help out, an ally's too
            foreach (var u in units)
            {
                if (!victim.owner.IsAlly(u.owner) || u == victim || u.IsWorker || u.order != OrderType.Idle) continue;
                if (Unit.Dist2D(u.Pos, victim.Pos) < 8f) u.Attack(source);
            }
            if (victim.owner == local && Time.time - lastAttackAlert > 10f && GameManager.I != null && GameManager.I.state == GameState.Playing)
            {
                lastAttackAlert = Time.time;
                lastAlertPos = victim.Pos;
                HUD.Message(victim is Building ? "Your base is under attack (Space to view)" : "Your units are under attack (Space to view)");
                Audio.Sting(Alert.UnderAttack);
            }
        }

        // ---------- Queries ----------

        public bool HasComplete(Player p, string buildingId)
        {
            foreach (var b in buildings) if (b.owner == p && b.complete && b.def.id == buildingId) return true;
            return false;
        }

        public int CountBuildings(Player p, string id, bool includeUnfinished = true)
        {
            int n = 0;
            foreach (var b in buildings) if (b.owner == p && b.def.id == id && (includeUnfinished || b.complete)) n++;
            return n;
        }

        /// <summary>Whether any player hostile to p still has a structure (a skirmish is won when none does).</summary>
        public bool AnyEnemyBuilding(Player p)
        {
            foreach (var b in buildings) if (b.alive && p.IsEnemy(b.owner)) return true;
            return false;
        }

        public bool HasAnyBuilding(Player p)
        {
            foreach (var b in buildings) if (b.owner == p) return true;
            return false;
        }

        public float Rand(float min, float max) => min + (float)rng.NextDouble() * (max - min);

        /// <summary>What a player sees right now, rebuilt a few times a second.</summary>
        public VisionMap VisionOf(Player p) => p != null && p.id < visions.Count ? visions[p.id] : null;

        /// <summary>
        /// The human sees what the fog of war shows (everything when fog is off). Every other player, computer or not,
        /// sees only what its own units and structures see, by the same circles. Nobody but its owner sees a unit in the Seam.
        /// </summary>
        public bool CanSee(Player viewer, Entity e)
        {
            if (e.owner == viewer || viewer != null && viewer.IsAlly(e.owner)) return true;   // allies share sight (chapter 4)
            if (!e.Targetable) return false;
            if (viewer != null && viewer == local && viewer.isHuman) return e.visibleToLocal;
            var v = VisionOf(viewer);
            if (v == null) return true;
            return e is Building b ? v.SeesRect(b.cell, b.def.size) : v.IsVisible(e.Pos);
        }

        /// <summary>Recomputes every player's vision now (it otherwise refreshes every 0.2 s). Used after spawning test units.</summary>
        public void RefreshVisionNow()
        {
            visionTimer = 0.2f;
            foreach (var v in visions) v.Clear();
            foreach (var u in units) if (u.alive && u.owner != null) RevealFor(u.owner, u.Pos, u.vision);
            foreach (var b in buildings) if (b.alive && b.owner != null) RevealFor(b.owner, b.Center, b.vision + b.radius * 0.5f);
            fog?.Refresh(VisionOf(local));
        }

        /// <summary>What a player's units and structures see, every player on its team sees too.</summary>
        void RevealFor(Player owner, Vector3 at, float radius)
        {
            visions[owner.id].Reveal(at, radius);
            foreach (var p in players) if (p != owner && p.team == owner.team && p.id < visions.Count) visions[p.id].Reveal(at, radius);
        }

        public bool IsValidTarget(Entity attacker, Entity t)
        {
            return t != null && t.alive && t.Targetable && attacker.owner != null && attacker.owner.IsEnemy(t.owner) && CanSee(attacker.owner, t);
        }

        /// <summary>Whether any of this player's structures stands within radius of a point (the Compact's Mandate).</summary>
        public bool NearOwnStructure(Player p, Vector3 pos, float radius)
        {
            float r2 = radius * radius;
            for (int i = 0; i < buildings.Count; i++)
            {
                var b = buildings[i];
                if (b == null || !b.alive || b.owner != p) continue;
                var d = b.Center - pos; d.y = 0f;
                if (d.sqrMagnitude <= r2) return true;
            }
            return false;
        }

        /// <summary>Whether a point lies in one of this player's resonance fields (FieldRules; only the Seamkin have them).</summary>
        public bool InField(Player p, Vector3 pos)
        {
            if (p == null || !p.HasFields) return false;
            foreach (var b in buildings)
                if (b.owner == p && b.alive && FieldRules.Covers(b.def, b.complete, b.Center, pos)) return true;
            return false;
        }

        /// <summary>Nearest visible enemy within range. Prefers units that can fight back, then other units, then buildings.</summary>
        public Entity FindNearestEnemy(Entity from, float range)
        {
            Entity best = null; float bestScore = float.MaxValue;
            Vector3 p = from.Pos;
            foreach (var u in units)
            {
                if (from.owner == null || !from.owner.IsEnemy(u.owner) || !u.alive || !u.Targetable || !CanSee(from.owner, u)) continue;
                float d = Unit.Dist2D(p, u.Pos) - u.radius;
                if (d > range) continue;
                float score = d - (u.IsWorker ? 0f : 4f);
                if (score < bestScore) { bestScore = score; best = u; }
            }
            foreach (var b in buildings)
            {
                if (from.owner == null || !from.owner.IsEnemy(b.owner) || !b.alive || !CanSee(from.owner, b)) continue;
                float d = Unit.Dist2D(p, b.ClosestPoint(p));
                if (d > range) continue;
                float score = d + (b.def.IsTurret ? 0f : 6f);
                if (score < bestScore) { bestScore = score; best = b; }
            }
            return best;
        }

        public ResourceNode FindNearestResource(Vector3 p, ResourceType type, float maxDist)
        {
            ResourceNode best = null; float bestD = maxDist;
            foreach (var r in resources)
            {
                if (r.depleted || r.type != type) continue;
                float d = Unit.Dist2D(p, r.Pos);
                if (d < bestD) { bestD = d; best = r; }
            }
            return best;
        }

        public Building FindNearestDropOff(Player owner, Vector3 p)
        {
            Building best = null; float bestD = float.MaxValue;
            foreach (var b in buildings)
            {
                if (b.owner != owner || !b.Working || !b.def.dropOff) continue;   // no cargo into a hulk adrift or settling
                float d = Unit.Dist2D(p, b.Center);
                if (d < bestD) { bestD = d; best = b; }
            }
            return best;
        }

        /// <summary>Whether this player has a drop-off adrift or settling (Moorings): workers wait for it rather than give up.</summary>
        public bool HasDropOffAdriftOrSettling(Player owner)
        {
            foreach (var b in buildings) if (b.owner == owner && b.alive && b.complete && b.def.dropOff && !b.Working) return true;
            return false;
        }

        public Building MainBase(Player p)
        {
            Building best = null;
            foreach (var b in buildings)
                if (b.owner == p && b.def.dropOff && (best == null || b.complete && !best.complete)) best = b;
            return best;
        }

        /// <summary>A walkable point just outside a building, on the side facing 'toward'.</summary>
        public Vector3 FreeSpotNear(Building b, Vector3 toward)
        {
            Vector3 c = b.Center;
            Vector3 dir = toward - c; dir.y = 0;
            if (dir.sqrMagnitude < 0.01f) dir = Vector3.back;
            dir.Normalize();
            Vector3 p = c + dir * (b.def.size * 0.5f + 0.8f);
            var cell = grid.NearestFree(grid.WorldToCell(p), 8);
            Vector3 spot = MapGrid.CellCenter(cell);
            spot += new Vector3(Rand(-0.25f, 0.25f), 0, Rand(-0.25f, 0.25f));
            return spot;
        }

        // ---------- Per-frame upkeep ----------

        void Update()
        {
            if (Time.deltaTime <= 0f) return;
            elapsed += Time.deltaTime;
            RecountSupply();
            visionTimer -= Time.deltaTime;
            if (visionTimer <= 0f) RefreshVisionNow();
        }

        /// <summary>Recounts every player's supply used and cap (every frame; tests call it directly).</summary>
        public void RecountSupply()
        {
            foreach (var p in players) { p.supplyUsed = 0; p.supplyCap = 0; p.armyCount = 0; }
            foreach (var u in units)
                if (u.alive) { u.owner.supplyUsed += u.def.supply; if (ArmyRules.Counts(u.def)) u.owner.armyCount++; }
            foreach (var b in buildings)
            {
                if (!b.alive) continue;
                if (b.Working) b.owner.supplyCap += b.def.supplyProvided;   // no supply from a hulk adrift or settling
                foreach (var q in b.queue) { b.owner.supplyUsed += q.supply; if (ArmyRules.Counts(q)) b.owner.armyCount++; }
            }
        }

        void Push(Unit a, Unit b, float dt)
        {
            if (!b.alive) return;
            if (a.Phased || b.Phased || a.InGate || b.InGate) return;   // a unit in the Seam or a gate neither shoves nor is shoved
            if (a.IgnoresCrowding && b.IgnoresCrowding) return;
            if (a.IgnoresCrowding && b.owner == a.owner && b.IsWorker) return;
            if (b.IgnoresCrowding && a.owner == b.owner && a.IsWorker) return;
            Vector3 offset = b.Pos - a.Pos;
            float dx = offset.x, dz = offset.z;
            float min = a.radius + b.radius;
            float d2 = dx * dx + dz * dz;
            if (d2 >= min * min) return;
            float d = Mathf.Sqrt(d2);
            Vector3 dir = d > 0.001f ? new Vector3(dx / d, 0, dz / d) : new Vector3(Rand(-1f, 1f), 0, Rand(-1f, 1f)).normalized;
            float push = Mathf.Min(min - d, 4f * dt);
            // moving units shove idle ones more than the other way round; units on Hold stay put
            float wa = a.order == OrderType.Hold || a.Anchored ? 0f : (a.moving && !b.moving ? 0.25f : 0.5f);
            float wb = b.order == OrderType.Hold || b.Anchored ? 0f : (b.moving && !a.moving ? 0.25f : 0.5f);
            if (wa + wb <= 0f) return;
            float total = wa + wb;
            a.transform.position -= dir * push * (wa / total);
            b.transform.position += dir * push * (wb / total);
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            Separate(dt);
        }

        // spatial hash for crowding: units are bucketed into 2x2 cells so each unit only checks its neighbours
        /// <summary>Bucket size for the crowding hash: at least the largest possible overlap distance (two of the biggest unit radii).</summary>
        static readonly float BucketSize = ComputeBucketSize();

        static float ComputeBucketSize()
        {
            float maxR = 0f;
            foreach (var f in Factions.All) foreach (var u in f.units.Values) maxR = Mathf.Max(maxR, u.radius);
            return Mathf.Max(2f, maxR * 2f);
        }
        int[] bucketHead, bucketNext;
        int bucketW, bucketH;

        /// <summary>Pushes overlapping units apart and out of walls and structures.</summary>
        void Separate(float dt)
        {
            int n = units.Count;
            bucketW = Mathf.CeilToInt(width / BucketSize) + 1; bucketH = Mathf.CeilToInt(height / BucketSize) + 1;
            if (bucketHead == null || bucketHead.Length != bucketW * bucketH) bucketHead = new int[bucketW * bucketH];
            if (bucketNext == null || bucketNext.Length < n) bucketNext = new int[Mathf.Max(64, n * 2)];
            for (int i = 0; i < bucketHead.Length; i++) bucketHead[i] = -1;
            for (int i = 0; i < n; i++)
            {
                var u = units[i];
                Vector3 pos = u.Pos;
                int bx = Mathf.Clamp((int)(pos.x / BucketSize), 0, bucketW - 1), bz = Mathf.Clamp((int)(pos.z / BucketSize), 0, bucketH - 1);
                int k = bz * bucketW + bx;
                bucketNext[i] = bucketHead[k]; bucketHead[k] = i;
            }
            for (int i = 0; i < n; i++)
            {
                var a = units[i];
                if (!a.alive) continue;
                Vector3 pos = a.Pos;
                int bx = Mathf.Clamp((int)(pos.x / BucketSize), 0, bucketW - 1), bz = Mathf.Clamp((int)(pos.z / BucketSize), 0, bucketH - 1);
                for (int oz = -1; oz <= 1; oz++)
                    for (int ox = -1; ox <= 1; ox++)
                    {
                        int cx = bx + ox, cz = bz + oz;
                        if (cx < 0 || cz < 0 || cx >= bucketW || cz >= bucketH) continue;
                        for (int j = bucketHead[cz * bucketW + cx]; j >= 0; j = bucketNext[j])
                        {
                            if (j <= i) continue;   // each pair once
                            Push(a, units[j], dt);
                        }
                    }
            }
            // out of blocked cells and inside the map
            foreach (var u in units)
            {
                if (!u.alive) continue;
                Vector3 original = u.Pos;
                Vector3 p = original;
                p.x = Mathf.Clamp(p.x, 0.5f, width - 0.5f);
                p.z = Mathf.Clamp(p.z, 0.5f, height - 0.5f);
                var c = grid.WorldToCell(p);
                if (grid.IsBlocked(c) && grid.Kind(c.x, c.y) != 3 && !u.Phased && !u.InGate)   // the Seam passes under rocks and structures
                {
                    Vector3 free = MapGrid.CellCenter(grid.NearestFree(c, 10));
                    p = Vector3.MoveTowards(p, free, 6f * dt);
                }
                p.y = 0f;
                if (!p.Equals(original)) u.transform.position = p;
            }
        }
    }
}

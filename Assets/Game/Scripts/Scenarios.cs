using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    /// <summary>Builds the two phase-1 scenarios in code: a 1v1 skirmish and a wave-defence holdout.</summary>
    public static partial class Scenarios
    {
        static readonly Color PlayerBlue = new Color(0.25f, 0.6f, 1f);
        static readonly Color EnemyRed = new Color(0.95f, 0.3f, 0.25f);
        /// <summary>A computer ally's colour (chapter 4): not the player's blue, not an enemy's red.</summary>
        static readonly Color AllyTeal = new Color(0.3f, 0.85f, 0.7f);

        // ---------- Skirmish: "Ridgeline" ----------

        public static void BuildSkirmish(GameManager gm, World w)
        {
            var me = w.AddPlayer("You", gm.PlayerFaction, PlayerBlue, true);
            var foe = w.AddPlayer("Computer", gm.EnemyFaction, EnemyRed, false);
            gm.enemy = foe;
            me.ore = foe.ore = 50;   // the AI's difficulty profile sets its own mining rate
            var v = MatchVariation.Current;   // self-play perturbations; null in normal play
            if (v != null) { me.ore = v.startOre[0]; foe.ore = v.startOre[1]; }
            gm.objective = "Destroy every enemy structure. The enemy base is in the far corner.";

            Ground(w, new Color(0.22f, 0.25f, 0.22f));

            // obstacles for one half; mirrored through the centre for fairness
            var rocks = new List<RectInt>
            {
                new RectInt(30, 70, 8, 8), new RectInt(44, 56, 8, 8), new RectInt(58, 42, 6, 6),   // central ridge, gaps between
                new RectInt(28, 34, 4, 10), new RectInt(34, 26, 10, 4),                          // walls around the main ramp
                new RectInt(6, 40, 10, 3), new RectInt(40, 6, 3, 10),                            // lane edges
                new RectInt(22, 88, 6, 6), new RectInt(10, 100, 5, 5),
            };
            foreach (var r in rocks)
            {
                Rock(w, r);
                Rock(w, new RectInt(w.width - r.x - r.width, w.height - r.y - r.height, r.width, r.height));
            }

            // bases and expansions (mirrored). Self-play may also swap the corners (MatchVariation) to separate slot bias from map bias.
            bool mirror = MirrorStarts ^ (v != null && v.swapStarts);
            var start0 = RidgelineStart(0, w.width, w.height, mirror);
            var start1 = RidgelineStart(1, w.width, w.height, mirror);
            Base(w, me, start0.cell, start0.resourceDir, true, 6);
            Base(w, foe, start1.cell, start1.resourceDir, true, 6);
            Expansion(w, new Vector2Int(14, 56), new Vector2(-1, 0));
            Expansion(w, new Vector2Int(w.width - 18, w.height - 60), new Vector2(1, 0));
            Expansion(w, new Vector2Int(56, 14), new Vector2(0, -1));
            Expansion(w, new Vector2Int(w.width - 60, w.height - 18), new Vector2(0, 1));
            // contested gold-ish base in the middle: richer ore, open to attack
            Expansion(w, new Vector2Int(78, 22), new Vector2(1, -1), 1400);
            Expansion(w, new Vector2Int(w.width - 82, w.height - 26), new Vector2(-1, 1), 1400);
            if (v != null) SelfPlayMap(w, v);

            gm.ai = CreateAI(gm, w, foe, me);
            CameraRig.I.distance = 30f;
            CameraRig.I.JumpTo(new Vector3(start0.cell.x + 4, 0, start0.cell.y + 6));
        }

        /// <summary>
        /// Self-play only (DevHooks -rts-mirror-starts): slot 0 starts in the far corner and slot 1 in the near one. The
        /// factions and the slots (who is the "human" player, tick order) stay as they are, so a p0/p1 win gap that flips
        /// with this flag comes from the map, and one that doesn't comes from the slots.
        /// </summary>
        public static bool MirrorStarts;

        /// <summary>Ridgeline's main-base HQ cell and ore direction for a slot (0 near corner, 1 far corner; swapped when mirrored).</summary>
        public static (Vector2Int cell, Vector2 resourceDir) RidgelineStart(int slot, int width, int height, bool mirror)
        {
            bool near = (slot == 0) != mirror;
            return near ? (new Vector2Int(14, 14), new Vector2(-1, -1)) : (new Vector2Int(width - 18, height - 18), new Vector2(1, 1));
        }

        /// <summary>
        /// Self-play map variation: ore per base site pair (each side's copy alike) and extra mirrored rocks clear of
        /// every site (MapVariation). Runs after the bases and expansions are placed.
        /// </summary>
        static void SelfPlayMap(World w, MatchVariation v)
        {
            if (v.Has(PerturbKind.Resources))
                foreach (var n in w.resources)
                {
                    if (n.type != ResourceType.Ore) continue;   // ore varies by site; flux vents stay as they are
                    int best = 0; float bestD = float.MaxValue;
                    for (int i = 0; i < w.expansionSites.Count; i++)
                    {
                        var c = w.expansionSites[i];
                        float d = Vector2.Distance(new Vector2(c.x + 2, c.y + 2), n.cell);
                        if (d < bestD) { bestD = d; best = i; }
                    }
                    n.amount = Mathf.Max(1, Mathf.RoundToInt(n.amount * v.OreScaleForSite(best)));
                }
            if (v.extraRocks > 0)
            {
                var rocks = MapVariation.PickRocks(v.MapStream(), w.width, w.height, (x, y) => w.grid.IsBlocked(x, y), w.expansionSites, v.extraRocks);
                foreach (var r in rocks)
                {
                    Rock(w, r);
                    Rock(w, MapVariation.Mirror(r, w.width, w.height));
                }
                v.extraRocks = rocks.Count;   // the result line reports the rocks actually placed
            }
        }

        // ---------- Holdout: "Last Light" ----------

        public static void BuildHoldout(GameManager gm, World w)
        {
            var me = w.AddPlayer("You", gm.PlayerFaction, PlayerBlue, true);
            var foe = w.AddPlayer("Raiders", gm.EnemyFaction, EnemyRed, false);
            gm.enemy = foe;
            me.ore = 300; me.flux = 50;
            gm.objective = "Hold out for 10 waves. Raiders come through the west, north and east gates.";

            Ground(w, new Color(0.24f, 0.22f, 0.2f));

            // a walled compound with three gates; the south wall is solid behind the mining line
            int lo = 28, hi = 72, t = 2, gap0 = 46, gap1 = 54;
            Rock(w, new RectInt(lo, lo, hi - lo + t, t));                                     // south
            Rock(w, new RectInt(lo, hi, gap0 - lo, t)); Rock(w, new RectInt(gap1, hi, hi - gap1 + t, t)); // north, gate in the middle
            Rock(w, new RectInt(lo, lo, t, gap0 - lo)); Rock(w, new RectInt(lo, gap1, t, hi - gap1));     // west
            Rock(w, new RectInt(hi, lo, t, gap0 - lo)); Rock(w, new RectInt(hi, gap1, t, hi - gap1));     // east
            // scattered cover outside
            Rock(w, new RectInt(12, 60, 5, 4)); Rock(w, new RectInt(16, 30, 4, 6)); Rock(w, new RectInt(80, 66, 6, 4));
            Rock(w, new RectInt(60, 84, 4, 6)); Rock(w, new RectInt(36, 86, 6, 3)); Rock(w, new RectInt(84, 34, 4, 5));

            var f = me.faction;
            var hq = Base(w, me, new Vector2Int(48, 42), new Vector2(0, -1), true, 6);
            w.SpawnBuilding(f.Building(f.supply), me, new Vector2Int(38, 50), true);
            w.SpawnBuilding(f.Building(f.supply), me, new Vector2Int(60, 50), true);
            var rax = w.SpawnBuilding(f.Building(f.barracks), me, new Vector2Int(48, 56), true);
            rax.SetRally(new Vector3(50, 0, 62), null);
            var light = f.Unit(f.Building(f.barracks).trains[0]);
            for (int i = 0; i < 4; i++) w.SpawnUnit(light, me, new Vector3(47 + i * 2f, 0, 63));
            // a little ore outside the north gate rewards a risky expansion
            Expansion(w, new Vector2Int(48, 88), new Vector2(0, 1), 700);

            gm.waves = new WaveDirector(w, foe, me, gm.difficulty);
            CameraRig.I.distance = 34f;
            CameraRig.I.JumpTo(hq.Center + new Vector3(0, 0, 6));
        }

        // ---------- Building blocks ----------

        static void Ground(World w, Color c)
        {
            var g = Visuals.Prim(PrimitiveType.Cube, World.Root, new Vector3(w.width * 0.5f, -0.05f, w.height * 0.5f), new Vector3(w.width, 0.1f, w.height), GroundMaterial(c, w), false);
            g.name = "Ground";
            g.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            // faint grid every 8 units helps judge distance
            var lineColor = Visuals.Unlit(new Color(0f, 0f, 0f, 0.12f));
            for (int x = 8; x < w.width; x += 8)
                Visuals.Prim(PrimitiveType.Cube, Scenery, new Vector3(x, 0.005f, w.height * 0.5f), new Vector3(0.06f, 0.01f, w.height), lineColor, false);
            for (int z = 8; z < w.height; z += 8)
                Visuals.Prim(PrimitiveType.Cube, Scenery, new Vector3(w.width * 0.5f, 0.005f, z), new Vector3(w.width, 0.01f, 0.06f), lineColor, false);
        }

        // one ground material per colour and map size, kept for the whole session (restarts reuse it, nothing leaks)
        static readonly Dictionary<(Color, int, int), Material> groundMats = new Dictionary<(Color, int, int), Material>();

        /// <summary>A tiled ground material from generated noise, cached so restarting a match doesn't create new GPU textures.</summary>
        static Material GroundMaterial(Color c, World w)
        {
            if (groundMats.TryGetValue((c, w.width, w.height), out var m) && m != null) return m;
            const float tile = 10f;
            var tex = NoiseTexture(c);
            m = new Material(Visuals.Lit(Color.white)) { name = "Ground", mainTexture = tex };
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            m.mainTextureScale = new Vector2(w.width / tile, w.height / tile);
            groundMats[(c, w.width, w.height)] = m;
            return m;
        }

        static Texture2D NoiseTexture(Color c)
        {
            const int n = 128;
            var t = new Texture2D(n, n, TextureFormat.RGB24, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, anisoLevel = 4 };
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    // tileable value noise from a few octaves of wrapped Perlin
                    float v = 0f, amp = 0.5f, f = 4f;
                    for (int o = 0; o < 4; o++)
                    {
                        float a = Mathf.PerlinNoise(x / (float)n * f, y / (float)n * f);
                        float b = Mathf.PerlinNoise((x - n) / (float)n * f, y / (float)n * f);
                        float cc = Mathf.PerlinNoise(x / (float)n * f, (y - n) / (float)n * f);
                        float d = Mathf.PerlinNoise((x - n) / (float)n * f, (y - n) / (float)n * f);
                        float sx = x / (float)n, sy = y / (float)n;
                        v += amp * Mathf.Lerp(Mathf.Lerp(d, cc, sx), Mathf.Lerp(b, a, sx), sy);
                        amp *= 0.5f; f *= 2f;
                    }
                    px[y * n + x] = Color.Lerp(Visuals.Darken(c, 0.8f), Visuals.Darken(c, 1.25f), v);
                }
            t.SetPixels(px);
            t.Apply(true);
            return t;
        }

        /// <summary>Static map dressing (rocks, decor, grid lines) lives under one object so it can be batched.</summary>
        static Transform Scenery
        {
            get
            {
                var t = World.Root.Find("Scenery");
                if (t == null) { t = new GameObject("Scenery").transform; t.SetParent(World.Root, false); }
                return t;
            }
        }

        /// <summary>Combines the static scenery into a few big batches once the map is built.</summary>
        public static void BatchScenery() => StaticBatchingUtility.Combine(Scenery.gameObject);

        /// <summary>Scatters small decorative props on open ground. Purely visual; pathing is unaffected.</summary>
        public static void Decorate(World w)
        {
            if (Theme.Decor.Length == 0) return;
            var rng = new System.Random(w.width * 31 + w.height);
            for (int i = 0; i < w.width * w.height / 90; i++)
            {
                var cell = new Vector2Int(rng.Next(2, w.width - 2), rng.Next(2, w.height - 2));
                if (w.grid.IsBlocked(cell)) continue;
                var go = new GameObject("Decor");
                go.transform.SetParent(Scenery, false);
                go.transform.position = MapGrid.CellCenter(cell) + new Vector3((float)rng.NextDouble() - 0.5f, 0, (float)rng.NextDouble() - 0.5f);
                float sz = 0.4f + (float)rng.NextDouble() * 0.5f;
                var m = Art.Spawn(Theme.Decor[rng.Next(Theme.Decor.Length)], go.transform, new Vector2(sz, sz), sz, (float)rng.NextDouble() * 360f, null, 1f, false);
                if (m == null) { Object.Destroy(go); return; }
            }
        }

        static void Rock(World w, RectInt r)
        {
            float hgt = 1.6f + (r.width * r.height % 5) * 0.25f;
            w.grid.SetRect(r.x, r.y, r.width, r.height, 1);
            if (Theme.RockModels.Length > 0 && Art.Prefab(Theme.RockModels[0]) != null)
            {
                var holder = new GameObject("Rock").transform;
                holder.SetParent(Scenery, false);
                var rng = new System.Random(r.x * 7919 + r.y * 104729 + r.width);
                // fill the blocked rectangle with rock models about two cells across, overlapping a little
                for (float x = r.x + 1f; x < r.xMax; x += 1.6f)
                    for (float z = r.y + 1f; z < r.yMax; z += 1.6f)
                    {
                        var spot = new GameObject("RockPiece").transform;
                        spot.SetParent(holder, false);
                        spot.position = new Vector3(Mathf.Min(x, r.xMax - 1f), 0f, Mathf.Min(z, r.yMax - 1f));
                        float sz = 2.2f + (float)rng.NextDouble() * 0.8f;
                        Art.Spawn(Theme.RockModels[rng.Next(Theme.RockModels.Length)], spot, new Vector2(sz, sz), hgt * (0.8f + (float)rng.NextDouble() * 0.4f), (float)rng.NextDouble() * 360f, null, 1f, false);
                    }
                return;
            }
            var go = Visuals.Prim(PrimitiveType.Cube, Scenery, new Vector3(r.x + r.width * 0.5f, hgt * 0.5f, r.y + r.height * 0.5f), new Vector3(r.width, hgt, r.height), Visuals.Lit(new Color(0.42f, 0.38f, 0.34f)), false);
            go.name = "Rock";
        }

        /// <summary>Main base: a finished HQ, workers already mining, ore in an arc behind the HQ and two flux vents.</summary>
        static Building Base(World w, Player p, Vector2Int hqCell, Vector2 resourceDir, bool complete, int workers)
        {
            var f = p.faction;
            var hqDef = f.Building(f.hq);
            Expansion(w, hqCell, resourceDir);
            var hq = w.SpawnBuilding(hqDef, p, hqCell, complete);
            for (int i = 0; i < workers; i++)
            {
                var pos = hq.Center + new Vector3(-resourceDir.x, 0, -resourceDir.y).normalized * 3.2f + new Vector3((i % 3 - 1) * 0.9f, 0, (i / 3 - 0.5f) * 0.9f);
                var u = w.SpawnUnit(f.WorkerDef, p, pos);
                var node = w.FindNearestResource(hq.Center, ResourceType.Ore, 14f);
                if (node != null) u.Gather(node);
            }
            return hq;
        }

        /// <summary>Resource layout around a 4x4 HQ footprint at 'hqCell' (the HQ itself is not placed).</summary>
        static void Expansion(World w, Vector2Int hqCell, Vector2 resourceDir, int orePerCrystal = 900)
        {
            w.expansionSites.Add(hqCell);
            Vector2 c = new Vector2(hqCell.x + 2, hqCell.y + 2);
            Vector2 dir = resourceDir.normalized;
            float baseAngle = Mathf.Atan2(dir.y, dir.x);
            // 8 ore crystals on an arc 6-7 cells out
            for (int i = 0; i < 8; i++)
            {
                float a = baseAngle + (i - 3.5f) * 0.2f;
                float r = 6.2f + (i % 2) * 0.9f;
                var cell = new Vector2Int(Mathf.FloorToInt(c.x + Mathf.Cos(a) * r), Mathf.FloorToInt(c.y + Mathf.Sin(a) * r));
                if (!w.grid.IsBlocked(cell)) ResourceNode.Create(ResourceType.Ore, cell, orePerCrystal);
            }
            // 2 flux vents at the ends of the arc
            for (int s = -1; s <= 1; s += 2)
            {
                float a = baseAngle + s * 1.25f;
                var cell = new Vector2Int(Mathf.FloorToInt(c.x + Mathf.Cos(a) * 6.5f), Mathf.FloorToInt(c.y + Mathf.Sin(a) * 6.5f));
                if (!w.grid.IsBlocked(cell)) ResourceNode.Create(ResourceType.Flux, cell, 1600);
            }
        }
    }
}

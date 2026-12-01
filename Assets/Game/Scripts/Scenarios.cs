using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    /// <summary>Builds the two phase-1 scenarios in code: a 1v1 skirmish and a wave-defence holdout.</summary>
    public static class Scenarios
    {
        static readonly Color PlayerBlue = new Color(0.25f, 0.6f, 1f);
        static readonly Color EnemyRed = new Color(0.95f, 0.3f, 0.25f);

        // ---------- Skirmish: "Ridgeline" ----------

        public static void BuildSkirmish(GameManager gm, World w)
        {
            var me = w.AddPlayer("You", gm.PlayerFaction, PlayerBlue, true);
            var foe = w.AddPlayer("Computer", gm.EnemyFaction, EnemyRed, false);
            gm.enemy = foe;
            me.ore = foe.ore = 50;
            if (gm.difficulty == Difficulty.Easy) foe.gatherMultiplier = 0.8f;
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

            // bases and expansions (mirrored)
            Base(w, me, new Vector2Int(14, 14), new Vector2(-1, -1), true, 6);
            Base(w, foe, new Vector2Int(w.width - 18, w.height - 18), new Vector2(1, 1), true, 6);
            Expansion(w, new Vector2Int(14, 56), new Vector2(-1, 0));
            Expansion(w, new Vector2Int(w.width - 18, w.height - 60), new Vector2(1, 0));
            Expansion(w, new Vector2Int(56, 14), new Vector2(0, -1));
            Expansion(w, new Vector2Int(w.width - 60, w.height - 18), new Vector2(0, 1));
            // contested gold-ish base in the middle: richer ore, open to attack
            Expansion(w, new Vector2Int(78, 22), new Vector2(1, -1), 1400);
            Expansion(w, new Vector2Int(w.width - 82, w.height - 26), new Vector2(-1, 1), 1400);

            gm.ai = new AIController(w, foe, me, gm.difficulty);
            CameraRig.I.distance = 30f;
            CameraRig.I.JumpTo(new Vector3(18, 0, 20));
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
            var light = f.units[f.barracks == "barracks" ? "trooper" : "spiner"];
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
            var g = Visuals.Prim(PrimitiveType.Cube, World.Root, new Vector3(w.width * 0.5f, -0.05f, w.height * 0.5f), new Vector3(w.width, 0.1f, w.height), Visuals.Lit(c), false);
            g.name = "Ground";
            // faint grid every 8 units helps judge distance
            var lineColor = Visuals.Lit(Visuals.Darken(c, 0.82f));
            for (int x = 8; x < w.width; x += 8)
                Visuals.Prim(PrimitiveType.Cube, World.Root, new Vector3(x, 0.005f, w.height * 0.5f), new Vector3(0.08f, 0.01f, w.height), lineColor, false);
            for (int z = 8; z < w.height; z += 8)
                Visuals.Prim(PrimitiveType.Cube, World.Root, new Vector3(w.width * 0.5f, 0.005f, z), new Vector3(w.width, 0.01f, 0.08f), lineColor, false);
        }

        static void Rock(World w, RectInt r)
        {
            float hgt = 1.6f + (r.width * r.height % 5) * 0.25f;
            var go = Visuals.Prim(PrimitiveType.Cube, World.Root, new Vector3(r.x + r.width * 0.5f, hgt * 0.5f, r.y + r.height * 0.5f), new Vector3(r.width, hgt, r.height), Visuals.Lit(new Color(0.42f, 0.38f, 0.34f)), false);
            go.name = "Rock";
            w.grid.SetRect(r.x, r.y, r.width, r.height, 1);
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

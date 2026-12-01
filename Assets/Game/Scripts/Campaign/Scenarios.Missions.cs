using UnityEngine;

namespace RTS
{
    /// <summary>Maps for the three campaign missions. The player is always the Compact; the enemy is the Drift for now (the Seamkin in the story outline, once they exist).</summary>
    public static partial class Scenarios
    {
        // positions the mission objectives refer to
        public static readonly Vector3 LandfallGate = new Vector3(44, 0, 42);
        public static readonly Vector3 LandfallBeacon = new Vector3(36, 0, 33);
        public static readonly Vector3 HoldGate = new Vector3(36, 0, 36);
        /// <summary>A Redoubt counts as "near the gate" (Hold the Line) when its centre is this close to it.</summary>
        public const float SentryRadius = 12f;
        public static readonly Vector3 CoreCenter = new Vector3(55, 0, 55);
        public const float CoreRadius = 6f;

        /// <summary>Map size for a scenario (square).</summary>
        public static int MapSize(ScenarioId s, int mission)
        {
            switch (s)
            {
                case ScenarioId.Skirmish: return 120;
                case ScenarioId.Holdout: return 100;
                default: return mission >= 0 && mission < CampaignDefs.Missions.Count ? CampaignDefs.Missions[mission].mapSize : 96;
            }
        }

        /// <summary>The one place the computer opponent is created, so the skirmish, the campaign and restored saves agree.</summary>
        public static AIController CreateAI(GameManager gm, World w, Player ai, Player target) => new AIController(w, ai, target, gm.difficulty, World.Seed);

        public static void BuildMission(GameManager gm, World w, int index)
        {
            var me = w.AddPlayer("The Compact", Factions.Compact, PlayerBlue, true);
            var foe = w.AddPlayer("The Drift", Factions.Drift, EnemyRed, false);
            gm.enemy = foe;
            var gate = CampaignDefs.Missions[index].build(gm, w, me, foe);
            gm.mission = new MissionDirector(gm, w, index, gate);
            gm.objective = CampaignDefs.Missions[index].title;
        }

        internal static GateProp BuildLandfall(GameManager gm, World w, Player me, Player foe)
        {
            Ground(w, new Color(0.26f, 0.24f, 0.23f));
            foreach (var r in new[] { new RectInt(28, 6, 4, 9), new RectInt(6, 30, 10, 4), new RectInt(56, 20, 8, 6), new RectInt(20, 56, 7, 7), new RectInt(60, 58, 6, 10) })
                Rock(w, r);
            var f = me.faction;
            var hq = Base(w, me, new Vector2Int(12, 12), new Vector2(-1, -1), true, 0);
            for (int i = 0; i < 2; i++) w.SpawnUnit(f.WorkerDef, me, hq.Center + new Vector3(3.5f + i * 1.2f, 0, 3.2f));
            Expansion(w, new Vector2Int(54, 46), new Vector2(1, 0), 600);
            me.ore = 200; me.flux = 0;
            CameraRig.I.distance = 26f;
            CameraRig.I.JumpTo(hq.Center + new Vector3(4, 0, 6));
            return GateProp.Create(LandfallGate, 0f);
        }

        internal static GateProp BuildHoldTheLine(GameManager gm, World w, Player me, Player foe)
        {
            Ground(w, new Color(0.25f, 0.23f, 0.22f));
            foreach (var r in new[] { new RectInt(50, 30, 6, 10), new RectInt(30, 52, 10, 6), new RectInt(62, 50, 5, 5), new RectInt(8, 46, 9, 4), new RectInt(46, 8, 4, 9), new RectInt(84, 30, 6, 6), new RectInt(28, 82, 6, 6) })
                Rock(w, r);
            var f = me.faction;
            var hq = Base(w, me, new Vector2Int(12, 12), new Vector2(-1, -1), true, 4);
            w.SpawnBuilding(f.Building(f.supply), me, new Vector2Int(22, 10), true);
            var rax = w.SpawnBuilding(f.Building(f.barracks), me, new Vector2Int(11, 22), true);
            rax.SetRally(new Vector3(26, 0, 28), null);
            var picket = f.Unit("picket");
            for (int i = 0; i < 6; i++) w.SpawnUnit(picket, me, new Vector3(25 + (i % 3) * 1.3f, 0, 26 + (i / 3) * 1.3f));
            me.ore = 300; me.flux = 0;

            // the Drift camp to the north-east
            var tf = foe.faction;
            w.SpawnBuilding(tf.Building(tf.barracks), foe, new Vector2Int(76, 76), true);
            w.SpawnBuilding(tf.Building(tf.supply), foe, new Vector2Int(82, 70), true);
            w.SpawnBuilding(tf.Building(tf.turret), foe, new Vector2Int(72, 72), true);
            var deckhand = tf.Unit("deckhand");
            for (int i = 0; i < 4; i++) w.SpawnUnit(deckhand, foe, new Vector3(72 + i * 1.4f, 0, 68));
            Expansion(w, new Vector2Int(60, 12), new Vector2(0, -1), 700);

            gm.waves = new WaveDirector(w, foe, me, gm.difficulty)
            {
                totalWaves = 3, nextWaveAt = 70f, interval = 55f, sizeScale = 0.6f, finalHeavy = false,
                spawns = new[] { new Vector3(92, 0, 56), new Vector3(56, 0, 92) },
                gateNames = new[] { "east", "north" },
                targetOverride = HoldGate,     // they go for the gate, not the camp
            };
            CameraRig.I.distance = 30f;
            CameraRig.I.JumpTo(HoldGate + new Vector3(-6, 0, -6));
            return GateProp.Create(HoldGate, 0.25f);
        }

        /// <summary>
        /// No skirmish AI here: the Drift camp only guards the gate core and raids it once it starts charging.
        /// The raiders never go for the colony, which is the mystery the chapter ends on.
        /// </summary>
        internal static GateProp BuildFirstLight(GameManager gm, World w, Player me, Player foe)
        {
            Ground(w, new Color(0.24f, 0.23f, 0.24f));
            var rocks = new[] { new RectInt(30, 44, 6, 10), new RectInt(44, 26, 10, 6), new RectInt(8, 50, 10, 4), new RectInt(50, 8, 4, 10), new RectInt(36, 70, 6, 6) };
            foreach (var r in rocks)
            {
                Rock(w, r);
                Rock(w, new RectInt(w.width - r.x - r.width, w.height - r.y - r.height, r.width, r.height));
            }
            var f = me.faction;
            var hq = Base(w, me, new Vector2Int(14, 14), new Vector2(-1, -1), true, 6);
            w.SpawnBuilding(f.Building(f.supply), me, new Vector2Int(24, 12), true);
            w.SpawnBuilding(f.Building(f.barracks), me, new Vector2Int(12, 24), true).SetRally(new Vector3(30, 0, 30), null);
            for (int i = 0; i < 6; i++) w.SpawnUnit(f.Unit("picket"), me, new Vector3(27 + (i % 3) * 1.3f, 0, 27 + (i / 3) * 1.3f));
            for (int i = 0; i < 2; i++) w.SpawnUnit(f.Unit("ringrunner"), me, new Vector3(30 + i * 1.5f, 0, 25));
            me.ore = 400; me.flux = 100;
            Expansion(w, new Vector2Int(14, 58), new Vector2(-1, 0));

            // the Drift camp in the far corner: it sends the raids but never attacks the colony
            var tf = foe.faction;
            Base(w, foe, new Vector2Int(w.width - 18, w.height - 18), new Vector2(1, 1), true, 6);
            w.SpawnBuilding(tf.Building(tf.barracks), foe, new Vector2Int(w.width - 28, w.height - 14), true);
            w.SpawnBuilding(tf.Building(tf.supply), foe, new Vector2Int(w.width - 14, w.height - 26), true);
            Expansion(w, new Vector2Int(w.width - 18, w.height - 62), new Vector2(1, 0));
            w.SpawnBuilding(tf.Building(tf.turret), foe, new Vector2Int(w.width - 24, w.height - 24), true);

            // guards on the core platform
            for (int i = 0; i < 5; i++) w.SpawnUnit(tf.Unit("deckhand"), foe, CoreCenter + new Vector3(Mathf.Cos(i * 1.256f) * 3f, 0, Mathf.Sin(i * 1.256f) * 3f));
            w.SpawnUnit(tf.Unit("scrapjack"), foe, CoreCenter + new Vector3(0, 0, 1.5f));

            // raids on the core start once the player holds it (the mission director sets the first one)
            gm.waves = new WaveDirector(w, foe, me, gm.difficulty)
            {
                totalWaves = 4, nextWaveAt = 1e9f, interval = 26f, sizeScale = 0.8f, finalHeavy = true,
                spawns = new[] { new Vector3(100, 0, 72), new Vector3(72, 0, 100) },
                gateNames = new[] { "east", "north" },
                targetOverride = CoreCenter,
            };
            CameraRig.I.distance = 30f;
            CameraRig.I.JumpTo(new Vector3(24, 0, 26));
            return GateProp.Create(CoreCenter, 0.1f, CoreRadius);
        }
    }

    /// <summary>Gate 7: a ring of dark segments standing on a platform, with a lattice glow that brightens as it charges. Purely visual.</summary>
    public class GateProp : MonoBehaviour
    {
        Material glow, ring;
        Renderer zone;
        float charge = -1f;

        public static GateProp Create(Vector3 center, float charge, float platformRadius = 4.5f)
        {
            var go = new GameObject("Gate 7");
            go.transform.SetParent(World.Root, false);
            go.transform.position = center;
            var g = go.AddComponent<GateProp>();
            var metal = Visuals.Lit(new Color(0.3f, 0.32f, 0.36f));
            Visuals.Prim(PrimitiveType.Cylinder, go.transform, new Vector3(0, 0.04f, 0), new Vector3(platformRadius * 2f, 0.04f, platformRadius * 2f), Visuals.Lit(new Color(0.22f, 0.23f, 0.26f)), false)
                .GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            // the ring: 18 segments in a vertical circle across the back of the platform
            const int n = 18; const float r = 3.2f;
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n;
                var seg = Visuals.Prim(PrimitiveType.Cube, go.transform, new Vector3(Mathf.Cos(a) * r, r + 0.3f + Mathf.Sin(a) * r, 1.5f), new Vector3(1.25f, 0.5f, 0.7f), metal, false);
                seg.transform.localRotation = Quaternion.Euler(0, 0, a * Mathf.Rad2Deg + 90f);
            }
            g.glow = Visuals.NewUnlit(new Color(0.3f, 0.5f, 0.6f, 0.2f));
            var disc = Visuals.Prim(PrimitiveType.Cylinder, go.transform, new Vector3(0, r + 0.3f, 1.5f), new Vector3(r * 1.7f, 0.02f, r * 1.7f), g.glow, false);
            disc.transform.localRotation = Quaternion.Euler(90, 0, 0);
            g.ring = Visuals.NewUnlit(new Color(0.4f, 0.9f, 1f, 0.35f));
            var edge = Visuals.Prim(PrimitiveType.Cylinder, go.transform, new Vector3(0, 0.09f, 0), new Vector3(platformRadius * 2f + 0.3f, 0.01f, platformRadius * 2f + 0.3f), g.ring, false);
            g.zone = edge.GetComponent<Renderer>();
            g.SetCharge(charge);
            return g;
        }

        /// <summary>0 = cold, 1 = lit.</summary>
        public void SetCharge(float c)
        {
            c = Mathf.Clamp01(c);
            if (Mathf.Abs(c - charge) < 0.005f) return;
            charge = c;
            glow.color = Color.Lerp(new Color(0.15f, 0.22f, 0.3f, 0.25f), new Color(0.45f, 0.95f, 1f, 0.9f), c);
        }

        /// <summary>Tints the platform edge: who holds it.</summary>
        public void SetHolder(int holder)
        {
            if (zone == null) return;
            ring.color = holder > 0 ? new Color(0.3f, 1f, 0.5f, 0.55f) : holder < 0 ? new Color(1f, 0.35f, 0.3f, 0.55f) : new Color(0.4f, 0.9f, 1f, 0.35f);
        }
    }
}

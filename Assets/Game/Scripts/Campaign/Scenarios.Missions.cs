using UnityEngine;

namespace RTS
{
    /// <summary>
    /// Maps for the campaign missions. Each mission names its factions (MissionDef); chapter 1's attackers follow
    /// CampaignDefs.ChapterOneAttacker. The builders ask for units by role, so they work whichever faction they get.
    /// </summary>
    public static partial class Scenarios
    {
        // positions the mission objectives refer to
        public static readonly Vector3 LandfallGate = new Vector3(44, 0, 42);
        public static readonly Vector3 LandfallBeacon = new Vector3(36, 0, 33);
        public static readonly Vector3 HoldGate = new Vector3(36, 0, 36);
        /// <summary>A Redoubt counts as "near the gate" (Hold the Line) when its centre is this close to it.</summary>
        public const float SentryRadius = 12f;
        /// <summary>The gate core platform (First Light and Under Gate 3).</summary>
        public static readonly Vector3 CoreCenter = new Vector3(55, 0, 55);
        public const float CoreRadius = 6f;
        /// <summary>Under Gate 3: a Sounding Post this close to the gate core counts as "near the core".</summary>
        public const float FieldReach = 20f;
        /// <summary>Cold Salvage: a structure moored with its centre this close to the wreck marker meets the Moorings objective.</summary>
        public static readonly Vector3 WreckMoorSite = new Vector3(40, 0, 44);
        public const float MoorRadius = 7f;
        static readonly Vector3 BeltGate = new Vector3(62, 0, 40);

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

        /// <summary>
        /// Builds a campaign mission with the factions its definition names. A restored save rebuilds with the factions
        /// it was saved with instead (an old chapter 1 save was played against the Drift), so its units and structures fit.
        /// </summary>
        public static void BuildMission(GameManager gm, World w, int index, SaveGame restore = null)
        {
            var def = CampaignDefs.Missions[index];
            var mine = restore != null ? Factions.All[restore.factionIndex] : def.PlayerFaction;
            var theirs = restore != null ? Factions.All[restore.enemyFactionIndex] : def.EnemyFaction;
            var me = w.AddPlayer(mine.name, mine, PlayerBlue, true);
            var foe = w.AddPlayer(def.enemyName ?? theirs.name, theirs, EnemyRed, false);
            gm.enemy = foe;
            // chapter 4: a computer ally on the player's team, always the third player (saves keep players by index)
            var allied = def.AllyFaction;
            if (allied != null) w.AddPlayer(def.allyName ?? allied.name, allied, AllyTeal, false).team = me.team;
            var gate = def.build(gm, w, me, foe);
            gm.mission = new MissionDirector(gm, w, index, gate);
            gm.objective = def.title;
        }

        /// <summary>A faction's unit for a role (each faction has one per role).</summary>
        static UnitDef Role(FactionDef f, UnitRole role)
        {
            foreach (var u in f.units.Values) if (u.role == role) return u;
            return f.WorkerDef;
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

        static readonly RectInt[] HoldRocks = { new RectInt(50, 30, 6, 10), new RectInt(30, 52, 10, 6), new RectInt(62, 50, 5, 5), new RectInt(8, 46, 9, 4), new RectInt(46, 8, 4, 9), new RectInt(84, 30, 6, 6), new RectInt(28, 82, 6, 6) };

        internal static GateProp BuildHoldTheLine(GameManager gm, World w, Player me, Player foe)
        {
            Ground(w, new Color(0.25f, 0.23f, 0.22f));
            foreach (var r in HoldRocks) Rock(w, r);
            var f = me.faction;
            var hq = Base(w, me, new Vector2Int(12, 12), new Vector2(-1, -1), true, 4);
            w.SpawnBuilding(f.Building(f.supply), me, new Vector2Int(22, 10), true);
            var rax = w.SpawnBuilding(f.Building(f.barracks), me, new Vector2Int(11, 22), true);
            rax.SetRally(new Vector3(26, 0, 28), null);
            var light = Role(f, UnitRole.Light);
            for (int i = 0; i < 6; i++) w.SpawnUnit(light, me, new Vector3(25 + (i % 3) * 1.3f, 0, 26 + (i / 3) * 1.3f));
            // enough for the Redoubt and the two Gate Anchors (150 ore and 75 flux each) without stalling the lesson
            me.ore = 600; me.flux = 150;

            // the attackers' camp to the north-east
            var tf = foe.faction;
            w.SpawnBuilding(tf.Building(tf.barracks), foe, new Vector2Int(76, 76), true);
            w.SpawnBuilding(tf.Building(tf.supply), foe, new Vector2Int(82, 70), true);
            w.SpawnBuilding(tf.Building(tf.turret), foe, new Vector2Int(72, 72), true);
            var guard = Role(tf, UnitRole.Light);
            for (int i = 0; i < 4; i++) w.SpawnUnit(guard, foe, new Vector3(72 + i * 1.4f, 0, 68));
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

        /// <summary>Handshake: where the Drift land (the meet objective's marker) and the crossing the Unsung attack.</summary>
        public static readonly Vector3 DriftLanding = new Vector3(44, 0, 14);
        public static readonly Vector3 Crossing = new Vector3(30, 0, 30);
        public const float MeetRadius = 6f;
        static readonly RectInt[] HandshakeRocks = { new RectInt(50, 30, 6, 10), new RectInt(30, 52, 10, 6), new RectInt(62, 50, 5, 5), new RectInt(84, 30, 6, 6), new RectInt(28, 82, 6, 6), new RectInt(4, 34, 9, 4) };

        /// <summary>The ally in a chapter 4 mission: the third player (BuildMission adds it), or null.</summary>
        public static Player Ally(World w) => w.players.Count > 2 && w.players[2].team == w.players[0].team ? w.players[2] : null;

        /// <summary>
        /// Crossed Wires 1: the Compact colony and a Drift landing side by side, the Unsung camp to the north-east.
        /// The Unsung send waves at the crossing between the bases; the Drift are a computer player on the player's team.
        /// </summary>
        internal static GateProp BuildHandshake(GameManager gm, World w, Player me, Player foe)
        {
            Ground(w, new Color(0.25f, 0.24f, 0.23f));
            foreach (var r in HandshakeRocks) Rock(w, r);
            var f = me.faction;
            var hq = Base(w, me, new Vector2Int(12, 12), new Vector2(-1, -1), true, 4);
            w.SpawnBuilding(f.Building(f.supply), me, new Vector2Int(22, 8), true);
            var rax = w.SpawnBuilding(f.Building(f.barracks), me, new Vector2Int(10, 22), true);
            rax.SetRally(Crossing + new Vector3(-3, 0, -3), null);
            var light = Role(f, UnitRole.Light);
            for (int i = 0; i < 5; i++) w.SpawnUnit(light, me, new Vector3(22 + (i % 3) * 1.3f, 0, 20 + (i / 3) * 1.3f));
            me.ore = 400; me.flux = 100;

            // the Drift landing, east of the colony
            var ally = Ally(w);
            if (ally != null)
            {
                var af = ally.faction;
                Base(w, ally, new Vector2Int(42, 12), new Vector2(1, -1), true, 4);
                w.SpawnBuilding(af.Building(af.supply), ally, new Vector2Int(52, 18), true);
                w.SpawnBuilding(af.Building(af.barracks), ally, new Vector2Int(40, 22), true);
                var raider = Role(af, UnitRole.Light);
                for (int i = 0; i < 4; i++) w.SpawnUnit(raider, ally, new Vector3(36 + i * 1.3f, 0, 26));
                ally.ore = 300; ally.flux = 50;
            }

            // the Unsung camp to the north-east
            var camp = UnsungCamp(w, foe);
            if (ally != null)
            {
                // the Drift know where the camp is, and that it is all there is of the Unsung here
                var allyAI = CreateAI(gm, w, ally, foe);
                allyAI.foeIsACamp = true;
                foreach (var c in camp) allyAI.KnowOf(c);
                gm.moreAIs.Add(allyAI);
            }
            Expansion(w, new Vector2Int(14, 56), new Vector2(-1, 0), 700);

            gm.waves = new WaveDirector(w, foe, me, gm.difficulty)
            {
                totalWaves = 4, nextWaveAt = 100f, interval = 60f, sizeScale = 0.75f, finalHeavy = true,
                spawns = new[] { new Vector3(92, 0, 56), new Vector3(56, 0, 92) },
                gateNames = new[] { "east", "north" },
                targetOverride = Crossing,     // between the two bases: both sides have to hold it
            };
            CameraRig.I.distance = 30f;
            CameraRig.I.JumpTo(hq.Center + new Vector3(8, 0, 8));
            return null;
        }

        /// <summary>
        /// Crossed Wires 2: the Drift play, beside a Compact colony (the ally) that owns two linked Gate Anchors, one by the
        /// Drift landing and one by the hulls. The Unsung camp is north-east; its waves go for the Drift's main base.
        /// The hulls are Cold Salvage's wreck field and moor site, so the Moorings objective is the same.
        /// </summary>
        internal static GateProp BuildBorrowedHulls(GameManager gm, World w, Player me, Player foe)
        {
            Ground(w, new Color(0.23f, 0.24f, 0.25f));
            foreach (var r in HoldRocks) Rock(w, r);
            var f = me.faction;
            var hq = Base(w, me, new Vector2Int(12, 12), new Vector2(-1, -1), true, 4);
            w.SpawnBuilding(f.Building(f.supply), me, new Vector2Int(22, 10), true);
            w.SpawnBuilding(f.Building(f.barracks), me, new Vector2Int(11, 22), true).SetRally(new Vector3(24, 0, 24), null);
            for (int i = 0; i < 4; i++) w.SpawnUnit(Role(f, UnitRole.Light), me, new Vector3(23 + (i % 2) * 1.3f, 0, 24 + (i / 2) * 1.3f));
            for (int i = 0; i < 2; i++) w.SpawnUnit(Role(f, UnitRole.Raider), me, new Vector3(26 + i * 1.3f, 0, 22));
            me.ore = 350; me.flux = 50;
            w.SpawnUnit(f.WorkerDef, me, WreckMoorSite + new Vector3(-3.5f, 0, -3.5f));   // Pike, already on the hulls

            // the Compact colony to the north-west, and its two anchors on loan
            var ally = Ally(w);
            if (ally != null)
            {
                var af = ally.faction;
                Base(w, ally, new Vector2Int(10, 70), new Vector2(-1, 1), true, 4);
                w.SpawnBuilding(af.Building(af.supply), ally, new Vector2Int(20, 72), true);
                w.SpawnBuilding(af.Building(af.barracks), ally, new Vector2Int(18, 62), true);
                for (int i = 0; i < 4; i++) w.SpawnUnit(Role(af, UnitRole.Light), ally, new Vector3(22 + i * 1.3f, 0, 58));
                if (af.gate != null)
                {
                    w.SpawnBuilding(af.Building(af.gate), ally, LentAnchorHome, true);
                    w.SpawnBuilding(af.Building(af.gate), ally, LentAnchorHulls, true);
                }
                ally.ore = 300; ally.flux = 75;
            }

            var camp = UnsungCamp(w, foe);
            if (ally != null)
            {
                var allyAI = CreateAI(gm, w, ally, foe);
                allyAI.foeIsACamp = true;
                foreach (var c in camp) allyAI.KnowOf(c);
                gm.moreAIs.Add(allyAI);
            }
            // the hulls: not a base site for the colony's computer player (the Drift moor there), after a load too
            Expansion(w, new Vector2Int(38, 42), new Vector2(1, 1), 900);
            w.aiSkipsSites.Add(new Vector2Int(38, 42));
            gm.waves = new WaveDirector(w, foe, me, gm.difficulty)
            {
                totalWaves = 3, nextWaveAt = 180f, interval = 60f, sizeScale = 0.7f, finalHeavy = true,
                spawns = new[] { new Vector3(92, 0, 56), new Vector3(56, 0, 92) },
                gateNames = new[] { "east", "north" },
            };
            CameraRig.I.distance = 30f;
            CameraRig.I.JumpTo(hq.Center + new Vector3(8, 0, 10));
            return null;
        }

        /// <summary>Borrowed Hulls: the colony's two Gate Anchors, by the Drift landing and by the hulls.</summary>
        public static readonly Vector2Int LentAnchorHome = new Vector2Int(28, 16), LentAnchorHulls = new Vector2Int(32, 36);

        /// <summary>The Unsung camp in the north-east corner (chapter 4): a barracks, a supply structure and a turret, four guards.</summary>
        static Building[] UnsungCamp(World w, Player foe)
        {
            var tf = foe.faction;
            var camp = new[]
            {
                w.SpawnBuilding(tf.Building(tf.barracks), foe, new Vector2Int(76, 76), true),
                w.SpawnBuilding(tf.Building(tf.supply), foe, new Vector2Int(82, 70), true),
                w.SpawnBuilding(tf.Building(tf.turret), foe, new Vector2Int(72, 72), true),
            };
            var guard = Role(tf, UnitRole.Light);
            for (int i = 0; i < 4; i++) w.SpawnUnit(guard, foe, new Vector3(72 + i * 1.4f, 0, 68));
            return camp;
        }

        /// <summary>Crossed Wires: the Unsung Quietfold's cell and the three Sounding Posts around it (the posts objective).</summary>
        public static readonly Vector2Int UnsungHold = new Vector2Int(92, 92);
        public static readonly Vector2Int[] UnsungPosts = { new Vector2Int(82, 98), new Vector2Int(98, 82), new Vector2Int(84, 84) };
        static readonly RectInt[] CrossedRocks = { new RectInt(40, 40, 6, 6), new RectInt(64, 64, 6, 6), new RectInt(30, 70, 8, 4), new RectInt(70, 30, 4, 8), new RectInt(20, 40, 6, 3), new RectInt(40, 20, 3, 6) };

        /// <summary>
        /// Crossed Wires 3: the Compact and the Drift side by side in the south-west, the Unsung hold in the north-east,
        /// a real base with a computer player behind it. Three Sounding Posts ring the Quietfold.
        /// </summary>
        internal static GateProp BuildCrossedWires(GameManager gm, World w, Player me, Player foe)
        {
            Ground(w, new Color(0.23f, 0.22f, 0.25f));
            foreach (var r in CrossedRocks) Rock(w, r);
            var f = me.faction;
            var hq = Base(w, me, new Vector2Int(14, 14), new Vector2(-1, -1), true, 6);
            w.SpawnBuilding(f.Building(f.supply), me, new Vector2Int(24, 12), true);
            w.SpawnBuilding(f.Building(f.barracks), me, new Vector2Int(12, 24), true).SetRally(new Vector3(30, 0, 30), null);
            for (int i = 0; i < 6; i++) w.SpawnUnit(Role(f, UnitRole.Light), me, new Vector3(27 + (i % 3) * 1.3f, 0, 27 + (i / 3) * 1.3f));
            for (int i = 0; i < 2; i++) w.SpawnUnit(Role(f, UnitRole.Heavy), me, new Vector3(31 + i * 1.6f, 0, 25));
            me.ore = 500; me.flux = 150;

            var ally = Ally(w);
            if (ally != null)
            {
                var af = ally.faction;
                Base(w, ally, new Vector2Int(58, 14), new Vector2(0, -1), true, 5);
                w.SpawnBuilding(af.Building(af.supply), ally, new Vector2Int(66, 18), true);
                w.SpawnBuilding(af.Building(af.barracks), ally, new Vector2Int(56, 22), true);
                for (int i = 0; i < 5; i++) w.SpawnUnit(Role(af, UnitRole.Light), ally, new Vector3(58 + i * 1.3f, 0, 28));
                ally.ore = 400; ally.flux = 100;
            }

            // the Unsung hold: the Quietfold, three posts, a Tenter and a Knell, and a computer player that rebuilds
            var tf = foe.faction;
            Base(w, foe, UnsungHold, new Vector2(1, 1), true, 6);
            foreach (var c in UnsungPosts) w.SpawnBuilding(tf.Building(tf.supply), foe, c, true);
            w.SpawnBuilding(tf.Building(tf.barracks), foe, new Vector2Int(90, 84), true);
            w.SpawnBuilding(tf.Building(tf.turret), foe, new Vector2Int(87, 89), true);
            for (int i = 0; i < 6; i++) w.SpawnUnit(Role(tf, UnitRole.Light), foe, new Vector3(86 + (i % 3) * 1.4f, 0, 80 + (i / 3) * 1.4f));
            foe.ore = 300; foe.flux = 100;
            Expansion(w, new Vector2Int(53, 53), new Vector2(1, -1), 1000);
            w.aiSkipsSites.Add(new Vector2Int(53, 53));   // the middle is the players' to take, not the computers'
            gm.ai = CreateAI(gm, w, foe, me);
            if (ally != null) gm.moreAIs.Add(CreateAI(gm, w, ally, foe));
            CameraRig.I.distance = 30f;
            CameraRig.I.JumpTo(hq.Center + new Vector3(10, 0, 10));
            return null;
        }

        /// <summary>Crossed Wires: how many of the three posts still stand (a post the Unsung rebuild on the same spot counts again).</summary>
        public static int UnsungPostsStanding(World w, Player foe)
        {
            if (foe == null) return 0;
            int n = 0;
            foreach (var c in UnsungPosts)
            {
                var at = new Vector3(c.x + 1f, 0, c.y + 1f);
                if (w.buildings.Exists(b => b.alive && b.owner == foe && b.def.id == foe.faction.supply && Unit.Dist2D(b.Center, at) < 3f)) n++;
            }
            return n;
        }

        /// <summary>Crossed Wires: the Quietfold at the hold still stands.</summary>
        public static bool UnsungHoldStands(World w, Player foe) =>
            foe != null && w.buildings.Exists(b => b.alive && b.owner == foe && b.def.id == foe.faction.hq && Unit.Dist2D(b.Center, new Vector3(UnsungHold.x + 2f, 0, UnsungHold.y + 2f)) < 4f);

        static readonly RectInt[] CoreRockHalf = { new RectInt(30, 44, 6, 10), new RectInt(44, 26, 10, 6), new RectInt(8, 50, 10, 4), new RectInt(50, 8, 4, 10), new RectInt(36, 70, 6, 6) };

        /// <summary>The gate core map's rocks (First Light, Under Gate 3), mirrored through the centre.</summary>
        static void CoreRocks(World w)
        {
            foreach (var r in CoreRockHalf)
            {
                Rock(w, r);
                Rock(w, new RectInt(w.width - r.x - r.width, w.height - r.y - r.height, r.width, r.height));
            }
        }

        /// <summary>
        /// No skirmish AI here: the attackers' camp only guards the gate core and raids it once it starts charging.
        /// They never go for the colony, which is the mystery the chapter ends on.
        /// </summary>
        internal static GateProp BuildFirstLight(GameManager gm, World w, Player me, Player foe)
        {
            Ground(w, new Color(0.24f, 0.23f, 0.24f));
            CoreRocks(w);
            var f = me.faction;
            var hq = Base(w, me, new Vector2Int(14, 14), new Vector2(-1, -1), true, 6);
            w.SpawnBuilding(f.Building(f.supply), me, new Vector2Int(24, 12), true);
            w.SpawnBuilding(f.Building(f.barracks), me, new Vector2Int(12, 24), true).SetRally(new Vector3(30, 0, 30), null);
            for (int i = 0; i < 6; i++) w.SpawnUnit(Role(f, UnitRole.Light), me, new Vector3(27 + (i % 3) * 1.3f, 0, 27 + (i / 3) * 1.3f));
            for (int i = 0; i < 2; i++) w.SpawnUnit(Role(f, UnitRole.Raider), me, new Vector3(30 + i * 1.5f, 0, 25));
            me.ore = 400; me.flux = 100;
            Expansion(w, new Vector2Int(14, 58), new Vector2(-1, 0));

            // the attackers' camp in the far corner: it sends the raids but never attacks the colony
            var tf = foe.faction;
            Base(w, foe, new Vector2Int(w.width - 18, w.height - 18), new Vector2(1, 1), true, 6);
            w.SpawnBuilding(tf.Building(tf.barracks), foe, new Vector2Int(w.width - 28, w.height - 14), true);
            w.SpawnBuilding(tf.Building(tf.supply), foe, new Vector2Int(w.width - 14, w.height - 26), true);
            Expansion(w, new Vector2Int(w.width - 18, w.height - 62), new Vector2(1, 0));
            w.SpawnBuilding(tf.Building(tf.turret), foe, new Vector2Int(w.width - 24, w.height - 24), true);

            // guards on the core platform
            for (int i = 0; i < 5; i++) w.SpawnUnit(Role(tf, UnitRole.Light), foe, CoreCenter + new Vector3(Mathf.Cos(i * 1.256f) * 3f, 0, Mathf.Sin(i * 1.256f) * 3f));
            w.SpawnUnit(Role(tf, UnitRole.Raider), foe, CoreCenter + new Vector3(0, 0, 1.5f));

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

        /// <summary>
        /// Cold Salvage's Compact camp on the wrecks to the north-east. Everything in it counts as paid for, so the Drift
        /// strip salvage from it (scenario spawns are free and give nothing otherwise). No AI: it only defends itself.
        /// </summary>
        public static void SalvageCamp(World w, Player foe)
        {
            var tf = foe.faction;
            var built = new System.Collections.Generic.List<Entity>
            {
                w.SpawnBuilding(tf.Building(tf.hq), foe, new Vector2Int(76, 76), true),
                w.SpawnBuilding(tf.Building(tf.barracks), foe, new Vector2Int(70, 82), true),
                w.SpawnBuilding(tf.Building(tf.supply), foe, new Vector2Int(84, 70), true),
                w.SpawnBuilding(tf.Building(tf.turret), foe, new Vector2Int(70, 70), true),
            };
            for (int i = 0; i < 5; i++) built.Add(w.SpawnUnit(Role(tf, UnitRole.Light), foe, new Vector3(68 + (i % 3) * 1.4f, 0, 66 + (i / 3) * 1.4f)));
            for (int i = 0; i < 3; i++) built.Add(w.SpawnUnit(tf.WorkerDef, foe, new Vector3(80 + i * 1.2f, 0, 74)));
            foreach (var e in built) e.paid = true;
        }

        /// <summary>
        /// Chapter 2 shell (the Drift): Hold the Line's ground, the Long Tally in the south-west and a Compact salvage camp
        /// on the wrecks to the north-east. No AI and no raids: the camp only defends itself.
        /// </summary>
        internal static GateProp BuildColdSalvage(GameManager gm, World w, Player me, Player foe)
        {
            Ground(w, new Color(0.22f, 0.24f, 0.27f));
            foreach (var r in HoldRocks) Rock(w, r);
            var f = me.faction;
            var hq = Base(w, me, new Vector2Int(12, 12), new Vector2(-1, -1), true, 4);
            w.SpawnBuilding(f.Building(f.supply), me, new Vector2Int(22, 10), true);
            w.SpawnBuilding(f.Building(f.barracks), me, new Vector2Int(11, 22), true).SetRally(new Vector3(24, 0, 26), null);
            for (int i = 0; i < 4; i++) w.SpawnUnit(Role(f, UnitRole.Light), me, new Vector3(23 + (i % 2) * 1.3f, 0, 24 + (i / 2) * 1.3f));
            for (int i = 0; i < 3; i++) w.SpawnUnit(Role(f, UnitRole.Raider), me, new Vector3(26 + i * 1.3f, 0, 22));
            me.ore = 350; me.flux = 50;
            // the wreck field by the mooring marker: ore for whoever holds it
            Expansion(w, new Vector2Int(38, 42), new Vector2(1, 1), 700);
            // Pike, already out on the wrecks: a Diver there means the mooring ground has been seen (Moor needs explored ground)
            w.SpawnUnit(f.WorkerDef, me, WreckMoorSite + new Vector3(-3.5f, 0, -3.5f));

            SalvageCamp(w, foe);
            CameraRig.I.distance = 30f;
            CameraRig.I.JumpTo(hq.Center + new Vector3(8, 0, 10));
            return GateProp.Create(BeltGate, 0f, 4.5f, "Gate 12");
        }

        /// <summary>
        /// Chapter 3 shell (the Seamkin): First Light's map from the other side. The Seamkin start in the south-west;
        /// a Compact crew guards the gate core, and their camp in the far corner sends soldiers once the song starts.
        /// </summary>
        internal static GateProp BuildUnderGate3(GameManager gm, World w, Player me, Player foe)
        {
            Ground(w, new Color(0.2f, 0.19f, 0.25f));
            CoreRocks(w);
            var f = me.faction;
            Base(w, me, new Vector2Int(14, 14), new Vector2(-1, -1), true, 6);
            w.SpawnBuilding(f.Building(f.supply), me, new Vector2Int(24, 12), true);
            w.SpawnBuilding(f.Building(f.barracks), me, new Vector2Int(12, 24), true).SetRally(new Vector3(30, 0, 30), null);
            for (int i = 0; i < 6; i++) w.SpawnUnit(Role(f, UnitRole.Light), me, new Vector3(27 + (i % 3) * 1.3f, 0, 27 + (i / 3) * 1.3f));
            for (int i = 0; i < 2; i++) w.SpawnUnit(Role(f, UnitRole.Raider), me, new Vector3(30 + i * 1.5f, 0, 25));
            me.ore = 400; me.flux = 100;
            Expansion(w, new Vector2Int(14, 58), new Vector2(-1, 0));

            var tf = foe.faction;
            Base(w, foe, new Vector2Int(w.width - 18, w.height - 18), new Vector2(1, 1), true, 6);
            w.SpawnBuilding(tf.Building(tf.barracks), foe, new Vector2Int(w.width - 28, w.height - 14), true);
            w.SpawnBuilding(tf.Building(tf.supply), foe, new Vector2Int(w.width - 14, w.height - 26), true);
            w.SpawnBuilding(tf.Building(tf.turret), foe, new Vector2Int(w.width - 24, w.height - 24), true);
            Expansion(w, new Vector2Int(w.width - 18, w.height - 62), new Vector2(1, 0));
            // the gate crew's guards on the core platform
            for (int i = 0; i < 4; i++) w.SpawnUnit(Role(tf, UnitRole.Light), foe, CoreCenter + new Vector3(Mathf.Cos(i * 1.57f) * 3f, 0, Mathf.Sin(i * 1.57f) * 3f));

            // the Compact answers once the song starts (the mission director sets the first one)
            gm.waves = new WaveDirector(w, foe, me, gm.difficulty)
            {
                totalWaves = 3, nextWaveAt = 1e9f, interval = 24f, sizeScale = 0.7f, finalHeavy = true,
                spawns = new[] { new Vector3(100, 0, 72), new Vector3(72, 0, 100) },
                gateNames = new[] { "east", "north" },
                targetOverride = CoreCenter,
            };
            CameraRig.I.distance = 30f;
            CameraRig.I.JumpTo(new Vector3(24, 0, 26));
            return GateProp.Create(CoreCenter, MissionDirector.GateGlow(true, 0f), CoreRadius, "Gate 3");
        }
    }

    /// <summary>A gate: a ring of dark segments standing on a platform, with a lattice glow that brightens as it charges. Purely visual.</summary>
    public class GateProp : MonoBehaviour
    {
        Material glow, ring;
        Renderer zone;
        float charge = -1f;

        public static GateProp Create(Vector3 center, float charge, float platformRadius = 4.5f, string name = "Gate 7")
        {
            var go = new GameObject(name);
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

        void OnDestroy()
        {
            RuntimeObjects.Destroy(glow);
            RuntimeObjects.Destroy(ring);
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

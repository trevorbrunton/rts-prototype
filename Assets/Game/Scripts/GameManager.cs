using UnityEngine;

namespace RTS
{
    public enum GameState { Menu, Playing, Paused, Ended }
    public enum ScenarioId { Skirmish, Holdout, Campaign }
    public enum Difficulty { Easy, Normal, Hard }

    /// <summary>
    /// Entry point. Creates itself when any scene starts, so the game needs no scene setup:
    /// open the project, press Play.
    /// </summary>
    public partial class GameManager : MonoBehaviour
    {
        public static GameManager I;

        public GameState state = GameState.Menu;
        public ScenarioId scenario = ScenarioId.Skirmish;
        public int factionIndex;
        /// <summary>The computer opponent's faction in a skirmish or holdout (any of the three, the same as the player's too).</summary>
        public int enemyFactionIndex = 1;
        public Difficulty difficulty = Difficulty.Normal;
        public bool touchMode;
        public bool fogEnabled = true;
        /// <summary>Squad: the phone army cap (ArmyRules). Defaults to Squad on phones, Full elsewhere; a menu choice.</summary>
        public ArmySize armySize;
        /// <summary>Tactical pause and slow motion (orders still work). Reset at the start of every match.</summary>
        public readonly GameSpeed speed = new GameSpeed();

        public bool won;
        public string endTitle = "", endDetail = "";
        public string objective = "";
        [System.NonSerialized] public AIController ai;
        /// <summary>
        /// Computer players beyond the main opponent: an ally or a third side in a chapter 4 mission. Ticked after ai.
        /// Only the scenario's setup adds to it: a load rebuilds the scenario, then recreates these, so one added mid-match would be lost.
        /// </summary>
        public readonly System.Collections.Generic.List<AIController> moreAIs = new System.Collections.Generic.List<AIController>();
        /// <summary>An AI playing the local slot (self-play tests only). Ticked here with the other so the order is fixed.</summary>
        [System.NonSerialized] public AIController localAI;
        /// <summary>The Seam Surge node (SeamSurgeRules, objective.seamSurge): skirmish only, null when the rule is off.</summary>
        [System.NonSerialized] public SeamSurge surge;
        [System.NonSerialized] public WaveDirector waves;
        /// <summary>First-time tips for the player's match (teaching in the game).</summary>
        [System.NonSerialized] public TipWatcher tips;
        /// <summary>Opening milestones and the decisive-moment offer for the player's match (Civ report, B and G).</summary>
        [System.NonSerialized] public MatchPacing pacing;
        /// <summary>Puts the player's idle workers back to work (on unless turned off for a test).</summary>
        [System.NonSerialized] public WorkerAutomation workers;
        public bool autoWorkers = true;
        /// <summary>Squad games in skirmish or holdout: each side's commander (null otherwise).</summary>
        [System.NonSerialized] public CommanderDirector commanders;
        [System.NonSerialized] public Player enemy;
        float checkTimer;

        // campaign and saving
        public int missionIndex;
        [System.NonSerialized] public MissionDirector mission;
        /// <summary>The last checkpoint of the running mission or holdout, kept in memory (null: none yet).</summary>
        public SaveGame checkpoint;
        public string checkpointLabel = "";
        /// <summary>The step alone ("wave 4", or an objective), for buttons.</summary>
        public string checkpointStep = "";
        CheckpointClock checkpointClock;
        bool resumingCheckpoint;
        public bool HasCheckpoint => checkpoint != null && (scenario == ScenarioId.Campaign || scenario == ScenarioId.Holdout);
        /// <summary>The weekly mutation being played (a holdout with two mutators), or null.</summary>
        [System.NonSerialized] public MutationDef mutation;
        /// <summary>The medal drill being played (a skirmish map with the opponent off), or null.</summary>
        [System.NonSerialized] public DrillDef drill;
        float drillStart;
        /// <summary>Seconds on the drill's clock.</summary>
        /// <summary>Automated checks only: put the drill's clock at this many seconds.</summary>
        public void ForceDrillClock(float seconds) { if (World.I != null) drillStart = World.I.elapsed - seconds; }

        public float DrillTime => World.I != null ? World.I.elapsed - drillStart : 0f;
        /// <summary>The opening doctrine card the player picked for this match (Doctrine.None until picked, or when skipped).</summary>
        public Doctrine doctrine;
        /// <summary>Waiting for the player to pick a doctrine: the match is held until then.</summary>
        public bool doctrinePending;
        /// <summary>Offer the doctrine pick (automated runs turn it off).</summary>
        public bool askDoctrine = true;
        public string mutationWeek = "";
        CampaignProgress progress;
        /// <summary>Campaign progress, loaded from disk the first time it's needed.</summary>
        public CampaignProgress Progress
        {
            get
            {
                if (progress != null) return progress;
                progress = SaveStore.LoadProgress(out var error);
                if (error != null) Debug.LogWarning("RTS: campaign progress was reset: " + error);
                return progress;
            }
        }
        /// <summary>Forget the cached progress (after the save folder changes, in automated checks).</summary>
        public void ReloadProgress() { progress = null; ship = null; }

        ShipLog ship;
        /// <summary>The home ship's log (Stardew report), loaded the first time it's needed.</summary>
        public ShipLog Ship
        {
            get
            {
                if (ship != null) return ship;
                ship = SaveStore.LoadShip(out var error);
                if (error != null) Debug.LogWarning("RTS: the ship log was reset: " + error);
                return ship;
            }
        }

        /// <summary>What the last mission brought home, for the ship screen (null until a mission ends).</summary>
        [System.NonSerialized] public Tally? lastTally;
        bool lossTallied, wonBefore;

        /// <summary>
        /// The ship's perks for a campaign mission (ShipRules.PerksFor). A new mission gets them all; a loaded one already
        /// has the starting ones in its save, so only the lasting rate (gathering) is put back.
        /// </summary>
        void ApplyShipPerks(World world, bool fresh)
        {
            var me = world.local;
            if (me == null || !me.isHuman) return;
            if (!fresh) return;   // a loaded mission brings back the perks it started with (MatchSnapshot)
            var k = ShipRules.PerksFor(Ship, Progress);
            shipPerks = k;
            me.gatherMultiplier *= k.gather;
            me.ore = Mathf.Round(me.ore * k.oreShare); me.flux = Mathf.Round(me.flux * ShipRules.StartingFlux(k, Crew.PerksFor(Ship)));   // stacked, still 10% at most
            foreach (var u in world.units)
                if (u.owner == me) { u.maxHp *= k.health; u.hp *= k.health; u.vision *= k.sight; u.shipBoosted = true; }
            var hq = world.MainBase(me);
            if (hq == null || k.extraSoldiers <= 0) return;
            var f = me.faction;
            var light = f.Building(f.barracks).trains.Count > 0 ? f.Unit(f.Building(f.barracks).trains[0]) : null;
            for (int i = 0; light != null && i < k.extraSoldiers; i++)
            {
                var u = world.SpawnUnit(light, me, world.FreeSpotNear(hq, hq.Center + new Vector3(0, 0, -hq.def.size)));
                u.maxHp *= k.health; u.hp *= k.health; u.vision *= k.sight; u.shipBoosted = true;
            }
        }

        /// <summary>The ship perks this campaign mission started with (saved with it, so a load keeps them as they were).</summary>
        [System.NonSerialized] public ShipRules.Perks shipPerks = new ShipRules.Perks { health = 1f, gather = 1f, sight = 1f, oreShare = 1f, fluxShare = 1f };

        /// <summary>Mbeki's structure perk for this campaign mission (1: none), saved with it.</summary>
        public float crewStructure = 1f;

        public bool SaveShip()
        {
            if (SaveStore.SaveShip(Ship, out var error)) return true;
            Debug.LogWarning("RTS: the ship log could not be saved: " + error);
            return false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (I != null) return;
            var go = new GameObject("RTS Game");
            DontDestroyOnLoad(go);
            go.AddComponent<GameManager>();
        }

        void Awake()
        {
            I = this;
            touchMode = Application.isMobilePlatform;
            armySize = ArmyRules.DefaultFor(Application.isMobilePlatform);
            QualityTier.Apply();
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            gameObject.AddComponent<CameraRig>();
            gameObject.AddComponent<InputController>();
            gameObject.AddComponent<Audio>();
            gameObject.AddComponent<HUD>();
#if DEBUG
            if (Debug.isDebugBuild)
            {
                gameObject.AddComponent<DevHooks>();
                gameObject.AddComponent<AIOverlay>();
            }
#endif
            gameObject.AddComponent<PerfMonitor>();
            EnsureLight();
        }

        void Start()
        {
            Audio.Music("Menu");
            // the playtest log's session_start waits for the first frame, after every Start (DevHooks turns the log off for test runs)
            Application.quitting += () =>
            {
                if ((state == GameState.Playing || state == GameState.Paused) && World.I != null) PlaytestLog.Write("match_quit", MatchFields());
                PlaytestLog.Write("session_end");
            };
        }

        bool sessionLogged;

        /// <summary>What the playtest log records about the running match.</summary>
        (string, string)[] MatchFields() => new[]
        {
            ("scenario", scenario.ToString()), ("mission", mission != null ? mission.def.id : ""), ("drill", drill != null ? drill.id : ""), ("index", mission != null ? mission.index.ToString() : ""),
            ("difficulty", difficulty.ToString()), ("army", armySize.ToString()), ("faction", PlayerFaction != null ? PlayerFaction.id : ""),
            ("seconds", World.I != null ? Mathf.RoundToInt(World.I.elapsed).ToString() : "0"),
            ("objective", mission != null && mission.tracker.Current != null ? mission.tracker.Current.id : ""),
        };

        static void EnsureLight()
        {
            var sun = RenderSettings.sun;
            if (sun == null)
                foreach (var candidate in FindObjectsByType<Light>())
                    if (candidate.type == LightType.Directional && candidate.cullingMask == -1) { sun = candidate; break; }
            if (sun == null)
            {
                var go = new GameObject("Frontier sun");
                DontDestroyOnLoad(go);
                sun = go.AddComponent<Light>();
                sun.type = LightType.Directional;
            }
            RenderSettings.sun = sun;
            sun.transform.rotation = Quaternion.Euler(38f, -52f, 0f);
            sun.color = new Color(1f, 0.90f, 0.76f);
            sun.intensity = 1.12f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.82f;
            sun.shadowBias = 0.035f;
            sun.shadowNormalBias = 0.20f;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.48f, 0.57f, 0.68f);
            RenderSettings.ambientEquatorColor = new Color(0.31f, 0.37f, 0.43f);
            RenderSettings.ambientGroundColor = new Color(0.21f, 0.20f, 0.20f);
        }

        /// <summary>Whether the player chose an opponent in the menu; until then picking a faction picks its usual opponent.</summary>
        bool opponentPicked;

        /// <summary>The menu's faction button: also sets the usual opponent (no accidental mirror) unless one was picked.</summary>
        public void PickFaction(int k)
        {
            factionIndex = SelfPlaySetup.ClampFaction(k);
            if (!opponentPicked) enemyFactionIndex = SelfPlaySetup.DefaultOpponent(factionIndex);
        }

        /// <summary>The menu's opponent button. The choice then stays when the player changes faction.</summary>
        public void PickOpponent(int k)
        {
            enemyFactionIndex = SelfPlaySetup.ClampFaction(k);
            opponentPicked = true;
        }

        public FactionDef PlayerFaction => Factions.All[SelfPlaySetup.ClampFaction(factionIndex)];
        public FactionDef EnemyFaction => Factions.All[SelfPlaySetup.ClampFaction(enemyFactionIndex)];

        public void StartGame() { mutation = null; drill = null; EndGauntletContext(); BeginMatch(null); OfferDoctrine(); }

        /// <summary>Starts a medal drill: the skirmish map, the opponent switched off, the drill's own setup and clock.</summary>
        public void StartDrill(DrillDef d)
        {
            RememberMenuChoice();
            scenario = ScenarioId.Skirmish;
            mutation = null; drill = d; EndGauntletContext();
            armySize = ArmySize.Full; fogEnabled = true;   // medal times compare like for like (the menu's choice comes back on quit)
            BeginMatch(null);
            SetupDrill(World.I);
        }

        void SetupDrill(World w)
        {
            ai = null;   // nobody plays the other side; the drill decides what stands there
            // cleared quietly: no explosions, no losses counted
            foreach (var u in w.units.ToArray()) if (u.owner == enemy) { w.Remove(u); Destroy(u.gameObject); }
            foreach (var b in w.buildings.ToArray())
                if (b.owner == enemy) { if (!b.Adrift) w.grid.SetRect(b.cell.x, b.cell.y, b.def.size, b.def.size, 0); w.Remove(b); Destroy(b.gameObject); }
            objective = drill.goal;
            drillStart = w.elapsed;
            if (drill.kind != DrillGoal.ClearCamp) { HUD.Message(drill.name + ": " + drill.goal); return; }
            // the camp: a barracks, two turrets and six soldiers mid-map; the player's squad by their base
            var ef = enemy.faction; var mf = w.local.faction;
            var mid = new Vector2Int(w.width / 2 - 2, w.height / 2 - 2);
            w.SpawnBuilding(ef.Building(ef.barracks), enemy, w.grid.NearestFree(mid, 12), true);
            w.SpawnBuilding(ef.Building(ef.turret), enemy, w.grid.NearestFree(mid + new Vector2Int(-5, -4), 12), true);
            w.SpawnBuilding(ef.Building(ef.turret), enemy, w.grid.NearestFree(mid + new Vector2Int(5, -4), 12), true);
            var light = ef.Unit(ef.Building(ef.barracks).trains[0]);
            for (int i = 0; i < 6; i++) w.SpawnUnit(light, enemy, MapGrid.CellCenter(w.grid.NearestFree(mid + new Vector2Int(-2 + i, 4), 12)));
            var hq = w.MainBase(w.local);
            var squad = new System.Collections.Generic.List<UnitDef>();
            foreach (var u in mf.units.Values) if (!u.IsWorker && u.CanFight) { int n = u.role == UnitRole.Light ? 6 : 2; for (int i = 0; i < n; i++) squad.Add(u); }
            foreach (var d in squad) w.SpawnUnit(d, w.local, w.FreeSpotNear(hq, MapGrid.CellCenter(mid)));
            HUD.Message(drill.name + ": " + drill.goal);
        }

        /// <summary>A drill's goal and clock (checked a few times a second).</summary>
        void TickDrill()
        {
            var w = World.I;
            float t = w.elapsed - drillStart;
            bool done = false;
            if (drill.kind == DrillGoal.ClearCamp) done = !w.HasAnyBuilding(enemy);
            else
            {
                int n = 0;
                foreach (var u in w.units) if (u != null && u.alive && u.owner == w.local && (drill.kind == DrillGoal.Workers ? u.IsWorker : !u.IsWorker && !u.def.isCommander)) n++;
                done = n >= drill.target;
            }
            if (done)
            {
                var medal = Drills.MedalFor(drill, t);
                string fid = w.local.faction.id;
                bool best = Drills.Record(Drills.Store, drill, medal, fid);
                var had = Drills.Best(Drills.Store, drill, fid);
                End(medal != Medal.None, drill.name + " in " + Mathf.FloorToInt(t / 60f) + ":" + Mathf.FloorToInt(t % 60f).ToString("00") + ": " + Drills.Name(medal) +
                                         (best ? ", your best" : had == Medal.None ? ", no best yet" : ", your best is " + Drills.Name(had)));
            }
            else if (t >= drill.bronze + 1f) End(false, drill.name + ": out of time. Bronze is " + Mathf.FloorToInt(drill.bronze / 60f) + ":" + Mathf.FloorToInt(drill.bronze % 60f).ToString("00") + ".");
            else if (!w.HasAnyBuilding(w.local)) End(false, "All your structures were destroyed.");
        }

        /// <summary>A new match (not a load, not the gathering tutorial, not self-play) opens on the doctrine pick.</summary>
        void OfferDoctrine()
        {
            if (!askDoctrine || World.I == null || World.I.local == null || !World.I.local.isHuman) return;
            if (scenario == ScenarioId.Campaign && missionIndex == 0) return;   // Landfall teaches the basics first
            doctrinePending = true;
            Time.timeScale = 0f;
        }

        /// <summary>The player's pick (Doctrine.None to skip): applies it and lets the match run.</summary>
        public void PickDoctrine(Doctrine d)
        {
            if (!doctrinePending || World.I == null) return;
            doctrinePending = false;
            doctrine = d;
            ApplyDoctrine(World.I);
            Time.timeScale = speed.Scale;
            if (d != Doctrine.None) HUD.Message("Doctrine: " + Doctrines.Name(d));
            PlaytestLog.Write("doctrine", ("doctrine", d.ToString()));
        }

        void ApplyDoctrine(World world)
        {
            if (doctrine == Doctrine.None || world.local == null) return;
            var me = world.local;
            me.gatherMultiplier *= Doctrines.GatherScale(doctrine);
            float sight = Doctrines.VisionScale(doctrine), hp = Doctrines.StructureHealthScale(doctrine);
            System.Action<Unit> unit = u => { if (u.owner == me) u.vision *= sight; };
            System.Action<Building> building = b => { if (b.owner == me) { float f = b.hp / b.maxHp; b.maxHp *= hp; b.hp = b.maxHp * f; } };
            foreach (var u in world.units) unit(u);
            foreach (var b in world.buildings) building(b);
            world.unitSpawned += unit;
            world.buildingSpawned += building;
        }

        /// <summary>Starts this week's mutation: the holdout with its two mutators and factions, at Normal.</summary>
        public void StartWeeklyMutation() => StartMutation(WeeklyMutations.ForDate(System.DateTime.UtcNow), WeeklyMutations.WeekId(System.DateTime.UtcNow));   // UTC: the same week everywhere

        public void StartMutation(MutationDef def, string week)
        {
            RememberMenuChoice();
            scenario = ScenarioId.Holdout;
            factionIndex = def.playerFaction; enemyFactionIndex = def.raiderFaction;
            difficulty = Difficulty.Normal;
            mutation = def; mutationWeek = week; drill = null; EndGauntletContext();
            BeginMatch(null);
            OfferDoctrine();
        }

        void ApplyMutation(World world)
        {
            if (mutation == null || scenario != ScenarioId.Holdout || waves == null) { mutation = null; return; }
            var m = mutation.mutators;
            waves.totalWaves = mutation.waves;
            waves.sizeScale *= Mutators.WaveSizeScale(m);
            waves.interval *= Mutators.WaveIntervalScale(m);
            world.local.gatherMultiplier *= Mutators.GatherScale(m);
            float hp = Mutators.HealthScale(m), sight = Mutators.VisionScale(m);
            System.Action<Unit> scale = u => { u.maxHp *= hp; u.hp = Mathf.Min(u.hp * hp, u.maxHp); u.vision *= sight; };
            foreach (var u in world.units) scale(u);
            world.unitSpawned += scale;
        }

        // what the main menu had selected before a campaign mission or a loaded game took over; QuitToMenu puts it back
        (ScenarioId scenario, int faction, int enemyFaction, Difficulty difficulty, bool fog, ArmySize army)? menuChoice;

        void RememberMenuChoice() { if (menuChoice == null) menuChoice = (scenario, factionIndex, enemyFactionIndex, difficulty, fogEnabled, armySize); }

        void RestoreMenuChoice()
        {
            if (menuChoice == null) return;
            (scenario, factionIndex, enemyFactionIndex, difficulty, fogEnabled, armySize) = menuChoice.Value;
            menuChoice = null;
        }

        /// <summary>Plays the current campaign mission again from the start (or restarts the scenario).</summary>
        public void RetryMission()
        {
            if (mission != null) StartMission(mission.index);
            else StartGame();
        }

        /// <summary>Starts a campaign mission (0-based); the menu's own choices come back on QuitToMenu. A mission that isn't unlocked on disk is refused (false), so a lost
        /// progress write can never lead to playing and saving a mission the saved progress doesn't allow.</summary>
        public bool StartMission(int index)
        {
            if (index >= 0 && index < CampaignDefs.Missions.Count && !CampaignDefs.IsReleased(index))
            {
                Debug.LogWarning("RTS: mission " + (index + 1) + " is in a drop that isn't out yet; not starting it.");
                return false;
            }
            if (!Progress.IsUnlocked(index))
            {
                Debug.LogWarning("RTS: mission " + (index + 1) + " isn't unlocked; not starting it.");
                return false;
            }
            if (index >= 0 && index < CampaignDefs.Missions.Count && !Entitlements.CanPlay(CampaignDefs.Missions[index]))
            {
                Debug.LogWarning("RTS: mission " + (index + 1) + " is in the full game; not starting it in the trial.");
                return false;
            }
            RememberMenuChoice();
            scenario = ScenarioId.Campaign;
            mutation = null; drill = null; EndGauntletContext();
            missionIndex = Mathf.Clamp(index, 0, CampaignDefs.Missions.Count - 1);
            lossTallied = false;   // a new attempt
            wonBefore = Progress.IsCompleted(missionIndex);
            BeginMatch(null);
            OfferDoctrine();
            return true;
        }

        /// <summary>Builds the current scenario; with a save, then replaces its contents with the saved match. Returns a warning or null.</summary>
        string BeginMatch(SaveGame restore)
        {
            speed.Reset();
            heldActions.Clear();
            Time.timeScale = 1f;
            ClearWorld();
            pendingPowers.Clear(); fieldEarnTimer = 1f;   // a new match earns its first Resonance a second in
            ai = null; moreAIs.Clear(); localAI = null; surge = null; waves = null; enemy = null; mission = null; tips = null; pacing = null; workers = null; commanders = null; won = false;
            int size = Scenarios.MapSize(scenario, missionIndex);
            var world = World.Create(size, size);
            if (scenario == ScenarioId.Skirmish) Scenarios.BuildSkirmish(this, world);
            else if (scenario == ScenarioId.Holdout) Scenarios.BuildHoldout(this, world);
            else Scenarios.BuildMission(this, world, missionIndex, restore);
            foreach (var p in world.players) p.armyCap = ArmyRules.CapFor(armySize);
            ApplyMutation(world);
            // the comeback node: an opt-in skirmish rule (off by default). Plain skirmishes only: medal drills compare times
            // like for like, and Gauntlet fights have their own rules. A new match copies today's rule; a loaded one plays
            // the rule it was saved with (or none), whatever today's tuning says.
            if (scenario == ScenarioId.Skirmish && drill == null && !InGauntletFight && world.local != null && enemy != null)
            {
                if (restore == null && SeamSurgeRules.Current.seamSurge)
                    surge = new SeamSurge(world, world.local, enemy, SeamSurgeRules.Current.Clone());
                else if (restore != null && restore.surge != null && restore.surge.present)
                {
                    // a position off the map or on blocked ground (a damaged file) falls back to the usual spot
                    var at = new Vector3(restore.surge.x, 0f, restore.surge.z);
                    bool usable = at.x >= 0f && at.z >= 0f && at.x < world.width && at.z < world.height && !world.grid.IsBlockedWorld(at);
                    surge = new SeamSurge(world, world.local, enemy, restore.surge.Rules(), usable ? at : (Vector3?)null);
                    restore.surge.ApplyTo(surge.node);
                    surge.Refresh();
                }
            }
            shipPerks = restore != null && restore.shipGather > 0f
                ? new ShipRules.Perks { health = restore.shipHealth, gather = restore.shipGather, sight = restore.shipSight, oreShare = 1f, fluxShare = 1f }
                : new ShipRules.Perks { health = 1f, gather = 1f, sight = 1f, oreShare = 1f, fluxShare = 1f };
            if (restore != null && World.I != null && World.I.local != null && World.I.local.isHuman) World.I.local.gatherMultiplier *= shipPerks.gather;
            if (scenario == ScenarioId.Campaign) ApplyShipPerks(world, fresh: restore == null);
            // Mbeki's bond: the player's structures are a little tougher in campaign missions, as the mission started with it
            crewStructure = scenario != ScenarioId.Campaign ? 1f : restore != null ? (restore.crewStructure > 0f ? restore.crewStructure : 1f) : Crew.PerksFor(Ship).structureHealth;
            if (crewStructure != 1f && world.local != null && world.local.isHuman)
            {
                var me = world.local; float f = crewStructure;
                System.Action<Building> tough = b => { if (b.owner == me) { float share = b.hp / b.maxHp; b.maxHp *= f; b.hp = b.maxHp * share; } };
                foreach (var b in world.buildings) tough(b);
                world.buildingSpawned += tough;
            }
            doctrinePending = false;
            if (restore != null) { doctrine = Doctrines.Parse(restore.doctrine); ApplyDoctrine(world); }   // before the saved units and structures come back
            else doctrine = Doctrine.None;
            Scenarios.Decorate(world);
            Scenarios.BatchScenery();
            var owners = new System.Collections.Generic.List<(FactionDef, Color)>();
            foreach (var p in world.players) owners.Add((p.faction, p.color));
            UI.Portraits.Prewarm(owners);
            world.fog = new FogOfWar(world) { enabled = fogEnabled };
            if (restore == null) world.RefreshVisionNow();
            string warning = restore != null ? MatchSnapshot.Restore(this, world, restore) : null;
            // automation everywhere except Landfall, the mission that teaches gathering by hand
            if (autoWorkers && !(scenario == ScenarioId.Campaign && missionIndex == 0)) workers = new WorkerAutomation(world);
            // checkpoints: a fresh match or an ordinary load starts with none; resuming one keeps it and counts on from its step
            bool resumed = resumingCheckpoint;
            if (!resumingCheckpoint) { checkpoint = null; checkpointLabel = checkpointStep = ""; }
            checkpointClock = new CheckpointClock(resumingCheckpoint ? CheckpointStep() : -1);
            resumingCheckpoint = false;
            if (CommanderRules.HasCommanders(armySize, scenario))
            {
                commanders = new CommanderDirector(world);
                commanders.Setup(spawnMissing: restore == null, restore);   // a save brings its own (or a respawn wait if it had fallen)
                if (restore == null)
                {
                    foreach (var u in world.units) if (u.owner == world.local && !u.IsWorker && !u.def.isCommander) u.followsCommander = true;
                    // the scenario's own army rallies (the holdout's barracks) give way to the squad, so new soldiers join it
                    foreach (var b in world.buildings) if (b.owner == world.local && !b.def.dropOff && b.hasRally) b.hasRally = false;
                }
            }
            state = GameState.Playing;
            checkTimer = 2f;
            tips = new TipWatcher(world);
            pacing = new MatchPacing(this, world, restore != null);
            PlaytestLog.Write("match_start", MatchFields());
            HUD.ClearMessages();
            HUD.Message(resumed ? checkpointLabel : restore != null ? "Saved game loaded" : objective);
            if (mission != null && mission.tracker.Current != null) HUD.Message("Objective: " + mission.tracker.Current.text);
            if (warning != null) HUD.Message(warning);
            Audio.Music("Game");
            return warning;
        }

        /// <summary>
        /// A player order to these units while time is held: they drop out of any held ability, as a later order
        /// replaces an earlier one in running time (Stop cancels a held ability). An ability left with no caster is dropped.
        /// </summary>
        public void CancelHeldFor(System.Collections.Generic.IEnumerable<Unit> units)
        {
            if (heldActions.Count == 0) return;
            foreach (var u in units)
                foreach (var h in heldActions) h.casters?.Remove(u);
            heldActions.RemoveAll(h => h.casters != null && h.casters.Count == 0);
        }

        /// <summary>The step a checkpoint marks: primary objectives done in a mission, the wave in the holdout, else 0.</summary>
        int CheckpointStep() =>
            mission != null ? mission.tracker.PrimaryDoneCount : scenario == ScenarioId.Holdout && waves != null ? waves.wave : 0;

        void MarkCheckpoint()
        {
            if (World.I == null || scenario == ScenarioId.Skirmish) return;
            // never over a match that is already lost (the defeat check runs once a second): keep the last good one
            if (mission != null ? !World.I.HasAnyBuilding(World.I.local) : World.I.MainBase(World.I.local) == null) return;
            checkpoint = MatchSnapshot.Capture(this, World.I);
            checkpointStep = mission != null ? (mission.tracker.Current != null ? mission.tracker.Current.text : "the last step") : "wave " + waves.wave;
            checkpointLabel = mission != null ? CheckpointClock.MissionLabel(checkpointStep) : CheckpointClock.HoldoutLabel(waves.wave);
            HUD.Message(checkpointLabel);
        }

        /// <summary>Plays the match again from its last checkpoint (the defeat screens' button).</summary>
        public bool RetryFromCheckpoint()
        {
            if (!HasCheckpoint) return false;
            resumingCheckpoint = true;
            bool ok = LoadGame(checkpoint, out var message);
            resumingCheckpoint = false;
            if (!ok) { checkpoint = null; checkpointLabel = checkpointStep = ""; HUD.Message(message); }   // don't offer a checkpoint that can't load
            return ok;
        }

        /// <summary>Saves the running match to the save slot.</summary>
        public bool SaveCurrentGame(out string message)
        {
            if (World.I == null || (state != GameState.Playing && state != GameState.Paused)) { message = "Nothing to save."; return false; }
            if (drill != null) { message = "Drills aren't saved: they're only a few minutes."; return false; }
            if (gauntletLane >= 0) { message = "Gauntlet fights aren't saved: the run is saved between fights."; return false; }
            if (doctrinePending) { message = "Pick a doctrine first."; return false; }
            if (heldActions.Count > 0) { message = "Resume time first: " + heldActions.Count + " held " + (heldActions.Count == 1 ? "ability is" : "abilities are") + " waiting."; return false; }
            var save = MatchSnapshot.Capture(this, World.I);
            if (SaveStore.WriteSave(save, out var error)) { message = "Game saved."; return true; }
            message = "Could not save: " + error;
            Debug.LogWarning("RTS: " + message);
            return false;
        }

        /// <summary>Loads the save slot. An incompatible or broken save is reported, not loaded.</summary>
        public bool ContinueSavedGame(out string message)
        {
            if (!SaveStore.TryReadSave(out var save, out message)) { Debug.LogWarning("RTS: saved game ignored: " + message); return false; }
            return LoadGame(save, out message);
        }

        public bool LoadGame(SaveGame save, out string message)
        {
            System.Enum.TryParse(save.scenario, out ScenarioId sc);
            drill = null;   // drills are never saved
            int mi = sc == ScenarioId.Campaign ? CampaignDefs.IndexOf(save.missionId) : 0;
            if (sc == ScenarioId.Campaign && !Progress.IsUnlocked(mi))
            {
                message = "That saved mission isn't unlocked in your campaign progress.";
                return false;
            }
            if (sc == ScenarioId.Campaign && !CampaignDefs.IsReleased(mi))
            {
                message = "That saved mission is in a monthly drop that isn't out yet.";
                return false;
            }
            if (sc == ScenarioId.Campaign && mi >= 0 && !Entitlements.CanPlay(CampaignDefs.Missions[mi]))
            {
                message = Entitlements.LockedReason(CampaignDefs.Missions[mi]);
                return false;
            }
            EndGauntletContext();   // Gauntlet fights are never saved; loading over one loses it
            RememberMenuChoice();
            var prev = (scenario, missionIndex, factionIndex, enemyFactionIndex, difficulty, fogEnabled, armySize);
            scenario = sc; missionIndex = mi; factionIndex = save.factionIndex; enemyFactionIndex = save.enemyFactionIndex;
            difficulty = (Difficulty)Mathf.Clamp(save.difficulty, 0, System.Enum.GetValues(typeof(Difficulty)).Length - 1);
            fogEnabled = save.fog;
            armySize = save.armySize == (int)ArmySize.Squad ? ArmySize.Squad : ArmySize.Full;
            if (!resumingCheckpoint && sc == ScenarioId.Campaign) { lossTallied = false; wonBefore = Progress.IsCompleted(mi); }   // a loaded mission is a new attempt; a checkpoint retry is not
            mutation = sc == ScenarioId.Holdout ? WeeklyMutations.ById(save.mutation) : null;
            mutationWeek = save.mutationWeek ?? "";
            try
            {
                message = BeginMatch(save) ?? "Saved game loaded.";
                if (!string.IsNullOrEmpty(save.gameVersion) && save.gameVersion != Application.version)
                {
                    message += " (saved by build " + save.gameVersion + ")";
                    Debug.Log("RTS: loaded a save from build " + save.gameVersion + " into build " + Application.version);
                }
                return true;
            }
            catch (System.Exception e)
            {
                Debug.LogError("RTS: saved game could not be restored: " + e);
                (scenario, missionIndex, factionIndex, enemyFactionIndex, difficulty, fogEnabled, armySize) = prev;
                QuitToMenu();
                message = "The saved game could not be restored.";
                return false;
            }
        }

        void ClearWorld()
        {
            InputController.I?.CancelMode();
            if (World.I != null)
            {
                World.I.selection.Clear();
                Destroy(World.I.gameObject);
                World.I = null;
            }
            if (InputController.I != null) foreach (var g in InputController.I.groups) g.Clear();
        }

        public void Pause()
        {
            if (state != GameState.Playing) return;
            state = GameState.Paused;
            Time.timeScale = 0f;
        }

        public void Resume()
        {
            if (state != GameState.Paused) return;
            state = GameState.Playing;
            Time.timeScale = doctrinePending ? 0f : speed.Scale;   // back to a tactical pause or slow motion if one was on (or the opening pick)
        }

        /// <summary>Holds or releases time without leaving the battlefield (P, or the Pause button). Releasing runs the held abilities.</summary>
        public void ToggleTacticalPause()
        {
            if (state != GameState.Playing) return;
            speed.TogglePause();
            ApplySpeed();
            if (!speed.Held) RunHeldActions();
        }

        // abilities used while time is held: they take effect (and pay) when time resumes, like every other order
        // each with the units that will use it; an order given to one of them while time is held takes it out (the later order wins)
        readonly System.Collections.Generic.List<(string what, System.Collections.Generic.List<Unit> casters, System.Func<string> run)> heldActions =
            new System.Collections.Generic.List<(string, System.Collections.Generic.List<Unit>, System.Func<string>)>();

        /// <summary>
        /// While time is held, keeps an action that would take effect at once (an ability) for when time resumes and
        /// returns true; otherwise returns false and the caller runs it now. The action returns a failure reason or null.
        /// </summary>
        public bool HoldUntilResume(string what, System.Collections.Generic.List<Unit> casters, System.Func<string> run)
        {
            if (state != GameState.Playing || !speed.Held) return false;
            heldActions.Add((what, casters, run));
            HUD.Message(what + ": happens when time resumes");
            return true;
        }

        void RunHeldActions()
        {
            var list = heldActions.ToArray();
            heldActions.Clear();
            foreach (var (what, casters, run) in list)
            {
                if (casters != null && !casters.Exists(u => u != null && u.alive)) continue;   // every caster was given another order
                string why = run();
                if (why != null) HUD.Message(what + ": " + why);
            }
        }

        /// <summary>-1 slower, +1 faster, 0 cycles (the touch button). Keeps a tactical pause held.</summary>
        public void ChangeSpeed(int dir)
        {
            if (state != GameState.Playing) return;
            if (dir < 0) speed.Slower(); else if (dir > 0) speed.Faster(); else speed.Cycle();
            ApplySpeed();
            if (!speed.Held) HUD.Message(speed.StepName);
        }

        void ApplySpeed() => Time.timeScale = doctrinePending ? 0f : speed.Scale;

        public void QuitToMenu()
        {
            drill = null;
            LeaveGauntletFight();
            doctrinePending = false;
            if ((state == GameState.Playing || state == GameState.Paused) && World.I != null) PlaytestLog.Write("match_quit", MatchFields());
            speed.Reset();
            heldActions.Clear();
            checkpoint = null; checkpointLabel = checkpointStep = "";
            mutation = null;
            surge = null;
            Time.timeScale = 1f;
            ClearWorld();
            RestoreMenuChoice();
            state = GameState.Menu;
            Audio.Music("Menu");
        }

        /// <summary>The decisive-moment card's buttons: end the skirmish as a win now, or bring on a final twist.</summary>
        public void ClaimVictory()
        {
            if (pacing == null || !pacing.offering || state != GameState.Playing) return;
            pacing.ClaimVictory();
            claimedWin = true;
            End(true, "You claimed victory: the enemy was broken.");
            claimedWin = false;
        }

        bool claimedWin;

        public void CallFinalTwist()
        {
            if (pacing == null || !pacing.offering || state != GameState.Playing) return;
            pacing.FinalTwist();
        }

        // ---------- faction powers (FactionPowers) ----------

        struct PendingPower { public Player by; public FactionPowers.PowerDef def; public Vector3 at; public float left; }
        readonly System.Collections.Generic.List<PendingPower> pendingPowers = new System.Collections.Generic.List<PendingPower>();
        float fieldEarnTimer;

        /// <summary>Spends a player's power currency on their faction power at a point; it lands after the power's short delay.</summary>
        /// <summary>Strikes paid for but not landed (a save refunds them, as it does research in progress).</summary>
        public int PendingPowersFor(Player p) { int n = 0; foreach (var pp in pendingPowers) if (pp.by == p) n++; return n; }

        public bool UsePower(Player p, Vector3 at, out string why)
        {
            why = null;
            if (state != GameState.Playing || World.I == null || p == null) { why = "Not now"; return false; }
            if (!FactionPowers.TrySpend(p, out why)) return false;
            var def = FactionPowers.For(p.faction);
            pendingPowers.Add(new PendingPower { by = p, def = def, at = at, left = def.delay });
            if (p == World.I.local || World.I.fog == null || !World.I.fog.enabled || World.I.fog.IsVisible(World.I.grid.WorldToCell(at)))
                Effect.Marker(at, new Color(1f, 0.82f, 0.37f));   // the enemy's strike shows only where you can see
            if (p == World.I.local) HUD.Message(def.name + " (" + FactionPowers.Cost(p.powerUses) + " next time)");
            return true;
        }

        void TickPowers(float dt)
        {
            var w = World.I;
            // the Seamkin's Resonance from their fields standing, once a second
            fieldEarnTimer -= dt;
            if (fieldEarnTimer <= 0f)
            {
                fieldEarnTimer = 1f;
                foreach (var p in w.players)
                {
                    if (!p.HasFields) continue;
                    int fields = 0;
                    foreach (var b in w.buildings) if (b != null && b.alive && b.owner == p && b.complete && b.def.fieldRadius > 0f) fields++;
                    FactionPowers.Earn(p, FactionPowers.FieldEarn(p.faction, fields, 1f));
                }
            }
            for (int i = pendingPowers.Count - 1; i >= 0; i--)
            {
                var pp = pendingPowers[i];
                pp.left -= dt;
                if (pp.left > 0f) { pendingPowers[i] = pp; continue; }
                pendingPowers.RemoveAt(i);
                Fx.Play(FxType.Explosion, pp.at, pp.by.color, pp.def.radius, 30);
                float r2 = pp.def.radius * pp.def.radius;
                foreach (var u in w.units.ToArray())
                {
                    if (u == null || !u.alive || !u.Targetable || !pp.by.IsEnemy(u.owner)) continue;   // nothing reaches into the Seam or a gate
                    var d = u.Pos - pp.at; d.y = 0f;
                    if (d.sqrMagnitude > r2) continue;
                    if (pp.def.stun > 0f) u.ApplyStun(pp.def.stun);
                    if (pp.def.slow > 0f) u.ApplySlow(pp.def.slow, pp.def.slowFor);
                    if (pp.def.damage > 0f) u.TakeDamageFrom(pp.def.damage, pp.by);   // the kill, salvage and power count for its owner
                }
                if (pp.def.damage > 0f)
                    foreach (var b in w.buildings.ToArray())
                    {
                        if (b == null || !b.alive || !pp.by.IsEnemy(b.owner)) continue;
                        if (b.EdgeDistance(pp.at) <= pp.def.radius) b.TakeDamageFrom(pp.def.damage, pp.by);
                    }
            }
        }

        void End(bool victory, string detail)
        {
            won = victory;
            var fields = new System.Collections.Generic.List<(string, string)>(MatchFields()) { ("result", victory ? "victory" : "defeat"), ("claimed", claimedWin ? "1" : "") };
            PlaytestLog.Write("match_end", fields.ToArray());
            if (!victory && drill == null && World.I != null && World.I.local != null && World.I.local.isHuman)
            {
                // one plain-language tip with every defeat: the biggest problem first
                var me = World.I.local;
                // the most workers the player had (they are usually dead by now); -1 where none can be trained
                bool canTrainWorkers = false;
                foreach (var b in World.I.buildings) if (b.owner == me && b.alive && b.def.trains.Contains(me.faction.worker)) { canTrainWorkers = true; break; }
                int peak = canTrainWorkers && tips != null ? tips.peakWorkers : -1;
                var tip = TipBook.ForDefeat(peak, me.ore, tips != null ? tips.supplyBlockedSeconds : 0f);
                detail += "\n<color=#ffd15e>" + TipBook.Text(tip, me.faction.Building(me.faction.supply).name, me.faction.Building(me.faction.barracks).name) + "</color>";
            }
            if (gauntletLane >= 0 && !gauntletResolved) detail += GauntletFightEnded(victory);
            if (mutation != null && World.I != null)
            {
                int score = WeeklyMutations.Score(victory, World.I.elapsed, World.I.local.kills);
                string slot = WeeklyMutations.BestSlot(mutationWeek, mutation);
                bool best = WeeklyMutations.Record(slot, score);
                detail += "\n" + mutation.name + " (" + mutationWeek + "): score " + score + (best ? ", your best this week" : ", best this week " + WeeklyMutations.Best(slot));
            }
            endTitle = victory ? "Victory" : "Defeat";
            endDetail = detail;
            Audio.Sting(victory ? Alert.Victory : Alert.Defeat);
            state = GameState.Ended;
            Time.timeScale = 0f;
        }

        void FinishMission()
        {
            var w = World.I;
            string detail = mission.Detail;
            if (mission.Won)
            {
                float best = Progress.BestTime(mission.index);
                mission.newBest = best < 0f || w.elapsed < best;
                // the cached progress changes only if the win reached the disk
                bool written = SaveStore.CommitMissionWin(Progress, mission.index, mission.def.id, w.elapsed, mission.BonusEarned, out progress, out var notice);
                if (!written) detail += "\n<color=#ff8a80>" + notice + "</color>";
            }
            // the homecoming tally: a recorded win (a win whose progress didn't save keeps its mission save, and its tally,
            // for the win that does), or the first defeat of this attempt (retrying from a checkpoint pays no more)
            lastTally = null;
            bool tallyNow = mission.Won ? Progress.IsCompleted(mission.index) : !lossTallied;
            if (tallyNow)
            {
                var tally = Homecoming.For(mission.def, mission.Won, w.local != null ? w.local.kills : 0, mission.Won && wonBefore);
                tally = Homecoming.WithCrew(tally, Ship);   // Pike's bond: a little more salvage
                Homecoming.Apply(Ship, tally);
                if (!SaveShip()) detail += "\n<color=#ff8a80>" + SaveStore.ShipNotice + "</color>";
                lastTally = tally;
                if (!mission.Won)
                {
                    lossTallied = true;
                    var came = new System.Text.StringBuilder("Came home: +" + tally.salvage + " salvage");
                    foreach (var (id, n) in tally.items) came.Append(", ").Append(ShipItems.Name(id));
                    detail += "\n<color=#9aa8b4>" + came + "</color>";
                }
            }
            End(mission.Won, detail);
        }

        void Update()
        {
            if (!sessionLogged)
            {
                sessionLogged = true;
                PlaytestLog.Write("session_start", ("build", Application.version), ("local", System.DateTime.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)));
            }
            if (state == GameState.Paused && Input.GetKeyDown(KeyCode.Escape)) { Resume(); return; }
            if (doctrinePending) { Time.timeScale = 0f; return; }   // the opening pick holds the match
            if (state != GameState.Playing || World.I == null) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;   // tactical pause: the match is frozen, only the player's input runs
            localAI?.Tick(dt);
            ai?.Tick(dt);
            foreach (var more in moreAIs) more.Tick(dt);
            surge?.Tick(dt);
            waves?.Tick(dt);
            TickPowers(dt);
            tips?.Tick(dt);
            pacing?.Tick(dt);
            workers?.Tick(dt);
            commanders?.Tick(dt);

            if (checkpointClock != null && checkpointClock.Advanced(CheckpointStep())) MarkCheckpoint();
            if (mission != null)
            {
                mission.Tick(dt);
                if (mission.Won || mission.Lost) FinishMission();
                return;
            }

            checkTimer -= dt;
            if (checkTimer > 0f) return;
            checkTimer = drill != null ? 0.25f : 1f;
            if (drill != null) { TickDrill(); return; }
            var w = World.I;
            if (scenario == ScenarioId.Skirmish)
            {
                if (!w.HasAnyBuilding(w.local)) End(false, "All your structures were destroyed.");
                else if (!w.AnyEnemyBuilding(w.local)) End(true, "You destroyed every enemy structure.");
            }
            else
            {
                if (w.MainBase(w.local) == null) End(false, "Your main base fell on wave " + waves.wave + ".");
                else if (waves.Finished) End(true, "You held out against all " + waves.totalWaves + " waves.");
            }
        }
    }
}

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
    public class GameManager : MonoBehaviour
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

        public bool won;
        public string endTitle = "", endDetail = "";
        public string objective = "";
        public AIController ai;
        /// <summary>An AI playing the local slot (self-play tests only). Ticked here with the other so the order is fixed.</summary>
        public AIController localAI;
        public WaveDirector waves;
        /// <summary>First-time tips for the player's match (teaching in the game).</summary>
        public TipWatcher tips;
        public Player enemy;
        float checkTimer;

        // campaign and saving
        public int missionIndex;
        public MissionDirector mission;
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
        public void ReloadProgress() => progress = null;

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
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            gameObject.AddComponent<DevHooks>();   // test hooks exist only in the editor and development builds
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
            ("scenario", scenario.ToString()), ("mission", mission != null ? mission.def.id : ""), ("index", mission != null ? mission.index.ToString() : ""),
            ("difficulty", difficulty.ToString()), ("army", armySize.ToString()), ("faction", PlayerFaction != null ? PlayerFaction.id : ""),
            ("seconds", World.I != null ? Mathf.RoundToInt(World.I.elapsed).ToString() : "0"),
            ("objective", mission != null && mission.tracker.Current != null ? mission.tracker.Current.id : ""),
        };

        static void EnsureLight()
        {
            foreach (var l in FindObjectsByType<Light>())
                if (l.type == LightType.Directional) return;
            var go = new GameObject("Sun");
            DontDestroyOnLoad(go);
            var light = go.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.1f;
            light.shadows = LightShadows.Soft;
            go.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            RenderSettings.ambientLight = new Color(0.45f, 0.47f, 0.52f);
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

        public void StartGame() => BeginMatch(null);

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
            if (!Progress.IsUnlocked(index))
            {
                Debug.LogWarning("RTS: mission " + (index + 1) + " isn't unlocked; not starting it.");
                return false;
            }
            RememberMenuChoice();
            scenario = ScenarioId.Campaign;
            missionIndex = Mathf.Clamp(index, 0, CampaignDefs.Missions.Count - 1);
            BeginMatch(null);
            return true;
        }

        /// <summary>Builds the current scenario; with a save, then replaces its contents with the saved match. Returns a warning or null.</summary>
        string BeginMatch(SaveGame restore)
        {
            Time.timeScale = 1f;
            ClearWorld();
            ai = null; localAI = null; waves = null; enemy = null; mission = null; tips = null; won = false;
            int size = Scenarios.MapSize(scenario, missionIndex);
            var world = World.Create(size, size);
            if (scenario == ScenarioId.Skirmish) Scenarios.BuildSkirmish(this, world);
            else if (scenario == ScenarioId.Holdout) Scenarios.BuildHoldout(this, world);
            else Scenarios.BuildMission(this, world, missionIndex, restore);
            foreach (var p in world.players) p.armyCap = ArmyRules.CapFor(armySize);
            Scenarios.Decorate(world);
            Scenarios.BatchScenery();
            var owners = new System.Collections.Generic.List<(FactionDef, Color)>();
            foreach (var p in world.players) owners.Add((p.faction, p.color));
            UI.Portraits.Prewarm(owners);
            world.fog = new FogOfWar(world) { enabled = fogEnabled };
            world.fog.Refresh();
            string warning = restore != null ? MatchSnapshot.Restore(this, world, restore) : null;
            state = GameState.Playing;
            checkTimer = 2f;
            tips = new TipWatcher(world);
            PlaytestLog.Write("match_start", MatchFields());
            HUD.ClearMessages();
            HUD.Message(restore != null ? "Saved game loaded" : objective);
            if (mission != null && mission.tracker.Current != null) HUD.Message("Objective: " + mission.tracker.Current.text);
            if (warning != null) HUD.Message(warning);
            Audio.Music("Game");
            return warning;
        }

        /// <summary>Saves the running match to the save slot.</summary>
        public bool SaveCurrentGame(out string message)
        {
            if (World.I == null || (state != GameState.Playing && state != GameState.Paused)) { message = "Nothing to save."; return false; }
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
            int mi = sc == ScenarioId.Campaign ? CampaignDefs.IndexOf(save.missionId) : 0;
            if (sc == ScenarioId.Campaign && !Progress.IsUnlocked(mi))
            {
                message = "That saved mission isn't unlocked in your campaign progress.";
                return false;
            }
            RememberMenuChoice();
            var prev = (scenario, missionIndex, factionIndex, enemyFactionIndex, difficulty, fogEnabled, armySize);
            scenario = sc; missionIndex = mi; factionIndex = save.factionIndex; enemyFactionIndex = save.enemyFactionIndex;
            difficulty = (Difficulty)Mathf.Clamp(save.difficulty, 0, System.Enum.GetValues(typeof(Difficulty)).Length - 1);
            fogEnabled = save.fog;
            armySize = save.armySize == (int)ArmySize.Squad ? ArmySize.Squad : ArmySize.Full;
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
            Time.timeScale = 1f;
        }

        public void QuitToMenu()
        {
            if ((state == GameState.Playing || state == GameState.Paused) && World.I != null) PlaytestLog.Write("match_quit", MatchFields());
            Time.timeScale = 1f;
            ClearWorld();
            RestoreMenuChoice();
            state = GameState.Menu;
            Audio.Music("Menu");
        }

        void End(bool victory, string detail)
        {
            won = victory;
            var fields = new System.Collections.Generic.List<(string, string)>(MatchFields()) { ("result", victory ? "victory" : "defeat") };
            PlaytestLog.Write("match_end", fields.ToArray());
            if (!victory && World.I != null && World.I.local != null && World.I.local.isHuman)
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
            if (state != GameState.Playing || World.I == null) return;
            float dt = Time.deltaTime;
            localAI?.Tick(dt);
            ai?.Tick(dt);
            waves?.Tick(dt);
            tips?.Tick(dt);

            if (mission != null)
            {
                mission.Tick(dt);
                if (mission.Won || mission.Lost) FinishMission();
                return;
            }

            checkTimer -= dt;
            if (checkTimer > 0f) return;
            checkTimer = 1f;
            var w = World.I;
            if (scenario == ScenarioId.Skirmish)
            {
                if (!w.HasAnyBuilding(w.local)) End(false, "All your structures were destroyed.");
                else if (!w.HasAnyBuilding(enemy)) End(true, "You destroyed every enemy structure.");
            }
            else
            {
                if (w.MainBase(w.local) == null) End(false, "Your main base fell on wave " + waves.wave + ".");
                else if (waves.Finished) End(true, "You held out against all " + waves.totalWaves + " waves.");
            }
        }
    }
}

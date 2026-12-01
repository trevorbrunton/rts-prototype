using UnityEngine;

namespace RTS
{
    public enum GameState { Menu, Playing, Paused, Ended }
    public enum ScenarioId { Skirmish, Holdout }
    public enum Difficulty { Easy, Normal }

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
        public Difficulty difficulty = Difficulty.Normal;
        public bool touchMode;
        public bool fogEnabled = true;

        public bool won;
        public string endTitle = "", endDetail = "";
        public string objective = "";
        public AIController ai;
        public WaveDirector waves;
        public Player enemy;
        float checkTimer;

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

        void Start() { Audio.Music("Menu"); }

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

        public FactionDef PlayerFaction => Factions.All[factionIndex];
        public FactionDef EnemyFaction => Factions.All[1 - factionIndex];

        public void StartGame()
        {
            Time.timeScale = 1f;
            ClearWorld();
            ai = null; waves = null; enemy = null; won = false;
            var world = World.Create(scenario == ScenarioId.Skirmish ? 120 : 100, scenario == ScenarioId.Skirmish ? 120 : 100);
            if (scenario == ScenarioId.Skirmish) Scenarios.BuildSkirmish(this, world);
            else Scenarios.BuildHoldout(this, world);
            Scenarios.Decorate(world);
            Scenarios.BatchScenery();
            var owners = new System.Collections.Generic.List<(FactionDef, Color)>();
            foreach (var p in world.players) owners.Add((p.faction, p.color));
            UI.Portraits.Prewarm(owners);
            world.fog = new FogOfWar(world) { enabled = fogEnabled };
            world.fog.Refresh();
            state = GameState.Playing;
            checkTimer = 2f;
            HUD.ClearMessages();
            HUD.Message(objective);
            Audio.Music("Game");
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
            Time.timeScale = 1f;
            ClearWorld();
            state = GameState.Menu;
            Audio.Music("Menu");
        }

        void End(bool victory, string detail)
        {
            won = victory;
            endTitle = victory ? "Victory" : "Defeat";
            endDetail = detail;
            Audio.Sting(victory ? Alert.Victory : Alert.Defeat);
            state = GameState.Ended;
            Time.timeScale = 0f;
        }

        void Update()
        {
            if (state == GameState.Paused && Input.GetKeyDown(KeyCode.Escape)) { Resume(); return; }
            if (state != GameState.Playing || World.I == null) return;
            float dt = Time.deltaTime;
            ai?.Tick(dt);
            waves?.Tick(dt);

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

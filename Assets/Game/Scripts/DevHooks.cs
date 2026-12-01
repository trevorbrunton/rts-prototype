using System.Collections;
using UnityEngine;

namespace RTS
{
    /// <summary>
    /// Command-line hooks for automated checks of a built player. They do nothing unless the flags are given.
    ///   -rts-start skirmish|holdout   start that scenario straight away
    ///   -rts-faction 0|1              pick the player's faction
    ///   -rts-fast N                   run the simulation N times faster (for smoke tests)
    ///   -rts-shots DIR                save screenshots of the menu and the match into DIR, then quit
    ///   -rts-quit-after SECONDS       quit after this much real time
    ///   -rts-stress N                 big-battle benchmark with N units per side
    ///   -rts-quality high|low         force a graphics tier for this run
    ///   -rts-touch on|off             touch controls on or off
    ///   -rts-safe L,R,T,B             pretend safe-area insets in pixels, to preview a phone notch
    ///   -rts-dpi N                    pretend screen DPI, to preview phone UI scaling
    ///   -rts-aitest SECONDS           AI-vs-AI skirmish with a game-time limit; logs one "RTS aitest result:" line per match, then quits
    ///     -rts-ai-p0 easy|normal|hard   difficulty of the AI playing slot 0 (the usual human slot); default normal
    ///     -rts-ai-p1 easy|normal|hard   difficulty of the AI in slot 1 (the usual computer slot); default normal
    ///     -rts-faction 0|1              slot 0's faction (slot 1 gets the other one)
    ///     -rts-seed N                   seed for the AIs and Unity's random numbers; default 1
    ///     -rts-matches N                play N matches in a row, seed+i, swapping factions every other match
    ///     -rts-step S                   game seconds per frame (fixed step, for repeatable runs); default 1/30
    ///     -rts-trace S                  also log a short "RTS aitest trace:" state line every S game seconds
    /// </summary>
    public class DevHooks : MonoBehaviour
    {
        static string Arg(string name)
        {
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == name) return args[i + 1];
            return null;
        }

        IEnumerator Start()
        {
            var gm = GameManager.I;
            string start = Arg("-rts-start"), shots = Arg("-rts-shots"), quit = Arg("-rts-quit-after"), fast = Arg("-rts-fast"), fac = Arg("-rts-faction"), stress = Arg("-rts-stress");
            if (Arg("-rts-aitest") != null) { yield return AITest(); yield break; }
            if (start == null && shots == null && quit == null && stress == null && Arg("-rts-touch") == null) { Destroy(this); yield break; }
            if (Arg("-rts-touch") != null) gm.touchMode = Arg("-rts-touch") == "on";
            var insets = Arg("-rts-safe");
            if (insets != null)
            {
                var v = System.Array.ConvertAll(insets.Split(','), x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture));
                UI.SafeAreaFit.DebugInsets = new Vector4(v[0], v[1], v[2], v[3]);
            }
            if (Arg("-rts-dpi") != null) HUD.DebugDpi = float.Parse(Arg("-rts-dpi"), System.Globalization.CultureInfo.InvariantCulture);
            var quality = Arg("-rts-quality");
            if (quality != null) QualityTier.Force(quality == "low" ? Tier.Low : Tier.High);
            if (stress != null) { yield return StressTest(int.Parse(stress), Arg("-rts-stress-shot")); yield break; }
            if (fac != null) gm.factionIndex = Mathf.Clamp(int.Parse(fac), 0, 1);
            if (quit != null) StartCoroutine(QuitAfter(float.Parse(quit, System.Globalization.CultureInfo.InvariantCulture)));

            if (shots != null)
            {
                System.IO.Directory.CreateDirectory(shots);
                yield return new WaitForSecondsRealtime(2f);
                Shot(shots, "1-menu");
                gm.scenario = start == "holdout" ? ScenarioId.Holdout : ScenarioId.Skirmish;
                gm.StartGame();
                yield return new WaitForSecondsRealtime(1.5f);   // let the world count supply first
                // show a busy main base: selected, with workers queued
                var hq = World.I.MainBase(World.I.local);
                if (hq != null)
                {
                    InputController.I.Select(hq);
                    World.I.local.ore += 100;
                    for (int q = 0; q < 2; q++)
                        if (!hq.Enqueue(World.I.local.faction.WorkerDef, out var why)) Debug.Log("RTS screenshot run: could not queue a worker: " + why);
                }
                yield return new WaitForSecondsRealtime(3f);
                Shot(shots, start == "holdout" ? "4-holdout" : "2-skirmish-early");
                if (start != "holdout")
                {
                    // stage a fight in view: both sides' starting army meets in the middle of the screen
                    Battle();
                    yield return new WaitForSecondsRealtime(2.5f);
                    var mine = World.I.units.FindAll(u => u.owner == World.I.local && !u.IsWorker);
                    InputController.I.Select(mine.ConvertAll(u => (Entity)u));
                    yield return new WaitForSecondsRealtime(1.5f);
                    Shot(shots, "3-battle");
                    if (gm.touchMode)
                    {
                        // the folded touch HUD with nothing selected
                        yield return new WaitForSecondsRealtime(0.3f);
                        InputController.I.ClearSelection();
                        HUD.SetFolded(true);
                        yield return new WaitForSecondsRealtime(0.5f);
                        Shot(shots, "6-folded");
                        yield return new WaitForSecondsRealtime(0.3f);
                        HUD.SetFolded(false);
                    }
                    yield return new WaitForSecondsRealtime(0.5f);
                    gm.Pause();
                    yield return new WaitForSecondsRealtime(0.5f);
                    Shot(shots, "5-pause");
                    yield return new WaitForSecondsRealtime(0.5f);
                    gm.Resume();
                }
                yield return new WaitForSecondsRealtime(1f);
                Application.Quit();
                yield break;
            }

            if (start != null)
            {
                gm.scenario = start == "holdout" ? ScenarioId.Holdout : ScenarioId.Skirmish;
                gm.StartGame();
                float speed = fast != null ? float.Parse(fast, System.Globalization.CultureInfo.InvariantCulture) : 1f;
                Time.timeScale = speed;
                Battle();
                // open and close the pause screen once so its UI is exercised too
                yield return new WaitForSecondsRealtime(6f);
                gm.Pause();
                yield return new WaitForSecondsRealtime(1f);
                gm.Resume();
                Time.timeScale = speed;
            }
        }

        // ---------- AI-vs-AI ----------

        /// <summary>Settings for one headless AI-vs-AI match.</summary>
        public struct AIMatch
        {
            public Difficulty p0, p1;
            public int faction0, seed;
            public float timeLimit, step;
            public float trace;   // log a short state line every this many game seconds (0: off)
        }

        int exceptions;

        static Difficulty ParseDifficulty(string s) =>
            s == "easy" ? Difficulty.Easy : s == "hard" ? Difficulty.Hard : Difficulty.Normal;

        IEnumerator AITest()
        {
            if (!Debug.isDebugBuild) { Debug.Log("RTS aitest: development builds only"); Application.Quit(); yield break; }
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var m = new AIMatch
            {
                p0 = ParseDifficulty(Arg("-rts-ai-p0")), p1 = ParseDifficulty(Arg("-rts-ai-p1")),
                faction0 = Arg("-rts-faction") != null ? Mathf.Clamp(int.Parse(Arg("-rts-faction")), 0, 1) : 0,
                seed = Arg("-rts-seed") != null ? int.Parse(Arg("-rts-seed")) : 1,
                timeLimit = float.Parse(Arg("-rts-aitest"), inv),
                step = Arg("-rts-step") != null ? float.Parse(Arg("-rts-step"), inv) : 1f / 30f,
                trace = Arg("-rts-trace") != null ? float.Parse(Arg("-rts-trace"), inv) : 0f,
            };
            int matches = Arg("-rts-matches") != null ? Mathf.Max(1, int.Parse(Arg("-rts-matches"))) : 1;
            Application.logMessageReceived += CountExceptions;
            for (int i = 0; i < matches; i++)
            {
                var mi = m;
                mi.seed = m.seed + i;
                if (i % 2 == 1) mi.faction0 = 1 - m.faction0;
                yield return RunAIMatch(mi);
            }
            Application.logMessageReceived -= CountExceptions;
            Application.Quit();
        }

        void CountExceptions(string msg, string stack, LogType type)
        {
            if (type == LogType.Exception) exceptions++;
        }

        /// <summary>
        /// Plays one AI-vs-AI skirmish to a result or the time limit and logs one parseable line. Repeatable: the game
        /// advances by exactly 'step' seconds per frame however fast the machine is, gameplay random numbers come from
        /// the seed, and GameManager ticks both AIs in a fixed order. Development builds only.
        /// </summary>
        public IEnumerator RunAIMatch(AIMatch m)
        {
            if (!Debug.isDebugBuild) yield break;
            var gm = GameManager.I;
            bool fog = gm.fogEnabled; var diff = gm.difficulty; int fac = gm.factionIndex;
            exceptions = 0;
            // the fixed step must already be in force for the frame the match starts in (the new world's LateUpdate runs in it)
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            Time.timeScale = 1f;
            Time.captureDeltaTime = m.step;
            yield return null;
            World.Seed = m.seed;
            Random.InitState(m.seed);
            gm.scenario = ScenarioId.Skirmish;
            gm.factionIndex = m.faction0;
            gm.difficulty = m.p1;
            gm.fogEnabled = false;   // fog is the human's display; both slots are AIs and see through their own vision
            gm.StartGame();
            var w = World.I;
            w.local.isHuman = false; // slot 0 sees by the same rules as slot 1
            gm.ai = new AIController(w, gm.enemy, w.local, m.p1, m.seed);
            gm.localAI = new AIController(w, w.local, gm.enemy, m.p0, m.seed);
            float realStart = Time.realtimeSinceStartup;
            float nextTrace = m.trace > 0f ? m.trace : float.MaxValue;
            while (gm.state == GameState.Playing && w.elapsed < m.timeLimit)
            {
                if (w.elapsed >= nextTrace)
                {
                    nextTrace += m.trace;
                    Debug.Log("RTS aitest trace: seed=" + m.seed + " t=" + w.elapsed.ToString("0") + " | p0 " + Brief(w, gm.localAI) + " | p1 " + Brief(w, gm.ai));
                }
                yield return null;
            }
            Time.captureDeltaTime = 0f;
            string winner, reason;
            if (gm.state == GameState.Ended) { winner = gm.won ? "p0" : "p1"; reason = "destroyed"; }
            else
            {
                reason = "timeout";
                float s0 = Score(w, w.local), s1 = Score(w, gm.enemy);
                winner = s0 > s1 * 1.1f ? "p0" : s1 > s0 * 1.1f ? "p1" : "draw";
            }
            Debug.Log("RTS aitest result: seed=" + m.seed + " winner=" + winner + " reason=" + reason + " time=" + w.elapsed.ToString("0.0") +
                      " exceptions=" + exceptions + " | p0 " + Side(w, gm.localAI, m.p0) + " | p1 " + Side(w, gm.ai, m.p1));
            Debug.Log("RTS aitest timing: seed=" + m.seed + " real=" + (Time.realtimeSinceStartup - realStart).ToString("0.0") + "s");
            gm.QuitToMenu();
            gm.fogEnabled = fog; gm.difficulty = diff; gm.factionIndex = fac;
            yield return null;
        }

        static string Brief(World w, AIController ai)
        {
            var p = ai.Owner;
            var t = new ArmyTally();
            int workers = 0;
            foreach (var u in w.units) if (u.owner == p && u.alive) { if (u.IsWorker) workers++; else t.Add(u.def, u.hp); }
            return "supply=" + p.supplyUsed + " workers=" + workers + " army=" + t.count + " power=" + t.power.ToString("0") +
                   " ore=" + p.ore.ToString("0") + " flux=" + p.flux.ToString("0") + " plan=" + ai.stats.plan;
        }

        /// <summary>Who is ahead when time runs out: army and economy on the field.</summary>
        static float Score(World w, Player p)
        {
            float s = p.supplyUsed * 10f;
            foreach (var b in w.buildings) if (b.owner == p) s += b.def.ore + b.def.flux;
            return s;
        }

        static string Side(World w, AIController ai, Difficulty d)
        {
            var p = ai.Owner;
            int structures = 0, bases = 0, workers = 0;
            foreach (var b in w.buildings) if (b.owner == p) { structures++; if (b.def.dropOff) bases++; }
            foreach (var u in w.units) if (u.owner == p && u.IsWorker) workers++;
            return "difficulty=" + d.ToString().ToLowerInvariant() + " faction=" + p.faction.id + " supply=" + p.supplyUsed + " workers=" + workers +
                   " structures=" + structures + " bases=" + bases + " built=" + p.unitsBuilt + " lost=" + p.unitsLost + " kills=" + p.kills +
                   " mined=" + (p.oreGathered + p.fluxGathered).ToString("0") + " " + ai.stats;
        }

        /// <summary>
        /// Big-battle benchmark: about N units of each faction meet in the open with the camera on them.
        /// Frame times are recorded for 12 seconds after a 2 second warm-up, uncapped and logged, then the game quits.
        /// </summary>
        IEnumerator StressTest(int perSide, string shotPath)
        {
            var gm = GameManager.I;
            PerfMonitor.Visible = true;
            gm.fogEnabled = false;
            gm.scenario = ScenarioId.Skirmish;
            gm.StartGame();
            // measure raw frame cost, not the display's refresh rate
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            StressBattle(perSide);
            yield return new WaitForSecondsRealtime(2f);
            PerfMonitor.I.StartRecording();
            yield return new WaitForSecondsRealtime(5f);
            if (shotPath != null) yield return ShotRoutine(shotPath);
            yield return new WaitForSecondsRealtime(7f);
            Debug.Log("RTS stress test (" + perSide + " per side, " + Screen.width + "x" + Screen.height + ", " + QualityTier.Current + "): " + PerfMonitor.I.StopRecording() +
                      "; units alive " + World.I.units.Count + "\nRTS stress counters: " + PerfMonitor.I.CounterSummary());
            Application.Quit();
        }

        /// <summary>Spawns two armies facing each other in open ground and sends them at each other. Also used by the F9 debug key.</summary>
        public static void StressBattle(int perSide)
        {
            var w = World.I;
            if (w == null || GameManager.I.enemy == null) return;
            Vector3 c = new Vector3(w.width * 0.5f, 0f, w.height * 0.28f);
            var sides = new[] { w.local, GameManager.I.enemy };
            for (int s = 0; s < 2; s++)
            {
                var p = sides[s];
                var f = p.faction;
                var pool = new System.Collections.Generic.List<UnitDef>();
                foreach (var b in new[] { f.Building(f.barracks), f.Building(f.foundry) })
                    foreach (var id in b.trains) pool.Add(f.Unit(id));
                int cols = Mathf.CeilToInt(Mathf.Sqrt(perSide * 2f));
                for (int i = 0; i < perSide; i++)
                {
                    var def = pool[i % pool.Count];
                    var pos = c + new Vector3((i % cols - cols * 0.5f) * 1.1f, 0f, (s == 0 ? -9f : 9f) + (i / cols) * (s == 0 ? -1.1f : 1.1f));
                    var cell = w.grid.WorldToCell(pos);
                    if (w.grid.IsBlocked(cell)) pos = MapGrid.CellCenter(w.grid.NearestFree(cell, 8));
                    var u = w.SpawnUnit(def, p, pos);
                    u.AttackMoveTo(c + new Vector3(0f, 0f, s == 0 ? 12f : -12f));
                    u.SetVisible(true);
                }
            }
            CameraRig.I.JumpTo(c);
        }

        /// <summary>Drops a few units of each side next to each other near the camera so combat code runs.</summary>
        static void Battle()
        {
            var w = World.I;
            if (w == null || GameManager.I.enemy == null) return;
            var hq = w.MainBase(w.local);
            if (hq == null) return;
            Vector3 c = hq.Center + new Vector3(8f, 0f, 8f);
            var me = w.local; var them = GameManager.I.enemy;
            int i = 0;
            foreach (var p in new[] { me, them })
            {
                var f = p.faction;
                foreach (var b in new[] { f.Building(f.barracks), f.Building(f.foundry) })
                    foreach (var id in b.trains)
                        for (int k = 0; k < 3; k++)
                        {
                            var pos = c + new Vector3((p == me ? -3f : 3f) + Random.Range(-1f, 1f), 0f, (i++ % 6 - 3) * 0.9f);
                            var u = w.SpawnUnit(f.Unit(id), p, pos);
                            u.AttackMoveTo(c + new Vector3(p == me ? 4f : -4f, 0f, 0f));
                            u.SetVisible(true);
                        }
            }
            CameraRig.I.JumpTo(c);
        }

        void Shot(string dir, string name) => StartCoroutine(ShotRoutine(System.IO.Path.Combine(dir, name + ".png")));

        /// <summary>Reads the finished frame (world and UI) and saves it as a PNG.</summary>
        static IEnumerator ShotRoutine(string path)
        {
            yield return new WaitForEndOfFrame();
            var tex = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0);
            tex.Apply();
            System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
            Destroy(tex);
            Debug.Log("RTS screenshot: " + path);
        }

        static IEnumerator QuitAfter(float s)
        {
            yield return new WaitForSecondsRealtime(s);
            var w = World.I;
            string stats = w == null ? "no world" : "units " + w.units.Count + ", buildings " + w.buildings.Count + ", kills " + w.local.kills + ", lost " + w.local.unitsLost + ", game time " + w.elapsed.ToString("0");
            stats += ", audio clips " + Resources.LoadAll<AudioClip>("Audio").Length + ", models " + Resources.LoadAll<GameObject>("Models").Length;
            Debug.Log("RTS smoke test: quitting after " + s + "s; " + stats);
            Application.Quit();
        }
    }
}

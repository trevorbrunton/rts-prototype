#if DEBUG
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    /// <summary>
    /// Command-line hooks for automated checks of a built player. They do nothing unless the flags are given,
    /// and they are only added in the editor and development builds (see GameManager).
    ///   -rts-start skirmish|holdout   start that scenario straight away
    ///   -rts-faction 0|1|2            pick the player's faction (0 Compact, 1 Drift, 2 Seamkin)
    ///   -rts-faction1 0|1|2           pick the computer opponent's faction (default: SelfPlaySetup.DefaultOpponent)
    ///   -rts-fast N                   run the simulation N times faster (for smoke tests)
    ///   -rts-shots DIR                save screenshots of the menu and the match into DIR, then quit
    ///   -rts-playtestlog FILE         write the playtest log to FILE (automated runs write none otherwise)
    ///   -rts-quit-after SECONDS       quit after this much real time
    ///   -rts-stress N                 big-battle benchmark with N units per side
    ///   -rts-quality high|low         force a graphics tier for this run
    ///   -rts-touch on|off             touch controls on or off
    ///   -rts-safe L,R,T,B             pretend safe-area insets in pixels, to preview a phone notch
    ///   -rts-dpi N                    pretend screen DPI, to preview phone UI scaling
    ///   -rts-abilitytest              use every unit ability and research every upgrade for every faction, log a summary and quit
    ///   -rts-start mission1|2|3       start a campaign mission straight away
    ///   -rts-campaigntest             play each campaign mission to victory by script, check unlocks, log PASS/FAIL, quit
    ///   -rts-savetest                 save, clear, load and compare a skirmish and a campaign mission, log PASS/FAIL, quit
    ///   -rts-campaignshots DIR        save screenshots of the campaign screens into DIR, then quit
    /// The campaign hooks use a temporary save folder, never the player's own saves.
    ///   -rts-workertest               skirmish: stopped workers go back to work and spread over ore and flux; logs PASS/FAIL, quits
    ///   -rts-autoworkers on|off       worker automation for the player (on by default)
    ///   -rts-mutationtest             each weekly mutation: mutators applied, a wave scaled, a scored end; logs PASS/FAIL, quits
    ///   -rts-pacingtest               opening milestones and the decisive-moment offer (twist and claim); logs PASS/FAIL, quits
    ///   -rts-doctrinetest             the opening doctrine pick: waits, applies, survives a load; logs PASS/FAIL, quits
    ///   -rts-powertest                faction powers: earned their way, spent at a point, costing more; logs PASS/FAIL, quits
    ///   -rts-keystonetest             keystones: one per tier, the other closes, effects apply, a load keeps them; logs PASS/FAIL, quits
    ///   -rts-drilltest                medal drills: each sets up, its goal ends it with a medal, no saves; logs PASS/FAIL, quits
    ///   -rts-gauntlettest             the Gauntlet: fights, boons, twists, saving between fights, losing by leaving; logs PASS/FAIL, quits
    ///   -rts-aitest SECONDS           AI-vs-AI skirmish with a game-time limit; logs one "RTS aitest result:" line per match, then quits
    ///     -rts-ai-p0 easy|normal|hard   difficulty of the AI playing slot 0 (the usual human slot); default normal
    ///     -rts-ai-p1 easy|normal|hard   difficulty of the AI in slot 1 (the usual computer slot); default normal
    ///     -rts-faction 0|1|2            slot 0's faction
    ///     -rts-faction1 0|1|2           slot 1's faction (default: the Drift against the Compact, else the Compact)
    ///     -rts-seed N                   seed for the AIs and Unity's random numbers; default 1
    ///     -rts-matches N                play N matches in a row, seed+i, swapping factions every other match
    ///     -rts-step S                   game seconds per frame (fixed step, for repeatable runs); default 1/30
    ///   -rts-commandertest            squad skirmish: commanders, followers, release, Follow and respawn; logs PASS/FAIL, quits
    ///   -rts-army full|squad          army size for the matches this run starts (squad: the phone army cap)
    ///     -rts-trace S                  also log a short "RTS aitest trace:" state line every S game seconds
    ///     -rts-mirror-starts            swap the two start positions (slot 0 in the far corner); factions and slots stay put
    ///     -rts-perturb off|eval|train|LIST  self-play perturbations drawn from each match's seed (MatchVariation):
    ///                                   map, starts, resources, noise, builds, personality, jitter, events; default off
    ///     -rts-events KIND@S,...        force these events in every match (mutators): windfall, depletion, reinforcements
    ///     -rts-personality0 A,R,P       slot 0's aggression, risk and patience (-1..1), instead of a sampled one
    ///     -rts-personality1 A,R,P       the same for slot 1
    ///     -rts-rival0 ID, -rts-rival1 ID  a rival commander for that slot (Rivals: unsung, dane, rhee; classic: none)
    ///     -rts-brain                    record both AIs' decisions (BrainLog) and log an "RTS aitest brain:" line per match;
    ///                                   changes no decision, so results match a run without it
    ///     -rts-fights                   log an "RTS aitest fight:" line per engagement (FightLog), for fitting FightPredictor;
    ///                                   changes no decision
    ///     -rts-feel                     both sides play their difficulty's feel (DifficultyFeel: reaction delay, mistakes,
    ///                                   adaptation delay, later scout); off by default
    ///     -rts-tuning FILE              balance and AI overrides for this run (TuningOverrides); a bad key stops the run
    ///   -rts-tuning-catalog FILE      write every tunable key and its value to FILE, then quit
    ///   -rts-rival-catalog FILE       write every rival's tunable numbers to FILE (set with rival0.*/rival1.*), then quit
    /// </summary>
    public partial class DevHooks : MonoBehaviour
    {
        static string Arg(string name)
        {
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == name) return args[i + 1];
            return null;
        }

        static int IntArg(string s, int fallback) => int.TryParse(s, out var v) ? v : fallback;

        static float FloatArg(string s, float fallback) =>
            float.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : fallback;

        /// <summary>Tips seen during automated runs live only in memory, so they still show for the player later.</summary>
        sealed class MemoryTips : ITipStore
        {
            readonly HashSet<string> seen = new HashSet<string>();
            public bool Seen(string key) => seen.Contains(key);
            public void MarkSeen(string key) => seen.Add(key);
        }

        IEnumerator Start()
        {
            var gm = GameManager.I;
            // automated runs never write the tester's playtest log or use up their first-time tips
            if (System.Array.Exists(System.Environment.GetCommandLineArgs(), a => a.StartsWith("-rts-")))
            {
                PlaytestLog.Enabled = Arg("-rts-playtestlog") != null;
                if (PlaytestLog.Enabled) PlaytestLog.PathOverride = Arg("-rts-playtestlog");
                TipWatcher.Book = new TipBook(new MemoryTips());
                gm.askDoctrine = Flag("-rts-doctrine");   // automated runs start without the opening pick unless they test it
            }
            string start = Arg("-rts-start"), shots = Arg("-rts-shots"), quit = Arg("-rts-quit-after"), fast = Arg("-rts-fast"), fac = Arg("-rts-faction"), stress = Arg("-rts-stress");
            if (WriteTuningCatalog()) yield break;
            if (WriteRivalCatalog()) yield break;
            if (Arg("-rts-army") != null) gm.armySize = Arg("-rts-army") == "squad" ? ArmySize.Squad : ArmySize.Full;
            if (Arg("-rts-aitest") != null) { yield return AITest(); yield break; }
            bool abilityTest = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-rts-abilitytest") >= 0;
            if (start == null && shots == null && quit == null && stress == null && !abilityTest && !Flag("-rts-powertest") && !Flag("-rts-drilltest") && !Flag("-rts-gauntlettest") && !Flag("-rts-keystonetest") && !Flag("-rts-pacingtest") && !Flag("-rts-doctrinetest") && !Flag("-rts-workertest") && !Flag("-rts-commandertest") && !Flag("-rts-mutationtest") && Arg("-rts-touch") == null && Arg("-rts-army") == null && Arg("-rts-quality") == null && Arg("-rts-dpi") == null && Arg("-rts-safe") == null && !CampaignHooksRequested()) { Destroy(this); yield break; }
            if (Arg("-rts-touch") != null) gm.touchMode = Arg("-rts-touch") == "on";
            if (Arg("-rts-autoworkers") != null) gm.autoWorkers = Arg("-rts-autoworkers") != "off";
            var insets = Arg("-rts-safe");
            if (insets != null)
            {
                var v = System.Array.ConvertAll(insets.Split(','), x => FloatArg(x, 0f));
                UI.SafeAreaFit.DebugInsets = new Vector4(v[0], v[1], v[2], v[3]);
            }
            if (Arg("-rts-dpi") != null) HUD.DebugDpi = FloatArg(Arg("-rts-dpi"), 0f);
            var quality = Arg("-rts-quality");
            if (quality != null) QualityTier.Force(quality == "low" ? Tier.Low : Tier.High);
            if (stress != null) { yield return StressTest(IntArg(stress, 100), Arg("-rts-stress-shot")); yield break; }
            if (abilityTest) { yield return AbilityTest(fast != null ? FloatArg(fast, 10f) : 10f); yield break; }
            if (Flag("-rts-powertest")) { yield return PowerTest(); yield break; }
            if (Flag("-rts-drilltest")) { yield return DrillTest(); yield break; }
            if (Flag("-rts-gauntlettest")) { yield return GauntletTest(); yield break; }
            if (Flag("-rts-keystonetest")) { yield return KeystoneTest(); yield break; }
            if (Flag("-rts-pacingtest")) { yield return PacingTest(); yield break; }
            if (Flag("-rts-doctrinetest")) { yield return DoctrineTest(); yield break; }
            if (Flag("-rts-workertest")) { yield return WorkerTest(); yield break; }
            if (Flag("-rts-commandertest")) { yield return CommanderTest(); yield break; }
            if (Flag("-rts-mutationtest")) { yield return MutationTest(); yield break; }
            if (CampaignHooksRequested()) { yield return RunCampaignHooks(); yield break; }
            if (fac != null) { gm.factionIndex = SelfPlaySetup.ClampFaction(IntArg(fac, 0)); gm.enemyFactionIndex = SelfPlaySetup.DefaultOpponent(gm.factionIndex); }
            if (Arg("-rts-faction1") != null) gm.enemyFactionIndex = SelfPlaySetup.ClampFaction(IntArg(Arg("-rts-faction1"), 1));
            if (quit != null) StartCoroutine(QuitAfter(FloatArg(quit, 20f)));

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
                // Finish the base frame before Battle moves the camera and spawns the armies.
                yield return ShotRoutine(System.IO.Path.Combine(shots, start == "holdout" ? "4-holdout.png" : "2-skirmish-early.png"));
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
                        bool userFold = HUD.FoldPref;   // put the player's own setting back afterwards
                        HUD.SetFolded(true);
                        yield return new WaitForSecondsRealtime(0.5f);
                        Shot(shots, "6-folded");
                        yield return new WaitForSecondsRealtime(0.3f);
                        HUD.SetFolded(userFold);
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
                if (start.StartsWith("mission"))
                {
                    UseTempSaves();
                    int mi = IntArg(start.Substring(7), 1) - 1;
                    for (int k = 0; k < mi; k++) gm.Progress.RecordVictory(k, 600f, false);   // unlock it in the temporary progress
                    gm.StartMission(mi);
                }
                else
                {
                    gm.scenario = start == "holdout" ? ScenarioId.Holdout : ScenarioId.Skirmish;
                    gm.StartGame();
                }
                float speed = fast != null ? FloatArg(fast, 1f) : 1f;
                Time.timeScale = speed;
                Battle();
                // open and close the pause screen once so its UI is exercised too
                yield return new WaitForSecondsRealtime(6f);
                gm.Pause();
                yield return new WaitForSecondsRealtime(1f);
                gm.Resume();
                Time.timeScale = speed;
                if (Flag("-rts-pausecheck")) yield return TacticalPauseCheck(gm, speed);
                TypeButtonCheck();
            }
        }

        /// <summary>
        /// Tactical pause: time holds, an order given meanwhile is kept but nothing moves, and it runs on Go;
        /// slow motion runs at the chosen scale. Logs an error (failing verify) if any of that breaks.
        /// </summary>
        IEnumerator TacticalPauseCheck(GameManager gm, float speed)
        {
            var w = World.I;
            Unit mover = null;
            if (w != null) foreach (var u in w.units) if (u != null && u.alive && u.owner == w.local && !u.Anchored) { mover = u; break; }
            if (mover == null) { Debug.Log("RTS tactical pause: no unit to check"); yield break; }
            gm.ToggleTacticalPause();
            if (!gm.speed.Held || Time.timeScale != 0f) Debug.LogError("RTS tactical pause: time did not hold");
            var start = mover.transform.position;
            var target = start + new Vector3(6f, 0f, 0f);
            mover.MoveTo(target);
            int ran = 0;
            if (!gm.HoldUntilResume("Check", null, () => { ran++; return null; })) Debug.LogError("RTS tactical pause: an ability was not held for later");
            // a later order to the caster replaces a held ability, as in running time
            int cancelled = 0;
            gm.HoldUntilResume("Check", new List<Unit> { mover }, () => { cancelled++; return null; });
            gm.CancelHeldFor(new[] { mover });
            yield return new WaitForSecondsRealtime(0.5f);
            if (ran != 0) Debug.LogError("RTS tactical pause: a held ability ran while time was held");
            float drift = (mover.transform.position - start).magnitude;
            if (drift > 0.01f) Debug.LogError("RTS tactical pause: a unit moved " + drift + " while time was held");
            if (gm.state != GameState.Playing) Debug.LogError("RTS tactical pause: left play (state " + gm.state + ")");
            gm.ChangeSpeed(-1);
            if (Time.timeScale != 0f) Debug.LogError("RTS tactical pause: changing speed released the hold");
            gm.ToggleTacticalPause();
            if (ran != 1) Debug.LogError("RTS tactical pause: the held ability ran " + ran + " times on release, not once");
            if (cancelled != 0) Debug.LogError("RTS tactical pause: a held ability ran after its caster was given another order");
            if (gm.HoldUntilResume("Check", null, () => null)) Debug.LogError("RTS tactical pause: an ability was held while time was running");
            if (!Mathf.Approximately(Time.timeScale, 0.5f)) Debug.LogError("RTS tactical pause: slow motion is " + Time.timeScale + ", not 0.5");
            yield return new WaitForSecondsRealtime(1.5f);
            float moved = mover != null && mover.alive ? (mover.transform.position - start).magnitude : -1f;
            if (moved >= 0f && moved < 0.05f) Debug.LogError("RTS tactical pause: the order given while paused never ran");
            gm.ChangeSpeed(1);
            if (!Mathf.Approximately(Time.timeScale, 1f)) Debug.LogError("RTS tactical pause: full speed is " + Time.timeScale);
            Debug.Log("RTS tactical pause: checked (held ability ran " + ran + ", held still " + drift.ToString("0.000") + ", then moved " + moved.ToString("0.00") + ")");
            Time.timeScale = speed;
        }

        /// <summary>The select-by-type buttons: the row lists the player's combat types and a press selects all of one.</summary>
        void TypeButtonCheck()
        {
            var w = World.I;
            if (w == null) return;
            var defs = new List<UnitDef>();
            foreach (var u in w.units) if (u != null && u.alive && u.owner == w.local) defs.Add(u.def);
            var row = UnitTypeRow.Build(defs, 4);
            if (row.Count == 0) { Debug.Log("RTS type buttons: no combat units to check"); return; }
            InputController.I.SelectAllOfType(row[0].def);
            int want = Mathf.Min(60, w.units.FindAll(u => u != null && u.alive && u.owner == w.local && u.def == row[0].def).Count);   // Select keeps 60 at most
            if (w.selection.Count != want) Debug.LogError("RTS type buttons: selected " + w.selection.Count + " of " + want + " " + row[0].def.name);
            Debug.Log("RTS type buttons: checked (" + row.Count + " types, " + want + " " + row[0].def.name + ")");
        }

        // ---------- AI-vs-AI ----------

        /// <summary>Settings for one headless AI-vs-AI match.</summary>
        public struct AIMatch
        {
            public Difficulty p0, p1;
            public int faction0, faction1, seed;
            public float timeLimit, step;
            public float trace;   // log a short state line every this many game seconds (0: off)
            public PerturbKind perturb;
            public List<MatchEvent> events;          // forced events (mutators), or null
            public Personality? personality0, personality1;
            public RivalDef rival0, rival1;   // rival commanders (null: the classic AI)
            public bool feel;                 // apply DifficultyFeel to both sides (ML phase 4)
            public bool brain;                // record both AIs' decisions (H1 brain log) and log an "RTS aitest brain:" line
            public bool fights;               // log an "RTS aitest fight:" line per engagement (FightLog)
            public List<TuningOverrides.Override> tuning;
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
                faction0 = Arg("-rts-faction") != null ? SelfPlaySetup.ClampFaction(int.Parse(Arg("-rts-faction"))) : 0,
                seed = Arg("-rts-seed") != null ? int.Parse(Arg("-rts-seed")) : 1,
                timeLimit = float.Parse(Arg("-rts-aitest"), inv),
                step = Arg("-rts-step") != null ? float.Parse(Arg("-rts-step"), inv) : 1f / 30f,
                trace = Arg("-rts-trace") != null ? float.Parse(Arg("-rts-trace"), inv) : 0f,
            };
            m.faction1 = Arg("-rts-faction1") != null ? SelfPlaySetup.ClampFaction(int.Parse(Arg("-rts-faction1"))) : SelfPlaySetup.DefaultOpponent(m.faction0);
            DefUndo tuningUndo = null;
            string optionError = null;
            try
            {
                m.perturb = PerturbKinds.Parse(Arg("-rts-perturb"));
                m.events = Arg("-rts-events") != null ? MatchEvents.Parse(Arg("-rts-events")) : null;
                if (Arg("-rts-personality0") != null) m.personality0 = Personality.TryParse(Arg("-rts-personality0"), out var q0) ? q0 : throw new System.ArgumentException("bad -rts-personality0");
                if (Arg("-rts-personality1") != null) m.personality1 = Personality.TryParse(Arg("-rts-personality1"), out var q1) ? q1 : throw new System.ArgumentException("bad -rts-personality1");
                m.rival0 = Rivals.ById(Arg("-rts-rival0"));
                m.rival1 = Rivals.ById(Arg("-rts-rival1"));
                m.feel = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-rts-feel") >= 0;
                m.brain = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-rts-brain") >= 0;
                m.fights = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-rts-fights") >= 0;
                if (Arg("-rts-tuning") != null)
                {
                    m.tuning = TuningOverrides.Parse(System.IO.File.ReadAllText(Arg("-rts-tuning")));
                    TuningOverrides.Validate(m.tuning);
                    tuningUndo = TuningOverrides.ApplyToDefs(m.tuning);
                    // rival0.* / rival1.* change a copy of that seat's rival, so a rival can play a tuned copy of itself
                    m.rival0 = TuningOverrides.ApplyToRival(m.rival0, 0, m.tuning);
                    m.rival1 = TuningOverrides.ApplyToRival(m.rival1, 1, m.tuning);
                    Debug.Log("RTS aitest tuning: " + string.Join("; ", m.tuning));
                }
            }
            catch (System.Exception e) { optionError = e.Message; }
            if (optionError != null)
            {
                // a bad option must never quietly run the untuned game
                Debug.Log("RTS aitest error: " + optionError);
                Application.Quit(2);
                yield break;
            }
            int matches = Arg("-rts-matches") != null ? Mathf.Max(1, int.Parse(Arg("-rts-matches"))) : 1;
            Scenarios.MirrorStarts = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-rts-mirror-starts") >= 0;
            if (Scenarios.MirrorStarts) Debug.Log("RTS aitest: mirrored starts (slot 0 in the far corner)");
            Application.logMessageReceived += CountExceptions;
            for (int i = 0; i < matches; i++)
            {
                var mi = m;
                mi.seed = m.seed + i;
                (mi.faction0, mi.faction1) = SelfPlaySetup.Sides(m.faction0, m.faction1, i);
                yield return RunAIMatch(mi);
            }
            Application.logMessageReceived -= CountExceptions;
            Scenarios.MirrorStarts = false;
            tuningUndo?.Restore();
            Application.Quit();
        }

        /// <summary>-rts-tuning-catalog FILE: every tunable key and its value, one "key=value" per line.</summary>
        static bool WriteTuningCatalog()
        {
            var path = Arg("-rts-tuning-catalog");
            if (path == null) return false;
            System.IO.File.WriteAllLines(path, TuningOverrides.Catalog());
            Debug.Log("RTS tuning catalog: wrote " + path);
            Application.Quit();
            return true;
        }

        /// <summary>-rts-rival-catalog FILE: every rival's tunable numbers, one "rival.id.field=value" per line.</summary>
        static bool WriteRivalCatalog()
        {
            var path = Arg("-rts-rival-catalog");
            if (path == null) return false;
            System.IO.File.WriteAllLines(path, TuningOverrides.RivalCatalog());
            Debug.Log("RTS rival catalog: wrote " + path);
            Application.Quit();
            return true;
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
            bool fog = gm.fogEnabled; var diff = gm.difficulty; int fac = gm.factionIndex, fac1 = gm.enemyFactionIndex;
            exceptions = 0;
            // the fixed step must already be in force for the frame the match starts in (the new world's LateUpdate runs in it)
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            Time.timeScale = 1f;
            Time.captureDeltaTime = m.step;
            yield return null;
            World.Seed = m.seed; World.SeedFixed = true;
            Random.InitState(m.seed);
            var v = MatchVariation.Sample(m.perturb, m.seed);
            if (m.events != null) { v.events.Clear(); v.events.AddRange(m.events); }
            if (m.personality0.HasValue) v.personality[0] = m.personality0.Value;
            if (m.personality1.HasValue) v.personality[1] = m.personality1.Value;
            // stat jitter changes the shared definitions: on before the world is built, off once the match is over
            var jitterUndo = v.Has(PerturbKind.Jitter) ? StatJitter.Apply(Factions.All, v.JitterStream(), 0.05f) : null;
            MatchVariation.Current = v;
            gm.scenario = ScenarioId.Skirmish;
            gm.factionIndex = m.faction0; gm.enemyFactionIndex = m.faction1;
            gm.difficulty = m.p1;
            gm.fogEnabled = false;   // fog is the human's display; both slots are AIs and see through their own vision
            gm.StartGame();
            var w = World.I;
            w.local.isHuman = false; // slot 0 sees by the same rules as slot 1
            MatchVariation.Current = null;
            var prof1 = MatchProfile(m.p1, 1, m, v);
            var prof0 = MatchProfile(m.p0, 0, m, v);
            if (m.feel) Debug.Log("RTS aitest feel: seed=" + m.seed + " p0 " + FeelLine(prof0) + " | p1 " + FeelLine(prof1));
            gm.ai = new AIController(w, gm.enemy, w.local, prof1, m.seed, v.noise[1]);
            gm.localAI = new AIController(w, w.local, gm.enemy, prof0, m.seed, v.noise[0]);
            gm.ai.brain.Enabled = gm.localAI.brain.Enabled = m.brain;
            int nextEvent = 0;
            float realStart = Time.realtimeSinceStartup;
            float nextTrace = m.trace > 0f ? m.trace : float.MaxValue;
            // snapshots at 5 and 10 minutes, for the self-play report (how fast each side builds up)
            string at5 = "", at10 = "";
            int peak0 = 0, peak1 = 0;   // most combat units each side had alive or queued (the phone army cap)
            var fun = new FunMeter();   // who led over time, for the fun proxies in the report
            var fights = m.fights ? new FightLog() : null;   // each engagement, for fitting the fight predictor
            while (gm.state == GameState.Playing && w.elapsed < m.timeLimit)
            {
                peak0 = Mathf.Max(peak0, w.local.armyCount); peak1 = Mathf.Max(peak1, gm.enemy.armyCount);
                fun.NoteLosses(w.elapsed, w.local.unitsLost + gm.enemy.unitsLost);
                if (fun.Due(w.elapsed)) fun.Sample(w.elapsed, Score(w, w.local), Score(w, gm.enemy), ArmyPower(w, w.local), ArmyPower(w, gm.enemy));
                if (fights != null && fights.Due(w.elapsed))
                    foreach (var f in fights.Sample(w.elapsed, FightUnits(w, w.local, gm.enemy), FightTurrets(w, w.local, gm.enemy)))
                        Debug.Log("RTS aitest fight: " + f.Line(m.seed));
                if (at5.Length == 0 && w.elapsed >= 300f) at5 = " | at5 p0 " + Snap(w, w.local) + " p1 " + Snap(w, gm.enemy);
                if (at10.Length == 0 && w.elapsed >= 600f) at10 = " | at10 p0 " + Snap(w, w.local) + " p1 " + Snap(w, gm.enemy);
                while (nextEvent < v.events.Count && w.elapsed >= v.events[nextEvent].time) MatchEvents.Fire(w, v.events[nextEvent++], w.local, gm.enemy);
                if (w.elapsed >= nextTrace)
                {
                    nextTrace += m.trace;
                    Debug.Log("RTS aitest trace: seed=" + m.seed + " t=" + w.elapsed.ToString("0") + " | p0 " + Brief(w, gm.localAI) + " | p1 " + Brief(w, gm.ai));
                }
                yield return null;
            }
            Time.captureDeltaTime = 0f;
            fun.NoteLosses(w.elapsed, w.local.unitsLost + gm.enemy.unitsLost);   // a first loss in the last frame still counts
            string winner, reason;
            if (gm.state == GameState.Ended) { winner = gm.won ? "p0" : "p1"; reason = "destroyed"; }
            else
            {
                reason = "timeout";
                float s0 = Score(w, w.local), s1 = Score(w, gm.enemy);
                winner = s0 > s1 * 1.1f ? "p0" : s1 > s0 * 1.1f ? "p1" : "draw";
            }
            Debug.Log("RTS aitest result: seed=" + m.seed + " winner=" + winner + " reason=" + reason + " time=" + w.elapsed.ToString("0.0") +
                      " exceptions=" + exceptions + " | p0 " + Side(w, gm.localAI, m.p0) + " | p1 " + Side(w, gm.ai, m.p1) + at5 + at10 +
                      (m.perturb != PerturbKind.None || m.events != null || m.personality0.HasValue || m.personality1.HasValue ? " | var " + v.Describe() : ""));
            Debug.Log("RTS aitest fun: seed=" + m.seed + " " + fun.Summarise(winner, w.elapsed));
            if (fights != null)
            {
                // one last sample, so deaths since the previous one (a wipe in the final half-second) are seen, then close the rest
                var last = FightUnits(w, w.local, gm.enemy);
                foreach (var f in fights.Sample(w.elapsed, last, FightTurrets(w, w.local, gm.enemy))) Debug.Log("RTS aitest fight: " + f.Line(m.seed));
                foreach (var f in fights.Flush(w.elapsed, last)) Debug.Log("RTS aitest fight: " + f.Line(m.seed));
            }
            if (gm.surge != null) Debug.Log("RTS aitest surge: seed=" + m.seed + " " + gm.surge.node.Summary());
            if (m.brain) Debug.Log("RTS aitest brain: seed=" + m.seed + " p0 " + gm.localAI.brain.Summary() + " | p1 " + gm.ai.brain.Summary());
            Debug.Log("RTS aitest army: seed=" + m.seed + " size=" + gm.armySize.ToString().ToLowerInvariant() + " cap=" + w.local.armyCap + " peak0=" + peak0 + " peak1=" + peak1);
            if (w.local.armyCap > 0 && (peak0 > w.local.armyCap || peak1 > gm.enemy.armyCap))
                Debug.LogError("RTS aitest army: a side went over the army cap (" + peak0 + ", " + peak1 + " > " + w.local.armyCap + ")");
            Debug.Log("RTS aitest timing: seed=" + m.seed + " real=" + (Time.realtimeSinceStartup - realStart).ToString("0.0") + "s");
            gm.QuitToMenu();
            jitterUndo?.Restore();
            gm.fogEnabled = fog; gm.difficulty = diff; gm.factionIndex = fac; gm.enemyFactionIndex = fac1;
            yield return null;
        }

        /// <summary>
        /// One slot's profile for a self-play match: difficulty, its feel (with -rts-feel; a rival's own settings win over it), the rival (if any), shared tuning (ai.*), the opening and
        /// the personality, then this slot's own lines (slotN.*) last, so an exploit build or a head-to-head tweak plays as
        /// written. The rival goes first so tuned values win over its settings. A tuned greed applies to the classic AI at
        /// the end (a rival's greed is its own dial, set in Rivals.cs).
        /// </summary>
        static AIProfile MatchProfile(Difficulty d, int slot, AIMatch m, MatchVariation v)
        {
            var p = AIProfile.For(d);
            if (m.feel) DifficultyFeel.For(d).Apply(p);
            (slot == 0 ? m.rival0 : m.rival1)?.Apply(p);
            if (m.tuning != null) TuningOverrides.ApplyToProfile(p, slot, m.tuning, TuningScope.Shared);
            BuildOrderPool.Apply(p, v.buildOrder[slot]);
            v.personality[slot].Apply(p);
            if (m.tuning != null) TuningOverrides.ApplyToProfile(p, slot, m.tuning, TuningScope.Slot);
            if (p.rival == null && p.greed != 0f) AIKnobs.ApplyGreed(p, p.greed);
            return p;
        }

        /// <summary>The feel knobs a profile ends up with, after the rival and tuning (what the match really plays).</summary>
        static string FeelLine(AIProfile p)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            return "delay=" + p.reactionDelay.ToString("0.#", inv) + " mistakes=" + p.mistakeRate.ToString("0.##", inv) +
                   " adapt=" + (p.counterPick ? p.adaptDelay.ToString("0", inv) : "n/a") + " scout=" + p.scoutTime.ToString("0", inv);
        }

        static string Brief(World w, AIController ai)
        {
            var p = ai.Owner;
            var t = new ArmyTally();
            int workers = 0;
            foreach (var u in w.units) if (u.owner == p && u.alive) { if (u.IsWorker) workers++; else t.Add(u.def, u.hp); }
            return "supply=" + p.supplyUsed + " workers=" + workers + " army=" + t.count + " power=" + t.power.ToString("0") +
                   " ore=" + p.ore.ToString("0") + " flux=" + p.flux.ToString("0") + " plan=" + ai.stats.plan +
                   (ai.stats.lastLaunch.Length > 0 ? " last=" + ai.stats.lastLaunch.Replace(' ', '_') : "");
        }

        /// <summary>Every living fighting unit of both slots, for FightLog (hurt in the last FightLog.HotFor seconds: hot).</summary>
        static List<FightLog.Combatant> FightUnits(World w, Player p0, Player p1)
        {
            var list = new List<FightLog.Combatant>();
            foreach (var u in w.units)
            {
                if (u == null || !u.alive || u.IsWorker) continue;
                int side = u.owner == p0 ? 0 : u.owner == p1 ? 1 : -1;
                if (side < 0) continue;
                list.Add(new FightLog.Combatant { id = u.uid, side = side, x = u.Pos.x, z = u.Pos.z, power = CombatMath.Power(u.def, u.hp),
                                                  hot = w.elapsed - u.lastDamagedTime < FightLog.HotFor });
            }
            return list;
        }

        static List<FightLog.Turret> FightTurrets(World w, Player p0, Player p1)
        {
            var list = new List<FightLog.Turret>();
            foreach (var b in w.buildings)
            {
                if (b == null || !b.alive || !b.complete || !b.def.IsTurret) continue;
                int side = b.owner == p0 ? 0 : b.owner == p1 ? 1 : -1;
                if (side >= 0) list.Add(new FightLog.Turret { side = side, x = b.Pos.x, z = b.Pos.z, range = b.Range });
            }
            return list;
        }

        /// <summary>Fighting power on the field: every living combat unit (ArmyTally power), no workers or structures.</summary>
        static float ArmyPower(World w, Player p)
        {
            var t = new ArmyTally();
            foreach (var u in w.units) if (u.owner == p && u.alive && !u.IsWorker) t.Add(u.def, u.hp);
            return t.power;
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
                   " mined=" + (p.oreGathered + p.fluxGathered).ToString("0") + " salvaged=" + p.salvaged.ToString("0") + " debris=" + p.oreFromDebris.ToString("0") + " mix=" + Mix(p) + " researched=" + p.WeaponLevel + "/" + p.ArmorLevel + " keystones=" + (p.keystones.Count > 0 ? string.Join(",", p.keystones) : "none") + " " + ai.stats;
        }

        /// <summary>Units trained by type, e.g. "picket:22,rigger:30" (sorted by id so lines compare).</summary>
        static string Mix(Player p)
        {
            var keys = new List<string>(p.builtByType.Keys);
            keys.Sort(System.StringComparer.Ordinal);
            var sb = new System.Text.StringBuilder();
            foreach (var k in keys) { if (sb.Length > 0) sb.Append(','); sb.Append(k).Append(':').Append(p.builtByType[k]); }
            return sb.Length > 0 ? sb.ToString() : "none";
        }

        /// <summary>Supply, workers and army power at a moment in the match.</summary>
        static string Snap(World w, Player p)
        {
            var t = new ArmyTally();
            int workers = 0;
            foreach (var u in w.units) if (u.owner == p && u.alive) { if (u.IsWorker) workers++; else t.Add(u.def, u.hp); }
            return "supply=" + p.supplyUsed + ",workers=" + workers + ",army=" + t.count + ",power=" + t.power.ToString("0");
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
            int unitsAtStart = World.I.units.Count;
            yield return new WaitForSecondsRealtime(2f);
            PerfMonitor.I.StartRecording();
            yield return new WaitForSecondsRealtime(5f);
            if (shotPath != null) yield return ShotRoutine(shotPath);
            yield return new WaitForSecondsRealtime(7f);
            Debug.Log("RTS stress test (" + perSide + " per side, " + Screen.width + "x" + Screen.height + ", " + QualityTier.Current + "): " + PerfMonitor.I.StopRecording() +
                      "; units at start " + unitsAtStart + ", at end " + World.I.units.Count + "\nRTS stress counters: " + PerfMonitor.I.CounterSummary());
            Application.Quit();
        }

        // ---------- Ability and research check ----------

        readonly System.Collections.Generic.List<string> abilityFailures = new System.Collections.Generic.List<string>();
        readonly System.Collections.Generic.List<Entity> testSpawns = new System.Collections.Generic.List<Entity>();
        int abilityChecks;

        void Expect(bool ok, string what)
        {
            abilityChecks++;
            if (ok) return;
            abilityFailures.Add(what);
            Debug.LogError("RTS ability test FAILED: " + what);
        }

        Unit TestUnit(UnitDef def, Player p, Vector3 pos)
        {
            var w = World.I;
            var cell = w.grid.WorldToCell(pos);
            if (w.grid.IsBlocked(cell)) pos = MapGrid.CellCenter(w.grid.NearestFree(cell, 8));
            var u = w.SpawnUnit(def, p, pos);
            u.SetVisible(true);
            testSpawns.Add(u);
            w.RefreshVisionNow();   // computer players see by their own vision; let them see the new unit at once
            return u;
        }

        void ClearTestSpawns()
        {
            foreach (var e in testSpawns)
            {
                if (e == null || !e.alive) continue;
                if (e is Building b) b.CancelResearch();
                e.alive = false;
                World.I.Remove(e);
                Destroy(e.gameObject);
            }
            testSpawns.Clear();
        }

        /// <summary>
        /// Headless check of every ability and both research lines for every faction: a Compact-Drift skirmish, then a
        /// Seamkin-Compact one for the Seamkin. The computer opponent is switched off so it doesn't re-order the test units.
        /// Logs "RTS ability test: passed ..." or errors, then quits.
        /// </summary>
        IEnumerator AbilityTest(float speed)
        {
            var gm = GameManager.I;
            int abilitiesOk = 0;
            var tested = new HashSet<FactionDef>();
            var research = new List<string>();
            foreach (var (f0, f1) in new[] { (0, 1), (2, 0) })
            {
                gm.fogEnabled = false;
                gm.scenario = ScenarioId.Skirmish;
                gm.factionIndex = f0; gm.enemyFactionIndex = f1;
                gm.StartGame();
                yield return new WaitForSecondsRealtime(0.5f);
                gm.ai = null;
                Time.timeScale = speed;
                var w = World.I;
                Vector3 c = new Vector3(w.width * 0.5f, 0f, w.height * 0.28f);
                CameraRig.I.JumpTo(c);
                foreach (var p in new[] { w.local, gm.enemy })
                {
                    if (!tested.Add(p.faction)) continue;
                    var other = p == w.local ? gm.enemy : w.local;
                    foreach (var def in p.faction.units.Values)
                    {
                        p.ore += 1000; p.flux += 1000;
                        int before = abilityFailures.Count;
                        yield return TestAbility(def, p, other, c);
                        ClearTestSpawns();
                        if (abilityFailures.Count == before) abilitiesOk++;
                        yield return new WaitForSeconds(0.2f);
                    }
                    yield return TestResearch(p, c);
                    ClearTestSpawns();
                    research.Add(p.faction.name + " weapons " + p.WeaponLevel + " armour " + p.ArmorLevel);
                    yield return TestSignature(p, c);   // Gate Anchors and Moorings (Phasing is an ability, checked above)
                    ClearTestSpawns();
                }
                Time.timeScale = 1f;
                gm.QuitToMenu();
                yield return null;
            }
            Expect(tested.Count == Factions.All.Length, "every faction tested (" + tested.Count + ")");
            string summary = abilitiesOk + " abilities ok, " + abilityChecks + " checks, " + abilityFailures.Count + " failed; research: " + string.Join(", ", research);
            if (abilityFailures.Count == 0) Debug.Log("RTS ability test: passed; " + summary);
            else Debug.LogError("RTS ability test: FAILED; " + summary + "\n  " + string.Join("\n  ", abilityFailures));
            Application.Quit();
        }

        IEnumerator TestAbility(UnitDef def, Player p, Player other, Vector3 c)
        {
            var a = def.ability;
            string tag = p.faction.name + " " + def.name + " " + (a != null ? a.name : "(none)");
            Expect(a != null, tag + ": has an ability");
            if (a == null) yield break;
            var u = TestUnit(def, p, c);
            var enemyHeavy = other.faction.Unit(other.faction.Building(other.faction.foundry).trains[0]);
            string why;
            switch (a.kind)
            {
                case AbilityKind.Overclock:
                {
                    float hp0 = u.hp;
                    Expect(u.TryUseAbility(out why), tag + ": use (" + why + ")");
                    Expect(u.Overclocked && u.hp < hp0, tag + ": overclocked and paid health");
                    Expect(!u.TryUseAbility(out why) && why != null && why.StartsWith("Recharging"), tag + ": second use blocked by recharge (" + why + ")");
                    yield return new WaitForSeconds(a.duration + 0.5f);
                    Expect(!u.Overclocked, tag + ": wears off");
                    break;
                }
                case AbilityKind.Dash:
                {
                    Vector3 from = u.Pos;
                    Expect(u.TryUseAbility(u.Pos + new Vector3(a.range + 3f, 0f, 0f), out why), tag + ": use (" + why + ")");
                    yield return new WaitForSeconds(a.duration + 0.3f);
                    Expect(Unit.Dist2D(from, u.Pos) >= 2f, tag + ": travelled " + Unit.Dist2D(from, u.Pos).ToString("0.0"));
                    Expect(u.AbilityCooldownLeft > 0f, tag + ": recharging after use");
                    break;
                }
                case AbilityKind.Phase:
                {
                    // an enemy heavy is already shooting at it; phasing takes it out of reach until it re-emerges out of range
                    var t = TestUnit(enemyHeavy, other, u.Pos + new Vector3(u.radius + 2.5f, 0f, 0f));
                    t.HoldPosition();
                    u.HoldPosition();
                    yield return new WaitForSeconds(0.6f);
                    var to = u.Pos + new Vector3(-(a.range - 1f), 0f, 0f);
                    Expect(u.TryUseAbility(to, out why), tag + ": use (" + why + ")");
                    Expect(u.Phased && !u.Targetable, tag + ": in the Seam");
                    u.HoldPosition();   // an order given in the Seam waits: it holds where it re-emerges
                    Expect(!World.I.IsValidTarget(t, u) && World.I.FindNearestEnemy(t, 20f) != u, tag + ": enemies can't target it");
                    float hp0 = u.hp;
                    yield return new WaitForSeconds(a.duration * 0.6f);
                    Expect(u.Phased && Mathf.Approximately(u.hp, hp0), tag + ": unhurt while phased (" + hp0 + " -> " + u.hp + ")");
                    yield return new WaitForSeconds(a.duration * 0.4f + 0.5f);
                    Expect(!u.Phased && u.Targetable, tag + ": re-emerged");
                    Expect(Unit.Dist2D(u.Pos, to) < 1.5f, tag + ": re-emerged where it was sent (" + Unit.Dist2D(u.Pos, to).ToString("0.0") + " away)");
                    Expect(u.AbilityCooldownLeft > 0f && !u.TryUseAbility(to, out why) && why != null && why.StartsWith("Recharging"), tag + ": recharging after use (" + why + ")");
                    break;
                }
                case AbilityKind.Anchor:
                {
                    Expect(u.TryUseAbility(out why), tag + ": anchor (" + why + ")");
                    Expect(u.Anchored && u.Range > def.range, tag + ": anchored with range " + u.Range);
                    // an enemy beyond normal range but inside anchored range gets shot
                    var t = TestUnit(enemyHeavy, other, u.Pos + new Vector3(def.range + 2f + u.radius, 0f, 0f));
                    t.HoldPosition();
                    float hp0 = t.hp;
                    Vector3 pos0 = u.Pos;
                    u.MoveTo(u.Pos + new Vector3(-6f, 0f, 0f));
                    yield return new WaitForSeconds(a.duration + def.cooldown * a.multiplier * 2f + 0.5f);
                    Expect(t.hp < hp0 || !t.alive, tag + ": hit a target beyond normal range");
                    Expect(Unit.Dist2D(pos0, u.Pos) < 0.3f, tag + ": stayed put while anchored");
                    yield return new WaitForSeconds(a.cooldown);
                    Expect(u.TryUseAbility(out why) && !u.Anchored, tag + ": unanchor (" + why + ")");
                    if (t.alive) t.Die();

                    // anchored with an Attack order on something far away: holds, fires at what is in range, isn't shoved
                    yield return new WaitForSeconds(a.cooldown + 0.1f);
                    Expect(u.TryUseAbility(out why) && u.Anchored, tag + ": re-anchor (" + why + ")");
                    var far = TestUnit(enemyHeavy, other, u.Pos + new Vector3(0f, 0f, 14f));
                    far.HoldPosition();
                    var near = TestUnit(enemyHeavy, other, u.Pos + new Vector3(-(def.range + 2f + u.radius), 0f, 0f));
                    near.HoldPosition();
                    var walker = TestUnit(p.faction.Unit(p.faction.Building(p.faction.barracks).trains[0]), p, u.Pos + new Vector3(0f, 0f, -3f));
                    walker.MoveTo(u.Pos + new Vector3(0f, 0f, 3f));
                    float nearHp = near.hp;
                    Vector3 pos1 = u.Pos;
                    u.Attack(far);
                    yield return new WaitForSeconds(a.duration + def.cooldown * a.multiplier * 2f + 0.5f);
                    Expect(u.order == OrderType.Hold, tag + ": far Attack order became Hold (" + u.order + ")");
                    Expect(near.hp < nearHp || !near.alive, tag + ": fired at the enemy in range instead");
                    Expect(Unit.Dist2D(pos1, u.Pos) < 0.3f, tag + ": not moved or shoved (" + Unit.Dist2D(pos1, u.Pos).ToString("0.00") + ")");
                    u.Stop();
                    yield return new WaitForSeconds(0.5f);
                    Expect(u.order == OrderType.Hold && u.Anchored && Unit.Dist2D(pos1, u.Pos) < 0.3f, tag + ": Stop leaves it anchored on Hold");
                    break;
                }
                case AbilityKind.Volley:
                {
                    // starts out of range so the unit has to walk in first
                    var t = TestUnit(enemyHeavy, other, u.Pos + new Vector3(a.range + 3f, 0f, 0f));
                    // the target is out of the caster's own sight: a friendly spotter beside it lets computer-side casters see it
                    TestUnit(p.faction.WorkerDef, p, t.Pos + new Vector3(0f, 0f, 2f));
                    t.HoldPosition();
                    float hp0 = t.hp;
                    Expect(u.TryUseAbility(t, out why), tag + ": order (" + why + ")");
                    float until = Time.time + 6f;
                    while (u.abilityUses == 0 && Time.time < until) yield return null;
                    Expect(u.abilityUses == 1, tag + ": fired after walking into range");
                    Expect(t.Slowed && t.hp < hp0, tag + ": target slowed and hurt");
                    break;
                }
                case AbilityKind.Pounce:
                {
                    var t = TestUnit(enemyHeavy, other, u.Pos + new Vector3(a.range - 1f, 0f, 0f));
                    t.HoldPosition();
                    float hp0 = t.hp;
                    Expect(u.TryUseAbility(t, out why), tag + ": use (" + why + ")");
                    yield return new WaitForSeconds(a.duration + 0.3f);
                    Expect(t.EdgeDistance(u.Pos) - u.radius < 1.5f, tag + ": landed next to the target");
                    Expect(t.hp < hp0, tag + ": target hurt");
                    // a target that gets away mid-leap isn't hit: the pounce lands where it was
                    var u2 = TestUnit(def, p, c + new Vector3(-8f, 0f, 6f));
                    var t2 = TestUnit(enemyHeavy, other, u2.Pos + new Vector3(a.range - 1f, 0f, 0f));
                    t2.HoldPosition();
                    float hp2 = t2.hp;
                    Expect(u2.TryUseAbility(t2, out why) && u2.Leaping, tag + ": second pouncer leaps (" + why + ")");
                    t2.transform.position += new Vector3(0f, 0f, 6f);
                    yield return new WaitForSeconds(a.duration + 0.05f);
                    Expect(!u2.Leaping, tag + ": second leap finished");
                    Expect(Mathf.Approximately(t2.hp, hp2), tag + ": a target that moved away isn't hurt by the landing (" + hp2 + " -> " + t2.hp + ")");
                    break;
                }
                case AbilityKind.Stomp:
                {
                    var t1 = TestUnit(enemyHeavy, other, u.Pos + new Vector3(u.radius + 1f, 0f, 0f));
                    var t2 = TestUnit(other.faction.WorkerDef, other, u.Pos + new Vector3(-u.radius - 1f, 0f, 0.5f));
                    float h1 = t1.hp, h2 = t2.hp;
                    Expect(u.TryUseAbility(out why), tag + ": use (" + why + ")");
                    Expect(t1.Stunned && (t2.Stunned || !t2.alive), tag + ": nearby enemies stunned");
                    Expect(t1.hp < h1 && (!t2.alive || t2.hp < h2), tag + ": nearby enemies hurt");
                    yield return new WaitForSeconds(a.duration + 0.3f);
                    Expect(!t1.alive || !t1.Stunned, tag + ": stun wears off");
                    // pressing it with several selected uses one of them, not all
                    var s1 = TestUnit(def, p, c + new Vector3(-8f, 0f, -6f));
                    var s2 = TestUnit(def, p, c + new Vector3(-5f, 0f, -6f));
                    Expect(AbilityOrders.UseInstant(new System.Collections.Generic.List<Unit> { s1, s2 }, a) == null, tag + ": group press");
                    Expect(s1.abilityUses + s2.abilityUses == 1, tag + ": one caster per press (" + (s1.abilityUses + s2.abilityUses) + ")");
                    break;
                }
                case AbilityKind.Overhaul:
                case AbilityKind.Rally:
                case AbilityKind.Swell:
                {
                    // support units: an area boost on friendly units near it, this one included
                    var f = TestUnit(p.faction.Unit(p.faction.Building(p.faction.barracks).trains[0]), p, u.Pos + new Vector3(2f, 0f, 0f));
                    f.HoldPosition();
                    f.hp = f.maxHp * 0.5f;
                    float hp0 = f.hp;
                    if (a.kind == AbilityKind.Swell && !u.InField)
                    {
                        Expect(!u.TryUseAbility(out why) && why == "Only inside a field", tag + ": refused outside a field (" + why + ")");
                        break;
                    }
                    Expect(u.TryUseAbility(out why), tag + ": use (" + why + ")");
                    if (a.kind == AbilityKind.Rally) Expect(f.SupportSpeedFactor > 1f, tag + ": friends move faster");
                    if (a.kind == AbilityKind.Swell) Expect(f.SupportFireFactor < 1f, tag + ": friends fire faster");
                    yield return new WaitForSeconds(1f);
                    if (a.kind == AbilityKind.Overhaul) Expect(f.hp > hp0, tag + ": friends mended (" + hp0 + " -> " + f.hp + ")");
                    Expect(!u.TryUseAbility(out why) && why != null && why.StartsWith("Recharging"), tag + ": recharging after use (" + why + ")");
                    break;
                }
                case AbilityKind.Repair:
                case AbilityKind.Mend:
                {
                    var f = TestUnit(p.faction.Unit(p.faction.Building(p.faction.foundry).trains[0]), p, u.Pos + new Vector3(3f, 0f, 0f));
                    f.HoldPosition();
                    f.hp = f.maxHp * 0.4f;
                    float hp0 = f.hp;
                    Expect(!u.TryUseAbility(u, out why), tag + ": can't target itself");
                    Expect(u.TryUseAbility(f, out why), tag + ": use (" + why + ")");
                    yield return new WaitForSeconds(Mathf.Max(a.duration, 0.5f) + 1f);
                    Expect(u.abilityUses == 1, tag + ": used once");
                    Expect(f.hp >= hp0 + a.amount * 0.9f, tag + ": healed " + (f.hp - hp0).ToString("0"));

                    // two healers, two allies out of range: the second order goes to the healer that isn't already walking
                    var heavy = p.faction.Unit(p.faction.Building(p.faction.foundry).trains[0]);
                    var h1 = TestUnit(def, p, c + new Vector3(0f, 0f, -6f));
                    var h2 = TestUnit(def, p, c + new Vector3(0f, 0f, -9f));
                    var g1 = TestUnit(heavy, p, c + new Vector3(-6f, 0f, 4f));
                    var g2 = TestUnit(heavy, p, c + new Vector3(6f, 0f, 4f));
                    g1.HoldPosition(); g2.HoldPosition();
                    g1.hp = g1.maxHp * 0.4f; g2.hp = g2.maxHp * 0.4f;
                    var healers = new System.Collections.Generic.List<Unit> { h1, h2 };
                    Expect(AbilityOrders.UseOn(healers, a, g1) == null, tag + ": first group order");
                    Expect(AbilityOrders.UseOn(healers, a, g2) == null, tag + ": second group order");
                    float until2 = Time.time + 10f;
                    while (h1.abilityUses + h2.abilityUses < 2 && Time.time < until2) yield return null;
                    Expect(h1.abilityUses == 1 && h2.abilityUses == 1, tag + ": each healer took one ally (" + h1.abilityUses + ", " + h2.abilityUses + ")");
                    break;
                }
            }
        }

        IEnumerator TestResearch(Player p, Vector3 c)
        {
            var w = World.I;
            string tag = p.faction.name + " research";
            var bdef = p.faction.Building(p.faction.researchAt);
            Building b = null;
            var c0 = w.grid.WorldToCell(c + new Vector3(0f, 0f, -12f));
            for (int r = 0; r < 12 && b == null; r++)
                for (int dx = -r; dx <= r && b == null; dx++)
                    for (int dz = -r; dz <= r && b == null; dz++)
                    {
                        var cell = new Vector2Int(c0.x + dx, c0.y + dz);
                        if (w.grid.IsRectFree(cell.x, cell.y, bdef.size, bdef.size)) b = w.SpawnBuilding(bdef, p, cell, true);
                    }
            Expect(b != null, tag + ": placed a " + bdef.name);
            if (b == null) yield break;
            testSpawns.Add(b);
            var unitDef = p.faction.Unit(p.faction.Building(p.faction.barracks).trains[0]);
            var u = TestUnit(unitDef, p, c);
            p.ore += 5000; p.flux += 5000;
            string why;

            var steps = new[] { UpgradeType.Weapons, UpgradeType.Armor, UpgradeType.Weapons };
            foreach (var t in steps)
            {
                int level = p.Level(t);
                float ore0 = p.ore;
                Expect(b.TryResearch(t, out why), tag + ": start " + t + " " + (level + 1) + " (" + why + ")");
                Expect(p.ore < ore0, tag + ": paid for " + t);
                var otherLine = t == UpgradeType.Weapons ? UpgradeType.Armor : UpgradeType.Weapons;
                Expect(!b.CanResearch(otherLine, out why) && why == "Already researching here", tag + ": one research at a time (" + why + ")");
                float until = Time.time + 120f;
                while (b.Researching && Time.time < until) yield return null;
                Expect(p.Level(t) == level + 1, tag + ": " + t + " reached " + p.Level(t));
            }
            yield return null;
            Expect(Mathf.Approximately(u.Damage, unitDef.damage + 2 * unitDef.weaponBonus), tag + ": " + unitDef.name + " damage " + u.Damage);
            Expect(Mathf.Approximately(u.armor, unitDef.armor + p.faction.armor.perLevel), tag + ": " + unitDef.name + " armour " + u.armor);
            Expect(!b.CanResearch(UpgradeType.Weapons, out why) && why == "Fully upgraded", tag + ": weapons capped (" + why + ")");
            // a new unit gets the upgrades too
            var fresh = TestUnit(unitDef, p, c + new Vector3(1.5f, 0f, 0f));
            Expect(Mathf.Approximately(fresh.armor, unitDef.armor + p.faction.armor.perLevel), tag + ": new unit armour " + fresh.armor);
            // cancelling refunds in full
            float oreBefore = p.ore, fluxBefore = p.flux;
            Expect(b.TryResearch(UpgradeType.Armor, out why), tag + ": start armour 2 (" + why + ")");
            b.CancelResearch();
            Expect(Mathf.Approximately(p.ore, oreBefore) && Mathf.Approximately(p.flux, fluxBefore) && !b.Researching && !p.researching[(int)UpgradeType.Armor], tag + ": cancel refunds");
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
                    foreach (var id in b.trains) if (f.Unit(id).CanFight) pool.Add(f.Unit(id));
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
                        for (int k = 0; k < (f.Unit(id).CanFight ? 3 : 0); k++)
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
#endif

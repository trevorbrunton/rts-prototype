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
    ///   -rts-start mission1|2|3       start a campaign mission straight away
    ///   -rts-campaigntest             play each campaign mission to victory by script, check unlocks, log PASS/FAIL, quit
    ///   -rts-savetest                 save, clear, load and compare a skirmish and a campaign mission, log PASS/FAIL, quit
    ///   -rts-campaignshots DIR        save screenshots of the campaign screens into DIR, then quit
    /// The campaign hooks use a temporary save folder, never the player's own saves.
    /// </summary>
    public partial class DevHooks : MonoBehaviour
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
            if (start == null && shots == null && quit == null && stress == null && Arg("-rts-touch") == null && !CampaignHooksRequested()) { Destroy(this); yield break; }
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
            if (CampaignHooksRequested()) { yield return RunCampaignHooks(); yield break; }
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
                if (start.StartsWith("mission")) { UseTempSaves(); gm.StartMission(int.Parse(start.Substring(7)) - 1); }
                else
                {
                    gm.scenario = start == "holdout" ? ScenarioId.Holdout : ScenarioId.Skirmish;
                    gm.StartGame();
                }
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

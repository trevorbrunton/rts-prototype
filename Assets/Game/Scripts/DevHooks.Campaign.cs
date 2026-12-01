using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace RTS
{
    /// <summary>
    /// The campaign and save tests' save folders, one per process ("rts-devhooks-saves-PID" in temporaryCachePath, with
    /// an owner file holding the process's start time). Each run deletes its own on exit and, at start, those whose
    /// process is confirmed gone: no process has the PID, or the PID now belongs to a process started at another time.
    /// A folder whose owner can't be confirmed gone is kept, however long it has been idle.
    /// </summary>
    public static class TempSaveFolders
    {
        public const string Prefix = "rts-devhooks-saves-";
        public const string OwnerFile = "owner.txt";
        /// <summary>From ProcessStartTicks: the process is running but its start time can't be read.</summary>
        public const long StartUnknown = 0;
        /// <summary>Start times read this close together are the same process.</summary>
        const long SameStart = System.TimeSpan.TicksPerSecond;

        /// <summary>
        /// One of our test folders, not ours, whose process is confirmed gone. <paramref name="processStart"/>: a PID's
        /// start time in UTC ticks, null if no such process, StartUnknown if it can't be read. <paramref name="recorded"/>:
        /// the start time in the folder's owner file (null: none).
        /// </summary>
        public static bool IsStale(string folderName, int myPid, System.Func<int, long?> processStart, long? recorded)
        {
            if (!folderName.StartsWith(Prefix, System.StringComparison.Ordinal)) return false;
            if (!int.TryParse(folderName.Substring(Prefix.Length), out int pid) || pid == myPid) return false;
            long? start = processStart(pid);
            if (start == null) return true;                                     // no such process
            if (recorded == null || start.Value == StartUnknown) return false;  // can't tell: keep it
            return System.Math.Abs(start.Value - recorded.Value) > SameStart;    // the PID was reused
        }

        /// <summary>Deletes the stale test folders under root; returns how many went.</summary>
        public static int Prune(string root, int myPid, System.Func<int, long?> processStart)
        {
            if (!Directory.Exists(root)) return 0;
            int removed = 0;
            foreach (var dir in Directory.GetDirectories(root, Prefix + "*"))
                if (IsStale(Path.GetFileName(dir), myPid, processStart, ReadOwner(dir)) && Delete(dir)) removed++;
            return removed;
        }

        /// <summary>Creates the folder and records its owner's start time (nothing recorded when that is unknown).</summary>
        public static void Claim(string dir, long startTicks)
        {
            Directory.CreateDirectory(dir);
            if (startTicks != StartUnknown) File.WriteAllText(Path.Combine(dir, OwnerFile), startTicks.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        /// <summary>The owner start time recorded in the folder, or null.</summary>
        public static long? ReadOwner(string dir)
        {
            try
            {
                string f = Path.Combine(dir, OwnerFile);
                if (File.Exists(f) && long.TryParse(File.ReadAllText(f).Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out long t)) return t;
            }
            catch (System.Exception) { }   // unreadable: treated as no record, so the folder is kept unless its PID is gone
            return null;
        }

        public static bool Delete(string dir)
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); return true; }
            catch (System.Exception e) { Debug.LogWarning("RTS: could not remove " + dir + ": " + e.Message); return false; }
        }

        /// <summary>A process's start time in UTC ticks; null when there is no such process, StartUnknown when it can't be read.</summary>
        public static long? ProcessStartTicks(int pid)
        {
            System.Diagnostics.Process p;
            try { p = System.Diagnostics.Process.GetProcessById(pid); }
            catch (System.ArgumentException) { return null; }   // no such process
            catch (System.Exception) { return StartUnknown; }
            using (p)
            {
                try { return p.HasExited ? (long?)null : p.StartTime.ToUniversalTime().Ticks; }
                catch (System.Exception) { return StartUnknown; }
            }
        }
    }

    /// <summary>
    /// Headless checks for the campaign and saving (see the flags in DevHooks.cs). Each logs one
    /// "RTS campaign test: PASS" / "RTS save test: PASS" line, or Debug.LogError lines starting with FAIL, then quits.
    /// </summary>
    public partial class DevHooks
    {
        static bool Flag(string name) => System.Array.IndexOf(System.Environment.GetCommandLineArgs(), name) >= 0;

        static bool CampaignHooksRequested() => Flag("-rts-campaigntest") || Flag("-rts-savetest") || Arg("-rts-campaignshots") != null;

        /// <summary>Points the save slot and progress file at a fresh temporary folder.</summary>
        static void UseTempSaves()
        {
            // one folder per process: every build of the game shares temporaryCachePath, and test runs from other checkouts
            // (or parallel runs) must never see or delete each other's saves
            int pid = System.Diagnostics.Process.GetCurrentProcess().Id;
            TempSaveFolders.Prune(Application.temporaryCachePath, pid, TempSaveFolders.ProcessStartTicks);
            string dir = Path.Combine(Application.temporaryCachePath, TempSaveFolders.Prefix + pid);
            TempSaveFolders.Delete(dir);
            TempSaveFolders.Claim(dir, TempSaveFolders.ProcessStartTicks(pid) ?? TempSaveFolders.StartUnknown);
            Application.quitting += () => TempSaveFolders.Delete(dir);
            SaveStore.Directory = dir;
            GameManager.I.ReloadProgress();
        }

        IEnumerator RunCampaignHooks()
        {
            UseTempSaves();
            yield return null;
            if (Flag("-rts-campaigntest")) yield return CampaignTest();
            if (Flag("-rts-savetest")) yield return SaveTest();
            var shots = Arg("-rts-campaignshots");
            if (shots != null) yield return CampaignShots(shots);
            Application.Quit();
        }

        // ---------- helpers ----------

        int failures;

        void Check(bool ok, string what)
        {
            if (ok) return;
            failures++;
            Debug.LogError("FAIL: " + what);
        }

        static Building PlaceNear(BuildingDef def, Player p, Vector3 near)
        {
            var cell = FreeCellNear(def, near);
            return cell.HasValue ? World.I.SpawnBuilding(def, p, cell.Value, true) : null;
        }

        static Vector2Int? FreeCellNear(BuildingDef def, Vector3 near)
        {
            var w = World.I;
            var c = w.grid.WorldToCell(near);
            for (int r = 0; r < 20; r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        var cell = new Vector2Int(c.x + dx, c.y + dy);
                        if (cell.x < 1 || cell.y < 1 || cell.x + def.size > w.width - 1 || cell.y + def.size > w.height - 1) continue;
                        if (w.grid.IsRectFree(cell.x, cell.y, def.size, def.size)) return cell;
                    }
            return null;
        }

        static void KillEnemyUnits(System.Predicate<Unit> which = null)
        {
            var w = World.I;
            foreach (var u in w.units.ToArray())
                if (u.owner != w.local && u.alive && (which == null || which(u))) u.Die();
        }

        static IEnumerator WaitForEnd(float realSeconds)
        {
            float t = Time.realtimeSinceStartup + realSeconds;
            while (GameManager.I.state != GameState.Ended && Time.realtimeSinceStartup < t) yield return null;
        }

        // ---------- driving each mission ----------

        /// <summary>
        /// Meets every Landfall condition at once; the tracker then completes them in order. First checks that a soldier
        /// standing on the survey marker doesn't count: the objective asks for a Rigger.
        /// </summary>
        IEnumerator DriveLandfall()
        {
            var w = World.I; var me = w.local; var f = me.faction;
            var riggers = w.units.FindAll(u => u.owner == me && u.IsWorker);
            InputController.I.Select(riggers[0]);
            var soldier = w.SpawnUnit(f.Unit("trooper"), me, Scenarios.LandfallBeacon);
            soldier.HoldPosition();
            yield return new WaitForSecondsRealtime(0.5f);
            var m = GameManager.I.mission;
            Check(m.tracker.StateOf("select") == ObjectiveState.Done, "Landfall: selecting a Rigger completes the first objective");
            Check(m.tracker.StateOf("beacon") == ObjectiveState.Active, "Landfall: a Trooper on the survey marker doesn't complete the Rigger objective (" + m.tracker.StateOf("beacon") + ")");
            soldier.Die();
            riggers[0].Stop();
            riggers[0].transform.position = Scenarios.LandfallBeacon;
            me.oreGathered += 100; me.fluxGathered += 20;
            PlaceNear(f.Building(f.supply), me, new Vector3(24, 0, 20));
            PlaceNear(f.Building(f.barracks), me, new Vector3(26, 0, 12));
            for (int i = 0; i < 3; i++) w.SpawnUnit(f.Unit("trooper"), me, new Vector3(22 + i, 0, 24));
        }

        IEnumerator DriveHoldTheLine()
        {
            var gm = GameManager.I; var w = World.I; var me = w.local; var f = me.faction;
            var group = InputController.I.groups[0];
            group.Clear();
            foreach (var u in w.units) if (u.owner == me && !u.IsWorker) group.Add(u);
            // a turret back at the camp isn't "near the gate"
            var homeTurret = PlaceNear(f.Building(f.turret), me, new Vector3(20, 0, 18));
            yield return new WaitForSecondsRealtime(0.5f);
            Check(gm.mission.tracker.StateOf("group") == ObjectiveState.Done, "Hold the Line: control group objective done");
            Check(homeTurret != null && Unit.Dist2D(homeTurret.Center, Scenarios.HoldGate) > Scenarios.SentryRadius, "Hold the Line: test turret placed at the camp");
            Check(gm.mission.tracker.StateOf("sentry") == ObjectiveState.Active, "Hold the Line: a turret at the camp doesn't complete the gate sentry objective (" + gm.mission.tracker.StateOf("sentry") + ")");
            PlaceNear(f.Building(f.turret), me, Scenarios.HoldGate + new Vector3(4, 0, 4));
            float until = Time.realtimeSinceStartup + 60f;
            while (!gm.waves.Finished && Time.realtimeSinceStartup < until)
            {
                if (gm.waves.wave < gm.waves.totalWaves && gm.waves.TimeToNext > 1f) gm.waves.nextWaveAt = w.elapsed + 0.5f;
                yield return new WaitForSecondsRealtime(0.3f);
                KillEnemyUnits(u => gm.waves.IsWaveUnit(u));
            }
            Check(gm.waves.Finished, "Hold the Line: all three raids came and were beaten");
            Check(gm.state == GameState.Playing, "Hold the Line: still playing before the nest falls");
            foreach (var b in w.buildings.ToArray()) if (b.owner == gm.enemy) b.Die();
        }

        IEnumerator DriveFirstLight()
        {
            var gm = GameManager.I; var w = World.I; var me = w.local;
            KillEnemyUnits(u => Unit.Dist2D(u.Pos, Scenarios.CoreCenter) < 12f);
            int k = 0;
            foreach (var u in w.units)
            {
                if (u.owner != me || u.IsWorker || k >= 4) continue;
                u.transform.position = Scenarios.CoreCenter + new Vector3(k - 1.5f, 0, 0);
                u.HoldPosition();
                k++;
            }
            float until = Time.realtimeSinceStartup + 90f;
            while (gm.state == GameState.Playing && Time.realtimeSinceStartup < until)
            {
                KillEnemyUnits(u => Unit.Dist2D(u.Pos, Scenarios.CoreCenter) < 16f);
                yield return new WaitForSecondsRealtime(0.25f);
            }
        }

        static string ObjectiveStates(MissionDirector m)
        {
            var parts = new List<string>();
            foreach (var o in m.tracker.Snapshot()) parts.Add(o.id + ":" + o.state);
            return string.Join(",", parts);
        }

        // ---------- the campaign test ----------

        IEnumerator CampaignTest()
        {
            var gm = GameManager.I;
            failures = 0;
            gm.scenario = ScenarioId.Holdout;    // the menu's own choice, which the campaign must not overwrite
            Check(gm.Progress.IsUnlocked(0) && !gm.Progress.IsUnlocked(1), "fresh progress: only mission 1 open");
            // a locked mission is refused (as after a failed progress write, when Continue must not start the next one)
            Check(!gm.StartMission(1) && gm.state == GameState.Menu && gm.mission == null, "a locked mission doesn't start");
            yield return FailedProgressWriteThenContinue();
            for (int i = 0; i < CampaignDefs.Missions.Count; i++)
            {
                Check(gm.Progress.IsUnlocked(i), "mission " + (i + 1) + " unlocked before playing it");
                gm.StartMission(i);
                Time.timeScale = 6f;
                yield return new WaitForSecondsRealtime(0.5f);
                Check(gm.mission != null && gm.mission.index == i, "mission " + (i + 1) + " director running");
                Check(gm.SaveCurrentGame(out _) && SaveStore.HasSave, "mission " + (i + 1) + " saved mid-mission");
                if (i == 0) yield return DriveLandfall();
                else if (i == 1) yield return DriveHoldTheLine();
                else yield return DriveFirstLight();
                yield return WaitForEnd(30f);
                Check(gm.state == GameState.Ended && gm.won, "mission " + (i + 1) + " (" + CampaignDefs.Missions[i].title + ") won; state " + gm.state + ", objectives " +
                      (gm.mission != null ? ObjectiveStates(gm.mission) : "none"));
                Check(gm.Progress.IsCompleted(i), "mission " + (i + 1) + " recorded as completed");
                Check(!SaveStore.HasSave, "mission " + (i + 1) + ": its save slot is cleared after the win");
                if (i + 1 < CampaignDefs.Missions.Count) Check(gm.Progress.IsUnlocked(i + 1), "mission " + (i + 2) + " unlocked after a win");
                Debug.Log("RTS campaign test: mission " + (i + 1) + " ended " + (gm.won ? "in victory" : "in defeat") + " at game time " + World.I.elapsed.ToString("0"));
                yield return new WaitForSecondsRealtime(0.5f);
                gm.QuitToMenu();
                yield return null;
            }
            Check(gm.scenario == ScenarioId.Holdout, "back in the menu the scenario choice is Holdout again, not " + gm.scenario);
            gm.ReloadProgress();   // read it back from disk
            Check(gm.Progress.CampaignComplete, "progress file says the campaign is complete");
            Check(gm.Progress.HasBonus(2), "First Light bonus recorded");
            Check(gm.Progress.BestTime(0) > 0f, "best time recorded");
            Debug.Log(failures == 0 ? "RTS campaign test: PASS" : "RTS campaign test: FAIL (" + failures + " checks)");
            if (failures > 0) Debug.LogError("RTS campaign test: FAIL");
        }

        /// <summary>
        /// Win mission 1 while the progress write fails, then press Continue on the debrief: mission 2 must not start
        /// (mission select instead), progress must still show it locked, and the mission 1 save must be kept unchanged.
        /// </summary>
        IEnumerator FailedProgressWriteThenContinue()
        {
            var gm = GameManager.I;
            Check(gm.StartMission(0), "failed-write case: mission 1 starts");
            Time.timeScale = 6f;
            yield return new WaitForSecondsRealtime(0.5f);
            gm.Pause();
            Check(gm.SaveCurrentGame(out _), "failed-write case: mission 1 saved mid-mission");
            gm.Resume();
            string saved = File.Exists(SaveStore.SavePath) ? File.ReadAllText(SaveStore.SavePath) : null;
            SaveStore.FailProgressWritesForTest = true;
            yield return DriveLandfall();
            yield return WaitForEnd(30f);
            Check(gm.state == GameState.Ended && gm.won, "failed-write case: mission 1 won");
            Check(!gm.Progress.IsCompleted(0) && !gm.Progress.IsUnlocked(1), "failed-write case: progress unchanged, mission 2 still locked");
            Check(saved != null && File.Exists(SaveStore.SavePath) && File.ReadAllText(SaveStore.SavePath) == saved, "failed-write case: the mission 1 save is kept unchanged");
            HUD.DebriefContinue();
            yield return null;
            Check(gm.state == GameState.Menu && World.I == null, "failed-write case: Continue doesn't start mission 2 (state " + gm.state + ")");
            Check(HUD.MenuPage == HUD.MenuScreen.Campaign, "failed-write case: Continue lands on mission select, not " + HUD.MenuPage);
            Check(!gm.Progress.IsUnlocked(1), "failed-write case: mission 2 still locked after Continue");
            Check(File.Exists(SaveStore.SavePath) && File.ReadAllText(SaveStore.SavePath) == saved, "failed-write case: the save is still unchanged after Continue");
            SaveStore.FailProgressWritesForTest = false;
            SaveStore.DeleteSave();
            HUD.ShowMainMenu();
        }

        // ---------- the save test ----------

        struct Counts
        {
            public int units, buildings, resources, waveUnits, wave, explored, queued;
            public float elapsed, ore, flux, hp;
            public string objectives, sample, upgrades;
        }

        static Counts Count()
        {
            var gm = GameManager.I; var w = World.I;
            var c = new Counts { elapsed = w.elapsed, ore = w.local.ore, flux = w.local.flux, objectives = gm.mission != null ? ObjectiveStates(gm.mission) : "" };
            // research in progress is refunded in the save, so count its cost as ore and flux in hand
            foreach (var b in w.buildings)
                if (b.alive && b.Researching && b.owner == w.local) { UpgradeRules.Cost(b.research, b.ResearchLevel, out int ro, out int rf, out _); c.ore += ro; c.flux += rf; }
            var up = new System.Text.StringBuilder();
            foreach (var p in w.players) up.Append(p.id).Append(':').Append(p.WeaponLevel).Append('/').Append(p.ArmorLevel).Append(' ');
            c.upgrades = up.ToString();
            foreach (var u in w.units) if (u.alive) { c.units++; c.hp += u.hp; }
            foreach (var b in w.buildings) if (b.alive) { c.buildings++; c.hp += b.hp; c.queued += b.queue.Count; }
            foreach (var r in w.resources) if (!r.depleted) c.resources++;
            if (gm.waves != null) { c.waveUnits = gm.waves.Remaining; c.wave = gm.waves.wave; }
            foreach (var m in w.fog.ExploredMask()) c.explored += m;
            // per-entity values, sorted so the order of the lists doesn't matter
            var rows = new List<string>();
            foreach (var u in w.units) if (u.alive) rows.Add("u " + u.def.id + " " + u.owner.id + " " + u.Pos.x.ToString("0.0") + "," + u.Pos.z.ToString("0.0") + " " + u.hp.ToString("0.0") + " " + u.carry);
            foreach (var b in w.buildings) if (b.alive) rows.Add("b " + b.def.id + " " + b.owner.id + " " + b.cell + " " + b.hp.ToString("0.0") + " " + b.complete + " " + b.progress.ToString("0.00"));
            foreach (var r in w.resources) if (!r.depleted) rows.Add("r " + r.type + " " + r.cell + " " + r.amount);
            rows.Sort(System.StringComparer.Ordinal);
            c.sample = string.Join("; ", rows);
            return c;
        }

        IEnumerator SaveRoundTrip(string label, System.Action start, System.Action stage)
        {
            var gm = GameManager.I;
            start();
            Time.timeScale = 4f;
            yield return new WaitForSecondsRealtime(4f);
            stage?.Invoke();
            Time.timeScale = 4f;
            yield return new WaitForSecondsRealtime(2f);
            gm.Pause();
            var before = Count();
            Check(gm.SaveCurrentGame(out var msg), label + ": save written (" + msg + ")");
            gm.QuitToMenu();
            yield return null;
            Check(World.I == null, label + ": world cleared");
            Check(gm.ContinueSavedGame(out msg), label + ": save loaded (" + msg + ")");
            gm.Pause();
            var after = Count();
            Check(before.units == after.units, label + ": units " + before.units + " vs " + after.units);
            Check(before.buildings == after.buildings, label + ": structures " + before.buildings + " vs " + after.buildings);
            Check(before.resources == after.resources, label + ": resource nodes " + before.resources + " vs " + after.resources);
            Check(Mathf.Abs(before.elapsed - after.elapsed) < 0.05f, label + ": game time " + before.elapsed + " vs " + after.elapsed);
            Check(Mathf.Abs(before.ore - after.ore) < 0.5f, label + ": ore " + before.ore + " vs " + after.ore);
            Check(Mathf.Abs(before.flux - after.flux) < 0.5f, label + ": flux " + before.flux + " vs " + after.flux);
            Check(Mathf.Abs(before.hp - after.hp) < 1f, label + ": total hit points " + before.hp + " vs " + after.hp);
            Check(before.queued == after.queued, label + ": production queues " + before.queued + " vs " + after.queued);
            Check(before.upgrades == after.upgrades, label + ": upgrade levels " + before.upgrades + " vs " + after.upgrades);
            Check(before.wave == after.wave && before.waveUnits == after.waveUnits, label + ": waves " + before.wave + "/" + before.waveUnits + " vs " + after.wave + "/" + after.waveUnits);
            Check(before.objectives == after.objectives, label + ": objectives " + before.objectives + " vs " + after.objectives);
            Check(before.sample == after.sample, label + ": per-entity type, owner, position, hp and progress match" + FirstDifference(before.sample, after.sample));
            Check(after.explored >= before.explored, label + ": explored cells " + before.explored + " vs " + after.explored);
            Debug.Log("RTS save test: " + label + ": " + after.units + " units, " + after.buildings + " structures, " + after.resources + " nodes, game time " + after.elapsed.ToString("0.0") + ", explored " + after.explored);
            // keep playing a little to make sure the restored match runs
            gm.Resume();
            Time.timeScale = 4f;
            yield return new WaitForSecondsRealtime(3f);
            Check(gm.state == GameState.Playing || gm.state == GameState.Ended, label + ": restored match runs");
            gm.QuitToMenu();
            yield return null;
        }

        /// <summary>
        /// A skirmish AI that lost its last complete HQ but kept workers, ore and flux is saved and loaded; the
        /// controller made fresh for the restored match must go on to rebuild (review 4753898482).
        /// </summary>
        IEnumerator RestoredAIRebuilds()
        {
            const string label = "restored AI rebuild";
            var gm = GameManager.I;
            gm.scenario = ScenarioId.Skirmish;
            gm.StartGame();
            Time.timeScale = 4f;
            yield return new WaitForSecondsRealtime(2f);
            gm.Pause();
            var w = World.I; var foe = gm.enemy;
            var f = foe.faction; var hqDef = f.Building(f.hq);
            var hq = w.MainBase(foe);
            Check(hq != null, label + ": the AI has an HQ to lose");
            if (hq == null) { gm.QuitToMenu(); yield return null; yield break; }
            // another structure keeps the AI in the match; enough ore and flux to pay for a new HQ
            var depot = PlaceNear(f.Building(f.supply), foe, hq.Center + new Vector3(-7f, 0f, -7f));
            Check(depot != null, label + ": room for a structure that keeps the AI in the match");
            foe.ore += hqDef.ore + 200; foe.flux += hqDef.flux + 200;
            foreach (var b in w.buildings.ToArray())
                if (b.alive && b.owner == foe && b.def == hqDef) b.Die();
            yield return null;
            Check(w.MainBase(foe) == null, label + ": no complete HQ left");
            int workers = 0;
            foreach (var u in w.units) if (u.alive && u.owner == foe && u.IsWorker) workers++;
            Check(workers > 0, label + ": the AI kept workers (" + workers + ")");
            Check(gm.SaveCurrentGame(out var msg), label + ": save written (" + msg + ")");
            gm.QuitToMenu();
            yield return null;
            Check(gm.ContinueSavedGame(out msg), label + ": save loaded (" + msg + ")");
            if (World.I == null || gm.ai == null) { Check(false, label + ": restored match has an AI"); gm.QuitToMenu(); yield return null; yield break; }
            w = World.I; foe = gm.enemy;
            Check(w.MainBase(foe) == null && foe.ore >= hqDef.ore && foe.flux >= hqDef.flux, label + ": restored without an HQ, able to pay for one");
            gm.Resume();
            Time.timeScale = 4f;
            bool rebuilding = false;
            for (float waited = 0f; waited < 6f && !rebuilding; waited += 0.25f)
            {
                yield return new WaitForSecondsRealtime(0.25f);
                if (World.I == null) break;
                foreach (var b in World.I.buildings) if (b.alive && b.owner == foe && b.def == hqDef) { rebuilding = true; break; }
                rebuilding |= gm.ai.stats.rebuilds > 0;
            }
            Check(rebuilding, label + ": the restored AI places a new HQ or sends a builder to (plan " + (gm.ai != null ? gm.ai.stats.plan : "none") + ")");
            Debug.Log("RTS save test: " + label + ": " + (rebuilding ? "rebuild started" : "no rebuild") + ", plan " + (gm.ai != null ? gm.ai.stats.plan : "none"));
            gm.QuitToMenu();
            yield return null;
        }

        static string FirstDifference(string a, string b)
        {
            var x = a.Split(';'); var y = b.Split(';');
            for (int i = 0; i < Mathf.Min(x.Length, y.Length); i++) if (x[i] != y[i]) return " (first difference: " + x[i].Trim() + " vs " + y[i].Trim() + ")";
            return x.Length == y.Length ? "" : " (different counts)";
        }

        IEnumerator SaveTest()
        {
            var gm = GameManager.I;
            failures = 0;
            // missions 2 and 3 must be unlocked for their saves to load
            gm.Progress.RecordVictory(0, 600f, false);
            gm.Progress.RecordVictory(1, 600f, false);
            yield return SaveRoundTrip("skirmish", () => { gm.scenario = ScenarioId.Skirmish; gm.StartGame(); }, () =>
            {
                // a queue and a structure under construction so both kinds get saved
                var w = World.I; var hq = w.MainBase(w.local);
                w.local.ore += 500;
                hq.Enqueue(w.local.faction.WorkerDef, out _);
                var worker = w.units.Find(u => u.owner == w.local && u.IsWorker);
                var f = w.local.faction;
                var cell = FreeCellNear(f.Building(f.supply), hq.Center + new Vector3(6, 0, 6));
                if (cell.HasValue && !w.TryStartBuilding(worker, f.Building(f.supply), cell.Value, out var why)) Debug.Log("RTS save test: could not start a structure: " + why);
                // a researched level (must survive) and a research in progress (refunded in the save)
                w.local.upgradeLevel[(int)UpgradeType.Weapons] = 1;
                var labCell = FreeCellNear(f.Building(f.researchAt), hq.Center + new Vector3(-8, 0, 6));
                Check(labCell.HasValue, "skirmish: room for a research structure");
                if (labCell.HasValue)
                {
                    var lab = w.SpawnBuilding(f.Building(f.researchAt), w.local, labCell.Value, true);
                    w.local.ore += 300; w.local.flux += 300;
                    Check(lab.TryResearch(UpgradeType.Armor, out var rwhy), "skirmish: research started so its refund is checked (" + rwhy + ")");
                }
            });
            // before the mission round trips: the checks after them need the slot to hold the First Light save
            yield return RestoredAIRebuilds();
            yield return SaveRoundTrip("holdout", () => { gm.scenario = ScenarioId.Holdout; gm.StartGame(); }, () => { gm.waves.nextWaveAt = World.I.elapsed; });
            yield return SaveRoundTrip("Hold the Line", () => gm.StartMission(1), () =>
            {
                gm.waves.nextWaveAt = World.I.elapsed;
                gm.mission.tracker.Complete("group");
            });
            yield return SaveRoundTrip("First Light", () => gm.StartMission(2), null);

            // a campaign save for a mission that isn't unlocked (progress reset since) is refused.
            // Write a fresh First Light save first: the round trip above keeps playing, and a quick win there
            // (normal play is no longer seeded the same every match) would clear the slot.
            Check(gm.StartMission(2), "First Light starts for the locked-save check");
            yield return null;
            gm.Pause();
            Check(gm.SaveCurrentGame(out _), "First Light saved for the locked-save check");
            gm.QuitToMenu();
            yield return null;
            File.Delete(SaveStore.ProgressPath);
            gm.ReloadProgress();
            Check(SaveStore.HasSave && !gm.ContinueSavedGame(out var locked) && gm.state == GameState.Menu, "a save of a locked mission is refused");

            // incompatible and broken saves are refused without a crash
            var bad = new SaveGame { version = 999, scenario = "Skirmish" };
            bad.players.Add(new PlayerSave());
            SaveStore.WriteSave(bad, out _);
            Check(!gm.ContinueSavedGame(out var why) && gm.state == GameState.Menu, "a save from another version is refused");
            Debug.Log("RTS save test: version 999 refused with: " + why);
            File.WriteAllText(SaveStore.SavePath, "{\"version\":1,\"scenario\":\"Skirm");
            Check(!gm.ContinueSavedGame(out why) && gm.state == GameState.Menu, "a broken save is refused");
            Debug.Log("RTS save test: broken file refused with: " + why);
            Debug.Log(failures == 0 ? "RTS save test: PASS" : "RTS save test: FAIL (" + failures + " checks)");
            if (failures > 0) Debug.LogError("RTS save test: FAIL");
        }

        // ---------- screenshots ----------

        void CheckFits(string screen)
        {
            var overflow = HUD.I.CampaignScreenOverflow();
            Check(overflow == null, screen + " fits the safe area at " + Screen.width + "x" + Screen.height + ": " + overflow);
        }

        IEnumerator CampaignShots(string dir)
        {
            var gm = GameManager.I;
            failures = 0;
            Directory.CreateDirectory(dir);
            HUD.ShowCampaign();
            yield return new WaitForSecondsRealtime(1.5f);
            Shot(dir, "7-campaign");
            CheckFits("mission select");
            yield return new WaitForSecondsRealtime(0.5f);
            HUD.ShowBriefing(0);
            yield return new WaitForSecondsRealtime(1f);
            Shot(dir, "8-briefing");
            CheckFits("briefing");
            yield return new WaitForSecondsRealtime(0.5f);
            HUD.ShowMainMenu();
            gm.StartMission(0);
            yield return new WaitForSecondsRealtime(2f);
            var w = World.I;
            InputController.I.Select(w.units.Find(u => u.owner == w.local && u.IsWorker));
            yield return new WaitForSecondsRealtime(1.5f);
            Shot(dir, "9-mission-hint");
            yield return new WaitForSecondsRealtime(0.5f);
            Time.timeScale = 4f;
            yield return DriveLandfall();
            yield return WaitForEnd(20f);
            yield return new WaitForSecondsRealtime(1f);
            Shot(dir, "10-debrief");
            CheckFits("debrief");
            yield return new WaitForSecondsRealtime(1f);
            Debug.Log(failures == 0 ? "RTS campaign shots: PASS" : "RTS campaign shots: FAIL (" + failures + " checks)");
        }
    }
}

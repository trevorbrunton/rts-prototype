#if DEBUG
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
            if (!int.TryParse(folderName.Substring(Prefix.Length), out int pid) || pid <= 0 || pid == myPid) return false;
            long? start = processStart(pid);
            if (start == null) return true;                                     // no such process
            if (recorded == null || recorded <= 0 || recorded > System.DateTime.MaxValue.Ticks || start.Value == StartUnknown) return false;  // can't tell: keep it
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
            // a full-game entitlement kept in memory: checks never read or change the player's own
            Entitlements.Source = new StubEntitlements(new MemoryEntitlements(Entitlement.Full));
        }

        /// <summary>An entitlement store that lives only for this run.</summary>
        sealed class MemoryEntitlements : IEntitlementStore
        {
            readonly System.Collections.Generic.Dictionary<string, int> values = new System.Collections.Generic.Dictionary<string, int>();
            public MemoryEntitlements(Entitlement start) { values["entitlement"] = (int)start; }
            public int Get(string key, int fallback) => values.TryGetValue(key, out var v) ? v : fallback;
            public void Set(string key, int value) => values[key] = value;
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
            var soldier = w.SpawnUnit(f.Unit("picket"), me, Scenarios.LandfallBeacon);
            soldier.HoldPosition();
            yield return new WaitForSecondsRealtime(0.5f);
            var m = GameManager.I.mission;
            Check(m.tracker.StateOf("select") == ObjectiveState.Done, "Landfall: selecting a Rigger completes the first objective");
            Check(m.tracker.StateOf("beacon") == ObjectiveState.Active, "Landfall: a Picket on the survey marker doesn't complete the Rigger objective (" + m.tracker.StateOf("beacon") + ")");
            soldier.Die();
            riggers[0].Stop();
            riggers[0].transform.position = Scenarios.LandfallBeacon;
            me.oreGathered += 100; me.fluxGathered += 20;
            PlaceNear(f.Building(f.supply), me, new Vector3(24, 0, 20));
            PlaceNear(f.Building(f.barracks), me, new Vector3(26, 0, 12));
            for (int i = 0; i < 3; i++) w.SpawnUnit(f.Unit("picket"), me, new Vector3(22 + i, 0, 24));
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
            // Gate Anchors: one alone isn't a link; a finished pair is, and a soldier walking through completes the lesson
            var anchorDef = f.Building(f.gate);
            var homeAnchor = PlaceNear(anchorDef, me, new Vector3(20, 0, 28));
            yield return new WaitForSecondsRealtime(0.5f);
            Check(gm.mission.tracker.StateOf("sentry") == ObjectiveState.Done, "Hold the Line: a Redoubt by the gate completes the sentry objective");
            Check(gm.mission.tracker.StateOf("anchors") == ObjectiveState.Active, "Hold the Line: one Gate Anchor isn't a linked pair (" + gm.mission.tracker.StateOf("anchors") + ")");
            var gateAnchor = PlaceNear(anchorDef, me, Scenarios.HoldGate + new Vector3(-5, 0, -5));
            yield return new WaitForSecondsRealtime(0.5f);
            Check(homeAnchor != null && gateAnchor != null && gm.mission.tracker.StateOf("anchors") == ObjectiveState.Done, "Hold the Line: two finished Gate Anchors link (" + gm.mission.tracker.StateOf("anchors") + ")");
            var walker = w.units.Find(u => u.alive && u.owner == me && !u.IsWorker);
            if (walker != null && homeAnchor != null) walker.Transit(homeAnchor);
            float through = Time.realtimeSinceStartup + 20f;
            while (gm.mission.tracker.StateOf("transit") != ObjectiveState.Done && Time.realtimeSinceStartup < through) yield return null;
            Check(gm.mission.tracker.StateOf("transit") == ObjectiveState.Done, "Hold the Line: a soldier sent through the anchors completes the transit objective (" + gm.mission.tracker.StateOf("transit") + ")");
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
            yield return HoldTheCore();
        }

        /// <summary>
        /// Cold Salvage (the Drift): the Mooring at home and a Berth built by the wrecks don't count; the Mooring cast off and
        /// moored by the wrecks does. Then a Drift raider breaks the camp and the salvage it pays completes the objective.
        /// </summary>
        IEnumerator DriveColdSalvage()
        {
            var gm = GameManager.I; var w = World.I; var me = w.local; var f = me.faction;
            var t = gm.mission.tracker;
            Check(t.StateOf("moor") == ObjectiveState.Active, "Cold Salvage: the Mooring at home isn't moored by the wrecks (" + t.StateOf("moor") + ")");
            // a Berth built by the wrecks never cast off: it doesn't count
            var berth = PlaceNear(f.Building(f.supply), me, Scenarios.WreckMoorSite + new Vector3(3, 0, -4));
            yield return new WaitForSecondsRealtime(0.5f);
            Check(berth != null && t.StateOf("moor") == ObjectiveState.Active, "Cold Salvage: a Berth built by the wrecks isn't a mooring (" + t.StateOf("moor") + ")");
            if (berth != null) berth.Die();
            // only the Mooring casts off now: the Slipway is refused
            var slip = w.buildings.Find(b => b.alive && b.owner == me && b.def.id == f.barracks);
            Check(slip != null && !slip.CastOff(out _) && !slip.Adrift, "Cold Salvage: the Slipway can't cast off");
            var hq = w.buildings.Find(b => b.alive && b.owner == me && b.def.id == f.hq);
            var site = hq != null ? FreeCellNear(hq.def, Scenarios.WreckMoorSite - new Vector3(2f, 0, 2f)) : null;
            string why = "no Mooring or no room";
            Check(hq != null && site.HasValue && hq.MoorAt(site.Value, out why), "Cold Salvage: the Mooring casts off for the wrecks (" + why + ")");
            float until = Time.realtimeSinceStartup + 60f;
            while (t.StateOf("moor") != ObjectiveState.Done && Time.realtimeSinceStartup < until) yield return null;
            Check(t.StateOf("moor") == ObjectiveState.Done, "Cold Salvage: mooring by the wrecks completes the Moorings objective (" + t.StateOf("moor") + ")");
            Check(t.StateOf("salvage") == ObjectiveState.Active, "Cold Salvage: salvage is next (" + t.StateOf("salvage") + ")");
            // a Drift raider really breaks the camp: units first, then structures, through the normal damage path
            var raider = w.units.Find(u => u.alive && u.owner == me && !u.IsWorker);
            Check(raider != null, "Cold Salvage: a raider to strip the camp");
            if (raider == null) yield break;
            float before = me.salvaged;
            foreach (var u in w.units.ToArray())
                if (u.alive && u.owner == gm.enemy && t.StateOf("salvage") != ObjectiveState.Done) { u.TakeDamage(u.hp + 1000f, raider); yield return new WaitForSecondsRealtime(0.3f); }
            Check(me.salvaged > before, "Cold Salvage: killing camp units pays salvage (" + before + " -> " + me.salvaged + ")");
            foreach (var b in w.buildings.ToArray())
                if (b.alive && b.owner == gm.enemy && b.def.id != gm.enemy.faction.hq && t.StateOf("salvage") != ObjectiveState.Done) { b.TakeDamage(b.hp + 1000f, raider); yield return new WaitForSecondsRealtime(0.3f); }
            Check(t.StateOf("salvage") == ObjectiveState.Done, "Cold Salvage: " + me.salvaged.ToString("0") + " ore of salvage completes the salvage objective (" + t.StateOf("salvage") + ")");
            Check(gm.state == GameState.Playing, "Cold Salvage: still playing while the camp stands");
            foreach (var b in w.buildings.ToArray()) if (b.alive && b.owner == gm.enemy) b.TakeDamage(b.hp + 1000f, raider);
        }

        /// <summary>Under Gate 3 (the Seamkin): a Sounding Post, a Purl phasing, then the core held while the song builds.</summary>
        IEnumerator DriveUnderGate3()
        {
            var gm = GameManager.I; var w = World.I; var me = w.local; var f = me.faction;
            var t = gm.mission.tracker;
            Check(t.StateOf("field") == ObjectiveState.Active, "Under Gate 3: the Sounding Post at home isn't near the core (" + t.StateOf("field") + ")");
            PlaceNear(f.Building(f.supply), me, Scenarios.CoreCenter + new Vector3(-10, 0, -10));
            yield return new WaitForSecondsRealtime(0.5f);
            Check(t.StateOf("field") == ObjectiveState.Done, "Under Gate 3: a finished Sounding Post near the core completes the field objective (" + t.StateOf("field") + ")");
            Check(t.StateOf("phase") == ObjectiveState.Active, "Under Gate 3: Phasing is next (" + t.StateOf("phase") + ")");
            var purl = w.units.Find(u => u.alive && u.owner == me && u.def.ability != null && u.def.ability.kind == AbilityKind.Phase);
            string why = "no unit that phases";
            Check(purl != null && purl.TryUseAbility(purl.Pos + new Vector3(3, 0, 3), out why), "Under Gate 3: a Purl phases (" + why + ")");
            yield return new WaitForSecondsRealtime(0.4f);
            Check(t.StateOf("phase") == ObjectiveState.Done, "Under Gate 3: phasing completes the Phasing objective (" + t.StateOf("phase") + ")");
            yield return HoldTheCore();
        }

        /// <summary>Clears the platform, puts four soldiers on it and keeps it clear until the mission ends.</summary>
        IEnumerator HoldTheCore()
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

        /// <summary>Crossed Wires 1: the Drift are a computer ally that survives a load; meet them, then hold the crossing.</summary>
        IEnumerator DriveHandshake()
        {
            var gm = GameManager.I; var w = World.I; var me = w.local;
            var ally = Scenarios.Ally(w);
            Check(ally != null && ally.faction == Factions.Drift && me.IsAlly(ally) && !me.IsEnemy(ally) && me.IsEnemy(gm.enemy) && ally.IsEnemy(gm.enemy),
                  "Handshake: the Drift are on the player's team, the Unsung against both");
            Check(gm.moreAIs.Count == 1 && gm.moreAIs[0].Owner == ally, "Handshake: a computer player runs the Drift");
            Check(gm.enemy.name == "The Unsung", "Handshake: the enemy goes by the Unsung (" + gm.enemy.name + ")");
            // a load keeps the alliance and the Drift's computer player
            Check(gm.SaveCurrentGame(out var msg), "Handshake: save: " + msg);
            gm.QuitToMenu();
            Check(gm.ContinueSavedGame(out msg), "Handshake: load: " + msg);
            yield return new WaitForSecondsRealtime(0.3f);
            w = World.I; me = w.local; ally = Scenarios.Ally(w);
            Check(ally != null && me.IsAlly(ally) && gm.moreAIs.Count == 1 && gm.moreAIs[0].Owner == ally, "Handshake: the alliance survives a load");
            Check(w.units.Exists(u => u.alive && u.owner == ally), "Handshake: the Drift's units came back");
            // meet the Drift at their landing
            var walker = w.units.Find(u => u.alive && u.owner == me && !u.IsWorker);
            if (walker != null) walker.MoveTo(Scenarios.DriftLanding);
            float by = Time.realtimeSinceStartup + 20f;
            while (gm.mission.tracker.StateOf("meet") != ObjectiveState.Done && Time.realtimeSinceStartup < by) yield return null;
            Check(gm.mission.tracker.StateOf("meet") == ObjectiveState.Done, "Handshake: a soldier at the landing completes the meeting (" + gm.mission.tracker.StateOf("meet") + ")");
            Check(!w.units.Exists(u => u.alive && u.owner == me && u.target != null && u.target.owner == ally), "Handshake: nobody of ours targets an ally");
            Check(!w.units.Exists(u => u.alive && u.owner == ally && u.target != null && u.target.owner == me), "Handshake: no Drift unit targets ours");
            float until = Time.realtimeSinceStartup + 60f;
            while (!gm.waves.Finished && Time.realtimeSinceStartup < until)
            {
                if (gm.waves.wave < gm.waves.totalWaves && gm.waves.TimeToNext > 1f) gm.waves.nextWaveAt = w.elapsed + 0.5f;
                yield return new WaitForSecondsRealtime(0.3f);
                KillEnemyUnits(u => gm.waves.IsWaveUnit(u));
            }
            Check(gm.waves.Finished, "Handshake: all four Unsung attacks came and were beaten");
            yield return new WaitForSecondsRealtime(0.5f);
            Check(gm.mission.tracker.StateOf("ally") == ObjectiveState.Done, "Handshake: the Drift Mooring stood, so the bonus is earned (" + gm.mission.tracker.StateOf("ally") + ")");
        }

        /// <summary>Crossed Wires 2 (the Drift): through the colony's lent Gate Anchors, moor by the hulls, hold through three attacks.</summary>
        IEnumerator DriveBorrowedHulls()
        {
            var gm = GameManager.I; var w = World.I; var me = w.local; var f = me.faction;
            var t = gm.mission.tracker;
            var ally = Scenarios.Ally(w);
            Check(ally != null && ally.faction == Factions.Compact && me.IsAlly(ally) && gm.moreAIs.Count == 1, "Borrowed Hulls: the Compact colony is an ally run by the computer");
            var anchors = w.buildings.FindAll(b => b.alive && b.owner == ally && b.IsGate);
            Check(anchors.Count == 2 && anchors[0].GatePartner == anchors[1], "Borrowed Hulls: the colony's two anchors are linked (" + anchors.Count + ")");
            Check(!w.buildings.Exists(b => b.owner == me && b.IsGate), "Borrowed Hulls: the Drift have no anchors of their own");
            // a Drift ship walks through the colony's anchors
            var ship = w.units.Find(u => u.alive && u.owner == me && !u.IsWorker);
            var near = anchors.Count == 2 ? (Unit.Dist2D(anchors[0].Center, ship.Pos) < Unit.Dist2D(anchors[1].Center, ship.Pos) ? anchors[0] : anchors[1]) : null;
            if (ship != null && near != null) ship.Transit(near);
            Check(ship != null && ship.order == OrderType.Transit, "Borrowed Hulls: a Drift unit takes a Transit order to an ally's anchor");
            float until = Time.realtimeSinceStartup + 30f;
            while (t.StateOf("transit") != ObjectiveState.Done && Time.realtimeSinceStartup < until) yield return null;
            Check(t.StateOf("transit") == ObjectiveState.Done, "Borrowed Hulls: going through the lent anchors completes the transit objective (" + t.StateOf("transit") + ")");
            // a load keeps the alliance and the lent anchors
            Check(gm.SaveCurrentGame(out var msg), "Borrowed Hulls: save: " + msg);
            gm.QuitToMenu();
            Check(gm.ContinueSavedGame(out msg), "Borrowed Hulls: load: " + msg);
            yield return new WaitForSecondsRealtime(0.3f);
            w = World.I; me = w.local; ally = Scenarios.Ally(w); t = gm.mission.tracker;
            Check(ally != null && me.IsAlly(ally) && w.buildings.FindAll(b => b.alive && b.owner == ally && b.IsGate).Count == 2, "Borrowed Hulls: the alliance and the lent anchors survive a load");
            var hq = w.buildings.Find(b => b.alive && b.owner == me && b.def.id == f.hq);
            var site = hq != null ? FreeCellNear(hq.def, Scenarios.WreckMoorSite - new Vector3(2f, 0, 2f)) : null;
            string why = "no Mooring or no room";
            Check(hq != null && site.HasValue && hq.MoorAt(site.Value, out why), "Borrowed Hulls: the Mooring casts off for the hulls (" + why + ")");
            until = Time.realtimeSinceStartup + 60f;
            while (t.StateOf("moor") != ObjectiveState.Done && Time.realtimeSinceStartup < until) yield return null;
            Check(t.StateOf("moor") == ObjectiveState.Done, "Borrowed Hulls: mooring by the hulls completes the Moorings objective (" + t.StateOf("moor") + ")");
            until = Time.realtimeSinceStartup + 60f;
            while (!gm.waves.Finished && Time.realtimeSinceStartup < until)
            {
                if (gm.waves.wave < gm.waves.totalWaves && gm.waves.TimeToNext > 1f) gm.waves.nextWaveAt = w.elapsed + 0.5f;
                yield return new WaitForSecondsRealtime(0.3f);
                KillEnemyUnits(u => gm.waves.IsWaveUnit(u));
            }
            Check(gm.waves.Finished, "Borrowed Hulls: all three Unsung attacks came and were beaten");
        }

        /// <summary>Crossed Wires 3: both allies against a real Unsung base; the posts first, then the Quietfold.</summary>
        IEnumerator DriveCrossedWires()
        {
            var gm = GameManager.I; var w = World.I; var me = w.local;
            var t = gm.mission.tracker;
            var ally = Scenarios.Ally(w);
            Check(ally != null && me.IsAlly(ally) && gm.ai != null && gm.ai.Owner == gm.enemy && gm.moreAIs.Count == 1, "Crossed Wires: an Unsung computer player against two allies");
            Check(Scenarios.UnsungPostsStanding(w, gm.enemy) == 3 && Scenarios.UnsungHoldStands(w, gm.enemy), "Crossed Wires: three posts ring a standing Quietfold");
            // a load brings back both computer players: the Unsung against us, the Drift beside us
            Check(gm.SaveCurrentGame(out var msg), "Crossed Wires: save: " + msg);
            gm.QuitToMenu();
            Check(gm.ContinueSavedGame(out msg), "Crossed Wires: load: " + msg);
            yield return new WaitForSecondsRealtime(0.3f);
            w = World.I; me = w.local; t = gm.mission.tracker; ally = Scenarios.Ally(w);
            Check(ally != null && me.IsAlly(ally) && gm.ai != null && gm.ai.Owner == gm.enemy && gm.moreAIs.Count == 1 && gm.moreAIs[0].Owner == ally,
                  "Crossed Wires: both computer players survive a load");
            Check(Scenarios.UnsungPostsStanding(w, gm.enemy) == 3, "Crossed Wires: the posts survive a load");
            var hitter = w.units.Find(u => u.alive && u.owner == me && !u.IsWorker);
            Check(hitter != null, "Crossed Wires: a soldier to do the breaking");
            if (hitter == null) yield break;
            // the fold falling first doesn't skip the posts: they come first
            foreach (var b in w.buildings.ToArray())
                if (b.alive && b.owner == gm.enemy && b.def.id == gm.enemy.faction.supply && t.StateOf("posts") != ObjectiveState.Done)
                { b.TakeDamage(b.hp + 1000f, hitter); yield return new WaitForSecondsRealtime(0.3f); }
            yield return new WaitForSecondsRealtime(0.5f);
            Check(t.StateOf("posts") == ObjectiveState.Done, "Crossed Wires: breaking the three posts completes the first objective (" + t.StateOf("posts") + ", " + Scenarios.UnsungPostsStanding(w, gm.enemy) + " standing)");
            Check(gm.state == GameState.Playing, "Crossed Wires: still playing while the fold stands");
            foreach (var b in w.buildings.ToArray())
                if (b.alive && b.owner == gm.enemy && b.def.id == gm.enemy.faction.hq) b.TakeDamage(b.hp + 1000f, hitter);
            yield return new WaitForSecondsRealtime(0.5f);
            Check(t.StateOf("stronghold") == ObjectiveState.Done, "Crossed Wires: the Quietfold down completes the mission (" + t.StateOf("stronghold") + ")");
        }

        /// <summary>Losing every structure ends the mission in defeat with its own line, and records nothing.</summary>
        IEnumerator LoseCheck(int i)
        {
            var gm = GameManager.I;
            var def = CampaignDefs.Missions[i];
            bool started = gm.StartMission(i);
            Check(started, def.title + ": starts for the defeat check");
            if (!started) yield break;
            Time.timeScale = 6f;
            yield return new WaitForSecondsRealtime(0.5f);
            var w = World.I;
            Check(w.local.faction == def.PlayerFaction && gm.enemy.faction == def.EnemyFaction,
                def.title + ": played as " + def.playerFaction + " against " + def.enemyFaction + " (got " + w.local.faction.id + " against " + gm.enemy.faction.id + ")");
            Check(gm.mission != null && gm.mission.tracker.Current != null, def.title + ": objectives registered");
            foreach (var b in w.buildings.ToArray()) if (b.owner == w.local) b.Die();
            yield return WaitForEnd(20f);
            Check(gm.state == GameState.Ended && !gm.won, def.title + ": losing every structure loses the mission (state " + gm.state + ", won " + gm.won + ")");
            Check(gm.endDetail != null && gm.endDetail.Contains(def.defeat), def.title + ": the defeat line is shown (" + gm.endDetail + ")");
            Check(!gm.Progress.IsCompleted(i), def.title + ": a defeat records nothing");
            gm.QuitToMenu();
            yield return null;
        }

        /// <summary>Retry from a checkpoint: a step done marks one, a defeat after it restarts there with that step still done.</summary>
        IEnumerator CheckpointCheck()
        {
            var gm = GameManager.I;
            Check(gm.StartMission(0), "checkpoint check: mission 1 starts");
            Time.timeScale = 6f;
            yield return new WaitForSecondsRealtime(0.3f);
            Check(!gm.HasCheckpoint, "checkpoint check: none at the start");
            var first = gm.mission.tracker.Current;
            Check(first != null && gm.mission.tracker.Complete(first.id), "checkpoint check: the first objective completes");
            yield return new WaitForSecondsRealtime(0.5f);
            Check(gm.HasCheckpoint, "checkpoint check: completing an objective marks a checkpoint");
            int done = gm.mission.tracker.PrimaryDoneCount;
            foreach (var b in World.I.buildings.ToArray()) if (b.owner == World.I.local) b.Die();
            yield return WaitForEnd(20f);
            Check(gm.state == GameState.Ended && !gm.won, "checkpoint check: the mission is lost");
            Check(gm.RetryFromCheckpoint(), "checkpoint check: retry from the checkpoint");
            yield return new WaitForSecondsRealtime(0.3f);
            Check(gm.state == GameState.Playing && gm.mission != null && gm.mission.tracker.PrimaryDoneCount == done && World.I.HasAnyBuilding(World.I.local),
                  "checkpoint check: back in play with " + done + " objective(s) done and the base standing");
            Check(gm.HasCheckpoint, "checkpoint check: the checkpoint is kept for another try");
            gm.QuitToMenu();
            Check(!gm.HasCheckpoint && gm.state == GameState.Menu, "checkpoint check: quitting to the menu drops the checkpoint");
            Time.timeScale = 1f;
            yield return null;
            Debug.Log("RTS campaign test: checkpoint checked (" + done + " done)");
        }

        static string ObjectiveStates(MissionDirector m)
        {
            var parts = new List<string>();
            foreach (var o in m.tracker.Snapshot()) parts.Add(o.id + ":" + o.state);
            return string.Join(",", parts);
        }

        // ---------- the campaign test ----------

        /// <summary>The trial: a mission past chapter 1 is refused (start and load) until the stub unlocks the full game.</summary>
        IEnumerator TrialGateCheck()
        {
            var gm = GameManager.I;
            var trial = new StubEntitlements(new MemoryEntitlements(Entitlement.Trial));
            Entitlements.Source = trial;
            int later = CampaignDefs.Missions.FindIndex(m => m.chapter > Entitlements.TrialChapter);
            if (later < 0) { UseTempSaves(); yield break; }
            for (int k = 0; k < later; k++) gm.Progress.RecordVictory(k, 600f, false);   // in progress terms it is open
            Check(gm.Progress.IsUnlocked(later) && !gm.StartMission(later) && gm.state == GameState.Menu, "the trial refuses chapter " + CampaignDefs.Missions[later].chapter);
            Check(gm.StartMission(0), "the trial plays chapter 1");
            yield return null;
            gm.QuitToMenu();
            Check(trial.Unlock(out _) && gm.StartMission(later), "the unlocked stub plays chapter " + CampaignDefs.Missions[later].chapter);
            yield return null;
            gm.QuitToMenu();
            UseTempSaves();   // fresh progress and the full in-memory entitlement again   // fresh progress for the rest of the test
            Debug.Log("RTS campaign test: trial gate checked");
        }

        bool shipPerksCheck, relayCheck;

        IEnumerator CampaignTest()
        {
            var gm = GameManager.I;
            failures = 0;
            gm.scenario = ScenarioId.Holdout;    // the menu's own choice, which the campaign must not overwrite
            Check(gm.Progress.IsUnlocked(0) && !gm.Progress.IsUnlocked(1), "fresh progress: only mission 1 open");
            // a locked mission is refused (as after a failed progress write, when Continue must not start the next one)
            Check(!gm.StartMission(1) && gm.state == GameState.Menu && gm.mission == null, "a locked mission doesn't start");
            yield return FailedProgressWriteThenContinue();
            yield return TrialGateCheck();
            yield return CheckpointCheck();
            for (int i = 0; i < CampaignDefs.Missions.Count; i++)
            {
                Check(gm.Progress.IsUnlocked(i), "mission " + (i + 1) + " unlocked before playing it");
                if (i + 1 < CampaignDefs.Missions.Count) Check(!gm.Progress.IsUnlocked(i + 1), "mission " + (i + 2) + " still locked");
                // the new chapters' shells: defeat is reachable too
                if (CampaignDefs.Missions[i].chapter > 1) yield return LoseCheck(i);
                int playedBefore = gm.Ship.missionsPlayed;
                if (!gm.StartMission(i)) { Check(false, "mission " + (i + 1) + " starts"); break; }
                Time.timeScale = 6f;
                yield return new WaitForSecondsRealtime(0.5f);
                Check(gm.mission != null && gm.mission.index == i, "mission " + (i + 1) + " director running");
                if (shipPerksCheck)
                {
                    // the mission after the bays were repaired: +8% health on starting units and one extra soldier, kept through a load
                    shipPerksCheck = false;
                    var me = World.I.local;
                    var u0 = World.I.units.Find(u => u.owner == me);
                    Check(u0 != null && Mathf.Approximately(u0.maxHp, u0.def.hp * ShipRules.MedBayHealth), "med bay: starting units have more health");
                    var f = me.faction;
                    var soldier = f.Unit(f.Building(f.barracks).trains[0]);
                    Check(World.I.units.Exists(u => u.owner == me && u.def == soldier && u.shipBoosted), "hangar: an extra soldier waits at the base");
                    Check(Mathf.Approximately(me.gatherMultiplier, 1f) || Mathf.Approximately(me.gatherMultiplier, ShipRules.RelayGather), "no stray gathering bonus");
                    // the perks survive a save and load
                    Check(gm.SaveCurrentGame(out var msg), "save with ship perks: " + msg);
                    gm.QuitToMenu();
                    Check(gm.ContinueSavedGame(out msg), "load with ship perks: " + msg);
                    yield return null;
                    var r0 = World.I.units.Find(u => u.owner == World.I.local && u.shipBoosted);
                    Check(r0 != null && Mathf.Approximately(r0.maxHp, r0.def.hp * ShipRules.MedBayHealth), "a load keeps the med bay's health on starting units");
                }
                if (relayCheck)
                {
                    relayCheck = false;
                    Check(Mathf.Approximately(World.I.local.gatherMultiplier, ShipRules.RelayGather), "Gate 7 relay: +5% gathering (" + World.I.local.gatherMultiplier + ")");
                }
                Check(gm.SaveCurrentGame(out _) && SaveStore.HasSave, "mission " + (i + 1) + " saved mid-mission");
                Check(World.I.local.faction == CampaignDefs.Missions[i].PlayerFaction && gm.enemy.faction == CampaignDefs.Missions[i].EnemyFaction,
                      "mission " + (i + 1) + ": the factions its definition names");
                switch (CampaignDefs.Missions[i].id)
                {
                    case "landfall": yield return DriveLandfall(); break;
                    case "hold_the_line": yield return DriveHoldTheLine(); break;
                    case "first_light": yield return DriveFirstLight(); break;
                    case "cold_salvage": yield return DriveColdSalvage(); break;
                    case "under_gate_3": yield return DriveUnderGate3(); break;
                    case "handshake": yield return DriveHandshake(); break;
                    case "borrowed_hulls": yield return DriveBorrowedHulls(); break;
                    case "crossed_wires": yield return DriveCrossedWires(); break;
                    default: Check(false, "no test driver for mission " + CampaignDefs.Missions[i].id); break;
                }
                yield return WaitForEnd(30f);
                Check(gm.state == GameState.Ended && gm.won, "mission " + (i + 1) + " (" + CampaignDefs.Missions[i].title + ") won; state " + gm.state + ", objectives " +
                      (gm.mission != null ? ObjectiveStates(gm.mission) : "none"));
                Check(gm.Progress.IsCompleted(i), "mission " + (i + 1) + " recorded as completed");
                Check(!SaveStore.HasSave, "mission " + (i + 1) + ": its save slot is cleared after the win");
                if (i + 1 < CampaignDefs.Missions.Count) Check(gm.Progress.IsUnlocked(i + 1), "mission " + (i + 2) + " unlocked after a win");
                Debug.Log("RTS campaign test: mission " + (i + 1) + " ended " + (gm.won ? "in victory" : "in defeat") + " at game time " + World.I.elapsed.ToString("0"));
                // the homecoming: the tally reached the ship log on disk, and Continue goes home before the next briefing
                Check(gm.lastTally.HasValue && gm.lastTally.Value.won && gm.Ship.missionsPlayed == playedBefore + 1 && File.Exists(SaveStore.ShipPath),
                      "mission " + (i + 1) + ": the tally is in the ship log, once (" + playedBefore + " -> " + gm.Ship.missionsPlayed + ")");
                yield return new WaitForSecondsRealtime(0.5f);
                if (i == 0)
                {
                    int salvage = gm.Ship.salvage;
                    HUD.DebriefContinue();
                    yield return null;
                    Check(HUD.MenuPage == HUD.MenuScreen.Ship && gm.state == GameState.Menu, "mission 1: Continue goes home to the ship, not " + HUD.MenuPage);
                    yield return new WaitForSecondsRealtime(2f);   // the tally lines come in
                    HUD.ShipContinue();
                    Check(HUD.MenuPage == HUD.MenuScreen.Briefing, "the ship's Continue goes on to the next briefing, not " + HUD.MenuPage);
                    gm.ReloadProgress();
                    Check(gm.Ship.salvage == salvage, "the ship log reloads from disk as it was (" + gm.Ship.salvage + ", " + salvage + ")");
                    HUD.ShowMainMenu();
                    // the ship's bays: repaired with salvage, their perks on the next mission's starting units
                    gm.Ship.salvage += 1000;
                    string bayWhy = null;
                    bool repaired = ShipRules.RepairBay(gm.Ship, "med_bay", out bayWhy) && ShipRules.RepairBay(gm.Ship, "hangar", out bayWhy) && gm.SaveShip();
                    Check(repaired, "both bays repaired: " + bayWhy);
                    shipPerksCheck = true;
                }
                else gm.QuitToMenu();
                if (CampaignDefs.Missions[i].id == "first_light")
                {
                    // chapter 1's wins bring home the Gate 7 manifest's items; handing them in relights its service
                    string why = "the manifest isn't complete";
                    bool handed = ShipRules.CanHandIn(gm.Ship, ShipRules.Gate7) && ShipRules.HandIn(gm.Ship, ShipRules.Gate7, out why) && gm.SaveShip();
                    Check(handed, "the Gate 7 manifest is complete after chapter 1 and hands in: " + why);
                    Check(gm.Ship.seamDamage == 0, "handing in costs no Seam Damage");
                    relayCheck = true;
                    // crew bonds: chapter 1 brings home keepsakes; Mbeki loves the old photo, and gifts are capped
                    var log = gm.Ship;
                    Check(log.Count("old_photo") >= 1, "the old photo came home from Landfall");
                    string reaction = null;
                    bool gave = Crew.Give(log, "mbeki", "old_photo", out reaction);
                    Check(gave && reaction.Contains("loves") && Crew.Bond(log, "mbeki").points == Crew.LovedPoints, "Mbeki loves the old photo: " + reaction);
                    log.Add("tally_stick", 3);
                    Check(Crew.Give(log, "mbeki", "tally_stick", out reaction), "a second gift in the stretch: " + reaction);
                    Check(!Crew.Give(log, "mbeki", "tally_stick", out reaction) && reaction.Contains("missions"), "two gifts per stretch of missions: " + reaction);
                    Check(Crew.LevelFor(Crew.Bond(log, "mbeki").points) == 1, "level 1 after a loved and a liked gift");
                    Check(gm.SaveShip(), "the bond is saved");
                }
                yield return null;
            }
            Check(gm.scenario == ScenarioId.Holdout, "back in the menu the scenario choice is Holdout again, not " + gm.scenario);
            gm.ReloadProgress();   // read it back from disk
            Check(gm.Progress.CampaignComplete, "progress file says the campaign is complete");
            for (int c = 1; c <= 4; c++) Check(gm.Progress.ChapterComplete(c), "progress file says chapter " + c + " is complete");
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
            Check(!gm.lastTally.HasValue && gm.Ship.missionsPlayed == 0, "failed-write case: no tally until a win is recorded");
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

        /// <summary>
        /// A version 5 save of Hold the Line from before this build: the Drift attacked, the save held the menu's factions,
        /// and the mission had no Gate Anchor objectives. It must load with the Drift (whatever chapter 1 uses now), the
        /// same enemy units and structures, and its progress past the new objectives counted.
        /// </summary>
        IEnumerator OldChapterOneSave()
        {
            const string label = "old chapter 1 save";
            var gm = GameManager.I;
            Check(gm.StartMission(1), label + ": Hold the Line starts");
            yield return null;
            gm.Pause();
            var s = MatchSnapshot.Capture(gm, World.I);
            gm.QuitToMenu();
            yield return null;
            var from = Factions.All[s.enemyFactionIndex];
            var to = Factions.Drift;
            foreach (var u in s.units) if (u.owner == 1) u.def = SameRole(from, to, u.def);
            foreach (var b in s.buildings)
            {
                if (b.owner != 1) continue;
                b.def = SameSlot(from, to, b.def);
                for (int q = 0; q < b.queue.Count; q++) b.queue[q] = SameRole(from, to, b.queue[q]);
            }
            s.version = 5; s.factionIndex = 2; s.enemyFactionIndex = 2;   // version 5 held the menu's choice, not the mission's
            s.mission.objectives.RemoveAll(o => o.id == "anchors" || o.id == "transit");
            foreach (var o in s.mission.objectives) o.state = o.id == "group" || o.id == "sentry" ? "Done" : o.id == "waves" ? "Active" : "Locked";
            int units = s.units.FindAll(u => u.owner == 1).Count, buildings = s.buildings.FindAll(b => b.owner == 1).Count;
            Check(SaveStore.WriteSave(s, out var err), label + ": written (" + err + ")");
            Check(gm.ContinueSavedGame(out var msg), label + ": loads (" + msg + ")");
            if (World.I == null || gm.mission == null) { Check(false, label + ": no match"); yield break; }
            var w = World.I;
            Check(w.local.faction == Factions.Compact && gm.enemy.faction == Factions.Drift, label + ": the Compact against the Drift, as saved (got " + w.local.faction.id + " against " + gm.enemy.faction.id + ")");
            int gotUnits = 0, gotBuildings = 0;
            foreach (var u in w.units) if (u.alive && u.owner == gm.enemy) gotUnits++;
            foreach (var b in w.buildings) if (b.alive && b.owner == gm.enemy) gotBuildings++;
            Check(gotUnits == units && gotBuildings == buildings, label + ": enemy units " + gotUnits + "/" + units + ", structures " + gotBuildings + "/" + buildings);
            Check(gm.mission.def.enemyFaction == CampaignDefs.DriftId && !gm.mission.def.objectives.Exists(o => (o.text ?? "").Contains("Seamkin")),
                  label + ": its objectives name the Drift it is played against");
            var t = gm.mission.tracker;
            Check(t.StateOf("anchors") == ObjectiveState.Done && t.StateOf("transit") == ObjectiveState.Done && t.Current != null && t.Current.id == "waves",
                  label + ": the Gate Anchor objectives it never had count as done (" + ObjectiveStates(gm.mission) + ")");
            gm.QuitToMenu();
            SaveStore.DeleteSave();
            yield return null;
        }

        /// <summary>The unit of <paramref name="to"/> with the role <paramref name="id"/> has in <paramref name="from"/>.</summary>
        static string SameRole(FactionDef from, FactionDef to, string id)
        {
            if (!from.units.TryGetValue(id, out var u)) return id;
            foreach (var v in to.units.Values) if (v.role == u.role) return v.id;
            return id;
        }

        /// <summary>The structure of <paramref name="to"/> in the slot (main base, supply...) <paramref name="id"/> fills in <paramref name="from"/>.</summary>
        static string SameSlot(FactionDef from, FactionDef to, string id)
        {
            var a = new[] { from.hq, from.supply, from.barracks, from.foundry, from.turret };
            var b = new[] { to.hq, to.supply, to.barracks, to.foundry, to.turret };
            int i = System.Array.IndexOf(a, id);
            return i >= 0 ? b[i] : id;
        }

        IEnumerator SaveTest()
        {
            var gm = GameManager.I;
            failures = 0;
            // the missions after the first must be unlocked for their saves to load
            for (int i = 0; i + 1 < CampaignDefs.Missions.Count; i++) gm.Progress.RecordVictory(i, 600f, false);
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
            yield return SaveRoundTrip("Cold Salvage", () => gm.StartMission(CampaignDefs.IndexOf("cold_salvage")), () =>
            {
                // the Mooring adrift so Moorings state is in the round trip
                var w = World.I; var f = w.local.faction;
                var hq = w.buildings.Find(b => b.owner == w.local && b.def.id == f.hq);
                if (hq != null) hq.CastOff(out _);
            });
            yield return SaveRoundTrip("Under Gate 3", () => gm.StartMission(CampaignDefs.IndexOf("under_gate_3")), () => gm.mission.tracker.Complete("field"));
            yield return OldChapterOneSave();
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
            HUD.ShowBriefing(CampaignDefs.IndexOf("cold_salvage"));
            yield return new WaitForSecondsRealtime(1f);
            Shot(dir, "8b-briefing-chapter2");
            CheckFits("chapter 2 briefing");
            yield return new WaitForSecondsRealtime(0.5f);
            HUD.ShowBriefing(CampaignDefs.IndexOf("under_gate_3"));
            yield return new WaitForSecondsRealtime(1f);
            Shot(dir, "8c-briefing-chapter3");
            CheckFits("chapter 3 briefing");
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
#endif

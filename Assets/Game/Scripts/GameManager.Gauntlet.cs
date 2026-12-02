using UnityEngine;

namespace RTS
{
    /// <summary>
    /// The Gauntlet run in play: starting each node's fight from the run's map, applying boons and the node's twist,
    /// and recording the result between fights (the run is saved then, never mid-fight). A fight left before it ends
    /// counts as lost, so quitting can't undo a bad fight.
    /// </summary>
    public partial class GameManager
    {
        GauntletRun gauntletRun;
        bool gauntletLoaded;
        /// <summary>The lane of the Gauntlet fight being played, or -1.</summary>
        public int gauntletLane = -1;
        bool gauntletResolved;
        /// <summary>The fight in play and the step it is on (kept, since the run moves on when it ends).</summary>
        GauntletNode gauntletNode;
        int gauntletStep;
        /// <summary>One line for the player when the run couldn't be read or saved (null otherwise).</summary>
        public string gauntletNotice;

        const string GauntletBestKey = "gauntlet_best";
        /// <summary>The most steps cleared in any run on this device (Steps means a run was won), or 0.</summary>
        public static int GauntletBest => PlayerPrefs.GetInt(GauntletBestKey, 0);

        public bool InGauntletFight => gauntletLane >= 0;

        /// <summary>The run on disk, read once; null when there is none.</summary>
        public GauntletRun GauntletNow
        {
            get
            {
                if (!gauntletLoaded)
                {
                    gauntletLoaded = true;
                    gauntletRun = SaveStore.LoadGauntlet(out var error);
                    if (gauntletRun == null && error != null)
                        gauntletNotice = SaveStore.GauntletUnwritable
                            ? "Your Gauntlet run couldn't be opened (" + error + "). It isn't written over this session."
                            : "Your Gauntlet run couldn't be read (" + error + "), so it was set aside and a new one can start.";
                    if (gauntletRun != null && gauntletRun.fighting >= 0 && !gauntletRun.Finished)
                    {
                        // the game closed during a fight: that fight is lost, as leaving it would be
                        Gauntlet.FightOver(gauntletRun, gauntletRun.fighting, false);
                        SaveGauntletRun();
                        gauntletNotice = "Your last Gauntlet fight was left before it ended, so it counts as lost.";
                    }
                }
                return gauntletRun;
            }
        }

        /// <summary>The node of the fight in play (only while <see cref="InGauntletFight"/>).</summary>
        public GauntletNode GauntletFightNode => gauntletNode;
        /// <summary>The step (from 1) of the fight in play.</summary>
        public int GauntletFightStep => gauntletStep + 1;

        /// <summary>Starts a new run with the menu's faction and opponent, replacing any run on disk.</summary>
        public void NewGauntletRun(int? seed = null)
        {
            gauntletLoaded = true;
            gauntletRun = Gauntlet.NewRun(seed ?? (System.Environment.TickCount & 0x7fffffff), SelfPlaySetup.ClampFaction(factionIndex), SelfPlaySetup.ClampFaction(enemyFactionIndex));
            SaveGauntletRun();
        }

        bool SaveGauntletRun()
        {
            if (gauntletRun == null) return false;
            bool ok = SaveStore.SaveGauntlet(gauntletRun, out var error);
            gauntletNotice = ok ? null : "The Gauntlet run couldn't be saved (" + error + ").";
            int cleared = gauntletRun.won ? GauntletRun.Steps : gauntletRun.step;
            if (cleared > GauntletBest) { PlayerPrefs.SetInt(GauntletBestKey, cleared); PlayerPrefs.Save(); }
            return ok;
        }

        /// <summary>The boon pick after a won fight or at a rest (pick -1 skips). With three held, <paramref name="replace"/> names the one to give up.</summary>
        public bool TakeGauntletBoon(int pick, int replace, out string why)
        {
            if (GauntletNow == null) { why = "No run"; return false; }
            if (!Gauntlet.Take(gauntletRun, pick, replace, out why)) return false;
            SaveGauntletRun();
            return true;
        }

        /// <summary>
        /// Goes to the node in this lane of the current step. A rest clears the step at once (its boons are then on offer);
        /// a fight starts a match. False with a reason when the run can't go on there.
        /// </summary>
        public bool StartGauntletNode(int lane, out string why)
        {
            why = null;
            var run = GauntletNow;
            if (run == null) { why = "Start a run first"; return false; }
            if (run.offer.Count > 0) { why = "Pick a boon (or skip) first"; return false; }
            if (!Gauntlet.Choose(run, lane, out var node)) { why = run.Finished ? "This run is over" : "Not now"; return false; }
            if (!node.IsFight) { SaveGauntletRun(); return true; }
            RememberMenuChoice();
            scenario = node.kind == GauntletNodeKind.Holdout ? ScenarioId.Holdout : ScenarioId.Skirmish;
            factionIndex = SelfPlaySetup.ClampFaction(run.playerFaction); enemyFactionIndex = SelfPlaySetup.ClampFaction(run.enemyFaction);
            difficulty = node.difficulty;
            armySize = ArmySize.Squad;   // small armies keep the fights short
            fogEnabled = true;
            mutation = null; drill = null;
            gauntletLane = lane; gauntletResolved = false; gauntletNode = node; gauntletStep = run.step;
            run.fighting = lane;   // on disk before the fight starts: closing the game mid-fight can't undo it
            SaveGauntletRun();
            BeginMatch(null);
            ApplyGauntlet(World.I, run, node);
            HUD.Message("Gauntlet " + (run.step + 1) + "/" + GauntletRun.Steps + ": " + Gauntlet.NodeLine(node));
            return true;
        }

        void ApplyGauntlet(World world, GauntletRun run, GauntletNode node)
        {
            if (world == null || world.local == null) return;
            var me = world.local;
            if (node.kind == GauntletNodeKind.Holdout && waves != null) waves.totalWaves = node.waves;
            // the twist: a weekly mutator on this one fight, for both sides
            if (node.HasTwist)
            {
                var m = new[] { node.Twist };
                if (waves != null) { waves.sizeScale *= Mutators.WaveSizeScale(m); waves.interval *= Mutators.WaveIntervalScale(m); }
                me.gatherMultiplier *= Mutators.GatherScale(m);
                if (enemy != null) enemy.gatherMultiplier *= Mutators.GatherScale(m);   // both sides mine richer
                float thp = Mutators.HealthScale(m), tsight = Mutators.VisionScale(m);
                if (thp != 1f || tsight != 1f)
                {
                    System.Action<Unit> twist = u => { u.maxHp *= thp; u.hp = Mathf.Min(u.hp * thp, u.maxHp); u.vision *= tsight; };
                    foreach (var u in world.units) twist(u);
                    world.unitSpawned += twist;
                }
            }
            // the boons: the player's side only
            me.gatherMultiplier *= Gauntlet.GatherScale(run);
            me.trainSpeed *= Gauntlet.TrainSpeed(run);
            me.ore += Gauntlet.ExtraOre(run);
            float hp = Gauntlet.HealthScale(run), sight = Gauntlet.VisionScale(run);
            if (hp != 1f || sight != 1f)
            {
                System.Action<Unit> boon = u => { if (u.owner == me) { u.maxHp *= hp; u.hp = Mathf.Min(u.hp * hp, u.maxHp); u.vision *= sight; } };
                foreach (var u in world.units) boon(u);
                world.unitSpawned += boon;
            }
            int extra = Gauntlet.ExtraSoldiers(run);
            var hq = world.MainBase(me);
            if (extra > 0 && hq != null)
            {
                var def = me.faction.Unit(me.faction.Building(me.faction.barracks).trains[0]);
                for (int i = 0; i < extra; i++)
                {
                    var u = world.SpawnUnit(def, me, world.FreeSpotNear(hq, hq.Center + new Vector3(3 + i, 0, -3)));
                    if (commanders != null) u.followsCommander = true;
                }
            }
            // the elite fight: the other side starts richer
            if (node.kind == GauntletNodeKind.Elite && enemy != null) enemy.ore += 200;
        }

        /// <summary>Records the fight's result on the run (once) and returns a line for the end screen.</summary>
        string GauntletFightEnded(bool victory)
        {
            gauntletResolved = true;
            var run = gauntletRun;
            if (run == null) return "";
            int at = gauntletStep + 1;
            Gauntlet.FightOver(run, gauntletLane, victory);
            bool saved = SaveGauntletRun();
            string line = run.won ? "\n<color=#ffd15e>The Gauntlet is yours: all " + GauntletRun.Steps + " steps cleared.</color>"
                        : run.over ? "\n<color=#ff8a80>The run ends at step " + at + " of " + GauntletRun.Steps + ".</color>"
                        : "\n<color=#ffd15e>Step " + at + " of " + GauntletRun.Steps + " cleared. Pick a boon on the Gauntlet map.</color>";
            return line + (saved ? "" : "\n<color=#ff8a80>" + gauntletNotice + "</color>");
        }

        /// <summary>Leaving a Gauntlet fight: one left before it ended counts as lost. Then back to the Gauntlet page.</summary>
        void LeaveGauntletFight()
        {
            if (gauntletLane < 0) return;
            EndGauntletContext();
            HUD.ShowGauntlet();
        }

        /// <summary>Anything that starts or loads another match ends the Gauntlet fight first (lost, if it hadn't ended).</summary>
        void EndGauntletContext()
        {
            if (gauntletLane < 0) return;
            if (!gauntletResolved && gauntletRun != null && (state == GameState.Playing || state == GameState.Paused))
            {
                Gauntlet.FightOver(gauntletRun, gauntletLane, false);
                SaveGauntletRun();
            }
            gauntletLane = -1; gauntletResolved = false;
        }

        /// <summary>Gives the run up: the file is removed (the best record stays).</summary>
        public void AbandonGauntlet()
        {
            SaveStore.DeleteGauntlet();
            gauntletRun = null; gauntletLoaded = true;
        }

        /// <summary>Automated checks only: forget the cached run so the next read comes from disk.</summary>
        public void ReloadGauntletForTests() { gauntletLoaded = false; gauntletRun = null; }
    }
}

using UnityEngine;

namespace RTS
{
    /// <summary>
    /// Runs one campaign mission: checks objective conditions against the world, drives the gate core charge,
    /// announces objectives and decides victory or defeat. The objective rules themselves live in ObjectiveTracker.
    /// </summary>
    public class MissionDirector
    {
        public readonly int index;
        public readonly MissionDef def;
        public readonly ObjectiveTracker tracker;
        readonly GameManager gm;
        readonly World w;
        readonly GateProp gate;
        GameObject beacon;
        float checkTimer;

        /// <summary>Gate core charge in seconds (mission 3).</summary>
        public float charge;
        public const float ChargeTime = 75f;
        /// <summary>Who stands on the core platform: 1 player only, -1 enemy only, 2 contested, 0 nobody.</summary>
        public int coreHolder;

        public bool Won { get; private set; }
        public bool Lost { get; private set; }
        public string Detail { get; private set; } = "";
        /// <summary>Filled in by the game manager when the mission ends.</summary>
        public bool newBest;

        public MissionDirector(GameManager gm, World w, int index, GateProp gate)
        {
            this.gm = gm; this.w = w; this.index = index; this.gate = gate;
            def = CampaignDefs.Missions[index];
            tracker = new ObjectiveTracker(def.objectives);
            tracker.Changed += OnChanged;
            RefreshVisuals();
        }

        public bool BonusEarned
        {
            get
            {
                foreach (var o in def.objectives) if (o.bonus && tracker.StateOf(o.id) == ObjectiveState.Done) return true;
                return false;
            }
        }

        void OnChanged(ObjectiveDef d, ObjectiveState s)
        {
            if (s == ObjectiveState.Done)
            {
                HUD.Message((d.bonus ? "Bonus complete: " : "Objective complete: ") + d.text);
                Audio.Sting(Alert.StructureComplete);
            }
            else if (s == ObjectiveState.Failed && d.bonus) HUD.Message("Bonus missed: " + d.text);
            else if (s == ObjectiveState.Active && !d.bonus)
            {
                HUD.Message("New objective: " + d.text);
                // the swarm answers as soon as the core starts charging
                if (d.id == "charge" && gm.waves != null && gm.waves.wave == 0) gm.waves.nextWaveAt = w.elapsed + 12f;
            }
            RefreshVisuals();
        }

        public void Tick(float dt)
        {
            if (Won || Lost) return;
            if (index == 2) TickCore(dt);
            checkTimer -= dt;
            if (checkTimer > 0f) return;
            checkTimer = 0.25f;
            tracker.Update(w.elapsed, IsMet);
            if (tracker.AllPrimaryDone)
            {
                Won = true;
                Detail = def.debrief;
                tracker.Finish();
            }
            else if (!w.HasAnyBuilding(w.local))
            {
                Lost = true;
                Detail = "Every Directorate structure on Ashfall was destroyed.";
                tracker.Finish();
            }
        }

        void TickCore(float dt)
        {
            int mine = 0, theirs = 0;
            foreach (var u in w.units)
            {
                if (!u.alive || Unit.Dist2D(u.Pos, Scenarios.CoreCenter) > Scenarios.CoreRadius) continue;
                if (u.owner == w.local) { if (!u.IsWorker) mine++; }
                else theirs++;
            }
            coreHolder = mine > 0 && theirs == 0 ? 1 : theirs > 0 && mine == 0 ? -1 : mine > 0 ? 2 : 0;
            if (tracker.StateOf("charge") == ObjectiveState.Active && coreHolder == 1) charge = Mathf.Min(ChargeTime, charge + dt);
            gate?.SetHolder(coreHolder == 1 ? 1 : coreHolder == -1 ? -1 : 0);
            gate?.SetCharge(0.1f + 0.9f * charge / ChargeTime);
        }

        bool IsMet(string id)
        {
            var me = w.local;
            var f = me.faction;
            switch (id)
            {
                case "select": return w.selection.Exists(e => e is Unit u && u.owner == me && u.IsWorker);
                case "beacon": return w.units.Exists(u => u.alive && u.owner == me && Unit.Dist2D(u.Pos, Scenarios.LandfallBeacon) < 3f);
                case "ore": return me.oreGathered >= 100f;
                case "flux": return me.fluxGathered >= 20f;
                case "habitat": return w.HasComplete(me, f.supply);
                case "barracks": return w.HasComplete(me, f.barracks);
                case "troopers": return CountRole(UnitRole.Light) >= 3;
                case "group": return GroupSoldiers() >= 4;
                case "sentry": return w.HasComplete(me, f.turret);
                case "waves": return gm.waves != null && gm.waves.Finished;
                case "nest": return !w.HasAnyBuilding(gm.enemy);
                case "capture": return coreHolder == 1;
                case "charge": return charge >= ChargeTime;
                case "fast": return tracker.StateOf("charge") == ObjectiveState.Done;
                default: return false;
            }
        }

        int CountRole(UnitRole role)
        {
            int n = 0;
            foreach (var u in w.units) if (u.alive && u.owner == w.local && u.def.role == role) n++;
            return n;
        }

        static int GroupSoldiers()
        {
            if (InputController.I == null) return 0;
            int n = 0;
            foreach (var e in InputController.I.groups[0]) if (e != null && e.alive && e is Unit u && !u.IsWorker && u.owner == World.I.local) n++;
            return n;
        }

        /// <summary>Counter for the objective panel, e.g. "42 / 100".</summary>
        public string Progress(ObjectiveDef d)
        {
            var me = w.local;
            switch (d.id)
            {
                case "ore": return Mathf.Min(100, Mathf.FloorToInt(me.oreGathered)) + " / 100";
                case "flux": return Mathf.Min(20, Mathf.FloorToInt(me.fluxGathered)) + " / 20";
                case "troopers": return Mathf.Min(3, CountRole(UnitRole.Light)) + " / 3";
                case "group": return Mathf.Min(4, GroupSoldiers()) + " / 4";
                case "waves":
                    if (gm.waves == null) return "";
                    return gm.waves.wave < gm.waves.totalWaves
                        ? "Raid " + (gm.waves.wave + 1) + " in " + Mathf.CeilToInt(gm.waves.TimeToNext) + "s"
                        : "Last raid: " + gm.waves.Remaining + " left";
                case "capture": return coreHolder == 2 ? "Contested" : coreHolder == -1 ? "Held by the Thornwild" : "";
                case "charge":
                    return Mathf.FloorToInt(100f * charge / ChargeTime) + "%" + (coreHolder == 1 ? "  charging" : coreHolder == 0 ? "  paused: no one on the platform" : "  paused: contested");
                default: return "";
            }
        }

        /// <summary>The beacon in mission 1 shows only while that objective is active.</summary>
        void RefreshVisuals()
        {
            bool showBeacon = index == 0 && tracker.StateOf("beacon") == ObjectiveState.Active;
            if (showBeacon && beacon == null)
            {
                beacon = new GameObject("Survey Marker");
                beacon.transform.SetParent(World.Root, false);
                beacon.transform.position = Scenarios.LandfallBeacon;
                Visuals.Prim(PrimitiveType.Cylinder, beacon.transform, new Vector3(0, 0.03f, 0), new Vector3(4f, 0.02f, 4f), Visuals.Unlit(new Color(1f, 0.82f, 0.37f, 0.35f)), false);
                Visuals.Prim(PrimitiveType.Cylinder, beacon.transform, new Vector3(0, 2f, 0), new Vector3(0.25f, 2f, 0.25f), Visuals.Unlit(new Color(1f, 0.82f, 0.37f, 0.8f)), false);
            }
            else if (!showBeacon && beacon != null) { Object.Destroy(beacon); beacon = null; }
        }

        public MissionSave Capture() => new MissionSave { objectives = tracker.Snapshot(), counter = charge };

        public bool Restore(MissionSave s)
        {
            if (s == null || !tracker.Restore(s.objectives)) return false;
            charge = Mathf.Clamp(s.counter, 0f, ChargeTime);
            RefreshVisuals();
            return true;
        }
    }
}

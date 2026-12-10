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
        GameObject marker;
        string markerFor;
        float checkTimer, leashTimer;
        readonly bool hasCore;
        int workersOnCore;

        /// <summary>Gate core charge in seconds (First Light, Under Gate 3).</summary>
        public float charge;
        /// <summary>Seconds of holding the core needed (the charge objective's target).</summary>
        public readonly float ChargeTime = 75f;
        /// <summary>Who stands on the core platform: 1 player only, -1 enemy only, 2 contested, 0 nobody.</summary>
        public int coreHolder;

        /// <summary>Cold Salvage's Moorings objective: one of <paramref name="me"/>'s structures that cast off and has moored by the wrecks.</summary>
        public static bool MooredBy(Building b, Player me) =>
            b != null && b.alive && b.owner == me && b.complete && b.CanLift && !b.Adrift && b.Relocated &&
            Unit.Dist2D(b.Center, Scenarios.WreckMoorSite) <= Scenarios.MoorRadius;

        /// <summary>The gate's lattice glow (0 dark, 1 lit) at <paramref name="frac"/> of the charge: a relit gate brightens, one sung closed dims.</summary>
        public static float GateGlow(bool closes, float frac)
        {
            frac = Mathf.Clamp01(frac);
            return closes ? 0.6f * (1f - frac) : 0.1f + 0.9f * frac;
        }

        public bool Won { get; private set; }
        public bool Lost { get; private set; }
        public string Detail { get; private set; } = "";
        /// <summary>Filled in by the game manager when the mission ends.</summary>
        public bool newBest;

        public MissionDirector(GameManager gm, World w, int index, GateProp gate)
        {
            this.gm = gm; this.w = w; this.index = index; this.gate = gate;
            // the text for the enemy this match really has (an old chapter 1 save is rebuilt against the Drift)
            def = CampaignDefs.MissionFor(index, gm.enemy != null ? gm.enemy.faction.id : null);
            tracker = new ObjectiveTracker(def.objectives);
            hasCore = def.objectives.Exists(o => o.id == "capture" || o.id == "charge");
            if (Target("charge") > 0) ChargeTime = Target("charge");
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
                // the enemy answers as soon as the core starts charging
                if (d.id == "charge" && gm.waves != null && gm.waves.wave == 0) gm.waves.nextWaveAt = w.elapsed + 12f;
            }
            RefreshVisuals();
        }

        public void Tick(float dt)
        {
            if (Won || Lost) return;
            if (hasCore) TickCore(dt);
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
                Detail = def.defeat;
                tracker.Finish();
            }
        }

        void TickCore(float dt)
        {
            int mine = 0, theirs = 0, workers = 0;
            foreach (var u in w.units)
            {
                if (!u.alive || Unit.Dist2D(u.Pos, Scenarios.CoreCenter) > Scenarios.CoreRadius) continue;
                if (u.owner == w.local) { if (!u.IsWorker) mine++; else workers++; }
                else theirs++;
            }
            workersOnCore = workers;
            LeashGuards(dt);
            coreHolder = mine > 0 && theirs == 0 ? 1 : theirs > 0 && mine == 0 ? -1 : mine > 0 ? 2 : 0;
            if (tracker.StateOf("charge") == ObjectiveState.Active && coreHolder == 1) charge = Mathf.Min(ChargeTime, charge + dt);
            gate?.SetHolder(coreHolder == 1 ? 1 : coreHolder == -1 ? -1 : 0);
            gate?.SetCharge(GateGlow(def.gateCloses, charge / ChargeTime));
        }

        /// <summary>
        /// The enemy only cares about the core: their soldiers that wander off it (chasing, or after a fight)
        /// walk back to it instead of heading for the colony.
        /// </summary>
        void LeashGuards(float dt)
        {
            leashTimer -= dt;
            if (leashTimer > 0f) return;
            leashTimer = 2f;
            foreach (var u in w.units)
            {
                if (!u.alive || u.owner != gm.enemy || u.IsWorker) continue;
                if (gm.waves != null && gm.waves.IsWaveUnit(u))
                {
                    // raiders only ever fight for the core: one chasing a target home, or picking fights after a kill,
                    // more than ~20 cells out is turned back to attack-move on the core
                    if (Unit.Dist2D(u.Pos, Scenarios.CoreCenter) > 20f && !(u.order == OrderType.AttackMove && u.target == null && Unit.Dist2D(u.destination, Scenarios.CoreCenter) < 6f))
                        u.AttackMoveTo(Scenarios.CoreCenter);
                    continue;
                }
                bool far = Unit.Dist2D(u.Pos, Scenarios.CoreCenter) > Scenarios.CoreRadius + 4f;
                bool strayed = Unit.Dist2D(u.Pos, Scenarios.CoreCenter) > Scenarios.CoreRadius + 14f;
                if ((far && u.IsIdle) || (strayed && u.order != OrderType.Move))
                    u.MoveTo(Scenarios.CoreCenter + new Vector3(World.I.Rand(-2f, 2f), 0, World.I.Rand(-2f, 2f)));
            }
        }

        int Target(string id)
        {
            var d = def.objectives.Find(o => o.id == id);
            return d != null ? d.target : 0;
        }

        bool IsMet(string id)
        {
            var me = w.local;
            var f = me.faction;
            switch (id)
            {
                case "select": return w.selection.Exists(e => e is Unit u && u.owner == me && u.IsWorker);
                case "beacon": return w.units.Exists(u => u.alive && u.owner == me && u.IsWorker && Unit.Dist2D(u.Pos, Scenarios.LandfallBeacon) < 3f);
                case "ore": return me.oreGathered >= Target(id);
                case "flux": return me.fluxGathered >= Target(id);
                case "habitat": return w.HasComplete(me, f.supply);
                case "barracks": return w.HasComplete(me, f.barracks);
                case "troopers": return CountRole(UnitRole.Light) >= Target(id);
                case "group": return GroupSoldiers() >= Target(id);
                case "sentry": return w.buildings.Exists(b => b.alive && b.owner == me && b.complete && b.def.id == f.turret && Unit.Dist2D(b.Center, Scenarios.HoldGate) <= Scenarios.SentryRadius);
                case "waves": return gm.waves != null && gm.waves.Finished;
                case "nest": return !w.HasAnyBuilding(gm.enemy);
                case "capture": return coreHolder == 1;
                case "charge": return charge >= ChargeTime;
                case "fast": return tracker.StateOf("charge") == ObjectiveState.Done;
                // Gate Anchors: a finished, linked pair; then one of ours inside it on the way through
                case "anchors": return w.buildings.Exists(b => b.alive && b.owner == me && b.IsGate && b.GatePartner != null);
                case "transit": return w.units.Exists(u => u.alive && u.owner == me && !u.IsWorker && u.InGate);
                // Moorings: one of our structures moored (not adrift) by the wreck marker
                case "moor": return w.buildings.Exists(b => MooredBy(b, me));
                case "salvage": return me.salvaged >= Target(id);
                case "phase": return w.units.Exists(u => u.alive && u.owner == me && u.Phased);
                // resonance fields: a finished field structure (not the main base) near the gate core
                // Handshake: a soldier at the Drift landing; the bonus, their Mooring still up when the attacks are over
                case "meet": return w.units.Exists(u => u.alive && u.owner == me && !u.IsWorker && Unit.Dist2D(u.Pos, Scenarios.DriftLanding) <= Scenarios.MeetRadius);
                case "ally": { var ally = Scenarios.Ally(w); return ally != null && w.MainBase(ally) != null && (gm.waves != null ? gm.waves.Finished : tracker.StateOf("stronghold") == ObjectiveState.Done); }
                // Crossed Wires: the three posts around the Unsung hold, then the Quietfold itself
                case "posts": return Scenarios.UnsungPostsStanding(w, gm.enemy) == 0;
                case "stronghold": return !Scenarios.UnsungHoldStands(w, gm.enemy);
                case "field": return w.buildings.Exists(b => b.alive && b.owner == me && b.complete && b.def.fieldRadius > 0f && b.def.id != f.hq && Unit.Dist2D(b.Center, Scenarios.CoreCenter) <= Scenarios.FieldReach);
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
                case "ore": return Counter(Mathf.FloorToInt(me.oreGathered), d.target);
                case "flux": return Counter(Mathf.FloorToInt(me.fluxGathered), d.target);
                case "salvage": return Counter(Mathf.FloorToInt(me.salvaged), d.target);
                case "posts": return Counter(d.target - Scenarios.UnsungPostsStanding(w, gm.enemy), d.target);
                case "troopers": return Counter(CountRole(UnitRole.Light), d.target);
                case "group": return Counter(GroupSoldiers(), d.target);
                case "waves":
                    if (gm.waves == null) return "";
                    return gm.waves.wave < gm.waves.totalWaves
                        ? "Attack " + (gm.waves.wave + 1) + " in " + Mathf.CeilToInt(gm.waves.TimeToNext) + "s"
                        : "Last attack: " + gm.waves.Remaining + " left";
                case "capture": return coreHolder == 2 ? "Contested" : coreHolder == -1 ? "Held by " + LowerThe(gm.enemy.faction.name) : "";
                case "charge":
                    return Mathf.FloorToInt(100f * charge / ChargeTime) + "%" + (coreHolder == 1 ? "  charging" : coreHolder != 0 ? "  paused: contested"
                        : workersOnCore > 0 ? "  paused: workers don't hold the core" : "  paused: no soldiers on the platform");
                default: return "";
            }
        }

        /// <summary>"The Seamkin" mid-sentence: "the Seamkin".</summary>
        static string LowerThe(string name) => name.StartsWith("The ") ? "the " + name.Substring(4) : name;

        static string Counter(int have, int target) => Mathf.Min(have, target) + " / " + target;

        /// <summary>Where an objective sends the player, if it has a place: Landfall's survey marker, Cold Salvage's wrecks.</summary>
        static bool MarkerPoint(string id, out Vector3 at, out float radius)
        {
            switch (id)
            {
                case "beacon": at = Scenarios.LandfallBeacon; radius = 2f; return true;
                case "moor": at = Scenarios.WreckMoorSite; radius = Scenarios.MoorRadius; return true;
                case "meet": at = Scenarios.DriftLanding; radius = Scenarios.MeetRadius; return true;
                default: at = default; radius = 0f; return false;
            }
        }

        /// <summary>A ground marker shows while an objective with a place is the current one.</summary>
        void RefreshVisuals()
        {
            var cur = tracker.Current;
            string want = cur != null && MarkerPoint(cur.id, out _, out _) ? cur.id : null;
            if (want == markerFor) return;
            if (marker != null) { Object.Destroy(marker); marker = null; }
            markerFor = want;
            if (want == null) return;
            MarkerPoint(want, out var at, out float radius);
            marker = new GameObject("Objective Marker");
            marker.transform.SetParent(World.Root, false);
            marker.transform.position = at;
            Visuals.Prim(PrimitiveType.Cylinder, marker.transform, new Vector3(0, 0.03f, 0), new Vector3(radius * 2f, 0.02f, radius * 2f), Visuals.Unlit(new Color(1f, 0.82f, 0.37f, 0.35f)), false);
            Visuals.Prim(PrimitiveType.Cylinder, marker.transform, new Vector3(0, 2f, 0), new Vector3(0.25f, 2f, 0.25f), Visuals.Unlit(new Color(1f, 0.82f, 0.37f, 0.8f)), false);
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

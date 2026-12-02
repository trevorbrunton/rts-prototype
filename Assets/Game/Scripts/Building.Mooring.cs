using UnityEngine;

namespace RTS
{
    /// <summary>
    /// Moorings, the Drift's signature: a finished structure whose def has a liftSpeed (only the Mooring) can cast off. It frees its cells and
    /// becomes a slow hulk that floats straight over anything (no path needed) toward a point. While adrift it trains
    /// nothing (its queue and research pause), gives no supply, takes no cargo and its gun holds fire, but it can still be
    /// seen and shot. Moored again on open ground it claims the new cells and settles for MooringTuning.SettleTime before
    /// it works. AI-facing API: CanCastOff, CastOff, DriftTo, MoorAt (which casts off first when needed), Adrift, Working.
    /// </summary>
    public partial class Building
    {
        bool adrift, hasMoorSite, relocated;
        /// <summary>The current drift target has been checked on arrival (a plain drift order, no mooring site).</summary>
        bool arrivalChecked;
        /// <summary>Seconds until a hulk at rest looks again at whether something was built under it.</summary>
        float restCheckIn;
        float settleLeft;
        Vector3 driftTo;
        Vector2Int moorSite;

        /// <summary>Cast off: drifting, its cells free.</summary>
        public bool Adrift => adrift;
        /// <summary>Moored again but not yet working.</summary>
        public bool Settling => !adrift && settleLeft > 0f;
        public float SettleLeft => adrift ? 0f : settleLeft;
        public bool CanLift => def.liftSpeed > 0f;
        /// <summary>Finished, moored and settled: trains, researches, fires, takes cargo.</summary>
        public bool Working => complete && !adrift && settleLeft <= 0f;
        /// <summary>Whether it is heading for a cell to moor on (MoorSite).</summary>
        public bool HasMoorSite => adrift && hasMoorSite;
        public Vector2Int MoorSite => moorSite;
        public Vector3 DriftTarget => driftTo;
        /// <summary>It has cast off and moored somewhere new at least once (Cold Salvage's Moorings objective).</summary>
        public bool Relocated => relocated;
        /// <summary>Puts back a saved "has moored somewhere new" (only for a structure that can cast off).</summary>
        public void RestoreRelocated(bool value) { if (CanLift) relocated = value; }

        /// <summary>Centre of a footprint whose corner cell is <paramref name="c"/>.</summary>
        Vector3 SiteCenter(Vector2Int c) => new Vector3(c.x + def.size * 0.5f, 0f, c.y + def.size * 0.5f);

        /// <summary>The footprint cell under a hulk centred at <paramref name="p"/> (for sight checks and the minimap).</summary>
        Vector2Int CellUnder(Vector3 p) => new Vector2Int(Mathf.RoundToInt(p.x - def.size * 0.5f), Mathf.RoundToInt(p.z - def.size * 0.5f));

        public bool CanCastOff(out string reason)
        {
            reason = null;
            if (!alive) reason = "Destroyed";
            else if (!CanLift) reason = "This structure can't cast off";
            else if (!complete) reason = "Still under construction";
            else if (adrift) reason = "Already adrift";
            return reason == null;
        }

        /// <summary>Lifts off where it stands: frees its cells and pauses its work. It stays put until told where to go.</summary>
        public bool CastOff(out string reason)
        {
            if (!CanCastOff(out reason)) return false;
            World.I.grid.SetRect(cell.x, cell.y, def.size, def.size, 0);
            adrift = true; hasMoorSite = false; settleLeft = 0f;
            // its own footprint was valid ground, so if nothing near it counts as reachable now it simply stays put
            Aim(Reachable(Center) ?? ClampToMap(Center));
            // other players have to see it again to know where it is now
            if (World.I.local != owner) seenByLocal = false;
            UpdateModel();
            Fx.Play(FxType.Dust, Center, Color.white, def.size * 0.6f, 12);
            return true;
        }

        /// <summary>
        /// Sends a hulk toward a point, or the nearest point to it where ground troops can stand under it (Reachable).
        /// Drops any mooring site it had. Refused (false, nothing changes) if there is no such point near it, e.g. deep
        /// inside a sealed rock pocket.
        /// </summary>
        public bool DriftTo(Vector3 p)
        {
            if (!adrift) return false;
            var to = Reachable(p);
            if (to == null) return false;
            Aim(to.Value);
            hasMoorSite = false;
            return true;
        }

        /// <summary>Room (cells) a stopping point must open onto, so it isn't a pocket in the rocks.</summary>
        const int ReachRoom = 20;

        /// <summary>Open now, with room around it, and on the main ground (not a sealed rock pocket, however large).</summary>
        static bool CanStopAt(MapGrid grid, Vector2Int c) => !grid.IsBlocked(c) && grid.HasWayOut(c, ReachRoom) && grid.OnMainGround(c);

        /// <summary>
        /// A hulk still counts as a structure for victory, so it may only stop where melee units can get under it: its
        /// centre on open ground (not rock, not another structure) joined to the rest of the map. Returns
        /// <paramref name="p"/> (kept on the map) if that holds, else the nearest cell centre within 24 cells that does,
        /// else null.
        /// </summary>
        Vector3? Reachable(Vector3 p)
        {
            var w = World.I;
            var grid = w.grid;
            p = ClampToMap(p);
            var c0 = grid.WorldToCell(p);
            if (CanStopAt(grid, c0)) return p;
            Vector3 best = p; float bestD = float.MaxValue;
            for (int r = 1; r <= 24; r++)
            {
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Mathf.Abs(dx) != r && Mathf.Abs(dy) != r) continue;
                        var c = new Vector2Int(c0.x + dx, c0.y + dy);
                        var at = ClampToMap(MapGrid.CellCenter(c));
                        if (grid.WorldToCell(at) != c || !CanStopAt(grid, c)) continue;
                        float d = (at - p).sqrMagnitude;
                        if (d < bestD) { bestD = d; best = at; }
                    }
                if (bestD < float.MaxValue) return best;
            }
            return null;   // nowhere open nearby (deep in a sealed pocket, or solid rock): the caller keeps what it had
        }

        Vector3 ClampToMap(Vector3 p)
        {
            var w = World.I;
            float h = def.size * 0.5f;
            return new Vector3(Mathf.Clamp(p.x, h, w.width - h), 0f, Mathf.Clamp(p.z, h, w.height - h));
        }

        /// <summary>
        /// Moors on the footprint whose corner cell is <paramref name="site"/> (World.CanLand): drifts there, then claims
        /// the cells. A moored structure casts off first. An invalid site is refused and changes nothing.
        /// </summary>
        public bool MoorAt(Vector2Int site, out string reason)
        {
            if (!alive || !CanLift || !complete) { CanCastOff(out reason); return false; }
            if (!World.I.CanLand(this, site, out reason)) return false;
            if (!adrift && !CastOff(out reason)) return false;
            hasMoorSite = true; moorSite = site;
            Aim(SiteCenter(site));
            return true;
        }

        void TickDrift(float dt)
        {
            Vector3 c = Center;
            Vector3 to = driftTo - c; to.y = 0f;
            float d = to.magnitude;
            if (d > 0.001f)
            {
                float step = Mathf.Min(d, def.liftSpeed * dt);
                c += to / d * step;
                transform.position = c;
                cell = CellUnder(c);
            }
            bool arrived = d <= def.liftSpeed * dt + 0.01f;
            if (!arrived) return;
            if (hasMoorSite) Land();
            else if (!arrivalChecked) CheckStop();
            else if ((restCheckIn -= dt) <= 0f)
            {
                // at rest: a hulk holds no cells, so a structure can still be put down under it later. Move off once
                // if that happens (checked about once a second, as the search is not free)
                restCheckIn = 1f;
                if (World.I.grid.IsBlocked(World.I.grid.WorldToCell(Center))) CheckStop();
            }
        }

        /// <summary>Every new drift target is checked again when the hulk gets there (see TickDrift).</summary>
        void Aim(Vector3 to) { driftTo = to; arrivalChecked = false; }

        /// <summary>
        /// A hulk without a mooring site has arrived. If its target was built on or walled in since the order, it moves
        /// once to the nearest valid stop; if there is none, or that is where it already is, it stays put (no retry loop).
        /// </summary>
        void CheckStop()
        {
            arrivalChecked = true;
            var grid = World.I.grid;
            if (CanStopAt(grid, grid.WorldToCell(Center))) return;
            MoveToValidStop();
        }

        /// <summary>
        /// The one stay-put rule, shared by a refused landing and a hulk whose stop turned out to be taken: head for the
        /// nearest valid stop (already checked, so no further arrival check), or stay where it is if there is none.
        /// </summary>
        void MoveToValidStop()
        {
            var r = Reachable(Center);
            // Deliberate: with no open main-ground cell within 24 cells (a 49x49 area packed solid) there is no better
            // spot, and an adrift hulk claims no cells, so it simply stays put rather than search further or retry.
            Aim(r ?? Center);
            arrivalChecked = true;
        }

        /// <summary>Claims the mooring site if it is still open; otherwise stays adrift and drops the site.</summary>
        void Land()
        {
            var w = World.I;
            if (!w.CanLand(this, moorSite, out var why))
            {
                hasMoorSite = false;
                // don't finish the trip to the refused site (it would hover over whatever took it)
                MoveToValidStop();
                if (owner == w.local) HUD.Message(def.name + " can't moor there: " + why);
                return;
            }
            cell = moorSite;
            transform.position = SiteCenter(moorSite);
            w.grid.SetRect(cell.x, cell.y, def.size, def.size, 2);
            adrift = false; hasMoorSite = false; relocated = true;
            settleLeft = MooringTuning.SettleTime;
            UpdateModel();
            Fx.Play(FxType.Dust, Center, Color.white, def.size * 0.6f, 12);
            if (owner == w.local) HUD.Message(def.name + " moored");
        }

        /// <summary>Puts a saved hulk back: adrift at <paramref name="pos"/> (its centre), heading for <paramref name="to"/>,
        /// and for <paramref name="site"/> when <paramref name="hasSite"/>. It must have been spawned without claiming cells.</summary>
        public void RestoreAdrift(Vector3 pos, Vector3 to, bool hasSite, Vector2Int site)
        {
            if (!CanLift || !complete) return;
            adrift = true; settleLeft = 0f;
            var c = ClampToMap(pos);
            transform.position = c;
            cell = CellUnder(c);
            Aim(ClampToMap(to));   // as saved: it was checked when the order was given (and is re-checked on arrival)
            hasMoorSite = hasSite;
            moorSite = site;
            if (hasSite) Aim(SiteCenter(site));
            UpdateModel();
        }

        /// <summary>Puts saved settling time back (never more than a full settle).</summary>
        public void RestoreSettle(float seconds)
        {
            if (adrift || !CanLift || !(seconds > 0f)) return;
            settleLeft = Mathf.Min(seconds, MooringTuning.SettleTime);
        }
    }
}

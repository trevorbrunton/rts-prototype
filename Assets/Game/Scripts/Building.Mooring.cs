using UnityEngine;

namespace RTS
{
    /// <summary>
    /// Moorings, the Drift's signature: a finished structure whose def has a liftSpeed can cast off. It frees its cells and
    /// becomes a slow hulk that floats straight over anything (no path needed) toward a point. While adrift it trains
    /// nothing (its queue and research pause), gives no supply, takes no cargo and its gun holds fire, but it can still be
    /// seen and shot. Moored again on open ground it claims the new cells and settles for MooringTuning.SettleTime before
    /// it works. AI-facing API: CanCastOff, CastOff, DriftTo, MoorAt (which casts off first when needed), Adrift, Working.
    /// </summary>
    public partial class Building
    {
        bool adrift, hasMoorSite;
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
            driftTo = Center;
            // other players have to see it again to know where it is now
            if (World.I.local != owner) seenByLocal = false;
            UpdateModel();
            Fx.Play(FxType.Dust, Center, Color.white, def.size * 0.6f, 12);
            return true;
        }

        /// <summary>Sends a hulk toward a point (kept on the map). Drops any mooring site it had.</summary>
        public void DriftTo(Vector3 p)
        {
            if (!adrift) return;
            driftTo = ClampToMap(p);
            hasMoorSite = false;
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
            driftTo = SiteCenter(site);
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
            if (hasMoorSite && d <= def.liftSpeed * dt + 0.01f) Land();
        }

        /// <summary>Claims the mooring site if it is still open; otherwise stays adrift and drops the site.</summary>
        void Land()
        {
            var w = World.I;
            if (!w.CanLand(this, moorSite, out var why))
            {
                hasMoorSite = false;
                if (owner == w.local) HUD.Message(def.name + " can't moor there: " + why);
                return;
            }
            cell = moorSite;
            transform.position = SiteCenter(moorSite);
            w.grid.SetRect(cell.x, cell.y, def.size, def.size, 2);
            adrift = false; hasMoorSite = false;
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
            driftTo = ClampToMap(to);
            hasMoorSite = hasSite;
            moorSite = site;
            if (hasSite) driftTo = SiteCenter(site);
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

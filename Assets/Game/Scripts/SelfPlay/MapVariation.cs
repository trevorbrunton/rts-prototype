using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    /// <summary>
    /// Extra rocks for a self-play map. Each rock is placed with its point-mirrored twin (the skirmish map is mirrored
    /// through its centre, so both sides stay equal), clear of every base site, and only if every site can still reach
    /// every other one. Pure grid logic so it can be tested without a world.
    /// </summary>
    public static class MapVariation
    {
        /// <summary>No extra rock's centre comes closer than this to a base site's centre (keeps ore and building room).</summary>
        public const float SiteClearance = 13f;
        const int Margin = 6;

        public static RectInt Mirror(RectInt r, int w, int h) => new RectInt(w - r.x - r.width, h - r.y - r.height, r.width, r.height);

        /// <summary>Up to <paramref name="count"/> rocks (one of each mirrored pair). <paramref name="blocked"/> is the map as it is.</summary>
        public static List<RectInt> PickRocks(System.Random rng, int w, int h, System.Func<int, int, bool> blocked, IList<Vector2Int> sites, int count)
        {
            var grid = new bool[w, h];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) grid[x, y] = blocked(x, y);
            var picked = new List<RectInt>();
            for (int tries = 0; tries < count * 25 && picked.Count < count; tries++)
            {
                int rw = rng.Next(2, 6), rh = rng.Next(2, 6);
                var r = new RectInt(rng.Next(Margin, w - Margin - rw), rng.Next(Margin, h - Margin - rh), rw, rh);
                var m = Mirror(r, w, h);
                if (r.Overlaps(m) || !Clear(grid, r) || !Clear(grid, m) || NearSite(r, sites) || NearSite(m, sites)) continue;
                var trial = (bool[,])grid.Clone();
                Fill(trial, r); Fill(trial, m);
                if (!Connected(trial, sites)) continue;
                grid = trial;
                picked.Add(r);
            }
            return picked;
        }

        static bool Clear(bool[,] g, RectInt r)
        {
            // one cell of room all round, so a rock never seals a gap against an existing one
            for (int y = r.yMin - 1; y <= r.yMax; y++)
                for (int x = r.xMin - 1; x <= r.xMax; x++)
                    if (x >= 0 && y >= 0 && x < g.GetLength(0) && y < g.GetLength(1) && g[x, y]) return false;
            return true;
        }

        static bool NearSite(RectInt r, IList<Vector2Int> sites)
        {
            foreach (var s in sites)
                if (Vector2.Distance(new Vector2(s.x + 2, s.y + 2), r.center) < SiteClearance) return true;
            return false;
        }

        public static void Fill(bool[,] g, RectInt r)
        {
            for (int y = r.yMin; y < r.yMax; y++) for (int x = r.xMin; x < r.xMax; x++) g[x, y] = true;
        }

        /// <summary>
        /// Every base site can reach every other one over open cells (4-way steps). A site counts as reached through any
        /// open cell in the ring just outside its 4x4 footprint, since a main base already stands on its own cells.
        /// </summary>
        public static bool Connected(bool[,] g, IList<Vector2Int> sites)
        {
            if (sites.Count < 2) return true;
            int w = g.GetLength(0), h = g.GetLength(1);
            var seen = new bool[w, h];
            var q = new Queue<Vector2Int>();
            foreach (var c in Ring(g, sites[0])) { seen[c.x, c.y] = true; q.Enqueue(c); }
            while (q.Count > 0)
            {
                var c = q.Dequeue();
                foreach (var d in Steps)
                {
                    int x = c.x + d.x, y = c.y + d.y;
                    if (x < 0 || y < 0 || x >= w || y >= h || seen[x, y] || g[x, y]) continue;
                    seen[x, y] = true; q.Enqueue(new Vector2Int(x, y));
                }
            }
            foreach (var s in sites)
            {
                bool reached = false;
                foreach (var c in Ring(g, s)) if (seen[c.x, c.y]) { reached = true; break; }
                if (!reached) return false;
            }
            return true;
        }

        /// <summary>Open cells in the footprint and the ring one cell outside it.</summary>
        static IEnumerable<Vector2Int> Ring(bool[,] g, Vector2Int site)
        {
            for (int y = site.y - 1; y <= site.y + 4; y++)
                for (int x = site.x - 1; x <= site.x + 4; x++)
                    if (x >= 0 && y >= 0 && x < g.GetLength(0) && y < g.GetLength(1) && !g[x, y]) yield return new Vector2Int(x, y);
        }

        static readonly Vector2Int[] Steps = { Vector2Int.right, Vector2Int.left, Vector2Int.up, Vector2Int.down };
    }

    /// <summary>Undo record for changes made to the shared definitions (stat jitter, tuning overrides).</summary>
    public sealed class DefUndo
    {
        readonly List<System.Action> steps = new List<System.Action>();
        public void Add(System.Action a) => steps.Add(a);
        public void Restore()
        {
            for (int i = steps.Count - 1; i >= 0; i--) steps[i]();
            steps.Clear();
        }
    }

    /// <summary>
    /// Training-only noise on the game's numbers: every unit's and structure's main stats move by up to ±amount, drawn
    /// per faction per match. A tweak that only wins on exact numbers won't survive it. Restore after the match.
    /// </summary>
    public static class StatJitter
    {
        static readonly string[] UnitFields = { "hp", "damage", "speed", "range", "cooldown", "buildTime", "ore", "flux", "bonusDamage" };
        static readonly string[] BuildingFields = { "hp", "buildTime", "ore", "flux", "damage", "range", "cooldown" };

        public static DefUndo Apply(IEnumerable<FactionDef> factions, System.Random r, float amount)
        {
            var undo = new DefUndo();
            foreach (var f in factions)
            {
                // support units are left out so the draws for every other unit stay what they were before they existed
                foreach (var u in Sorted(f.units)) { if (u.IsSupport) continue; foreach (var field in UnitFields) Jitter(u, field, r, amount, undo); }
                foreach (var b in Sorted(f.buildings)) foreach (var field in BuildingFields) Jitter(b, field, r, amount, undo);
            }
            return undo;
        }

        // dictionary order isn't guaranteed: sort so the same seed always jitters the same stat the same way
        static List<T> Sorted<T>(Dictionary<string, T> d)
        {
            var keys = new List<string>(d.Keys);
            keys.Sort(System.StringComparer.Ordinal);
            var list = new List<T>();
            foreach (var k in keys) list.Add(d[k]);
            return list;
        }

        static void Jitter(object target, string name, System.Random r, float amount, DefUndo undo)
        {
            float k = 1f + amount * (float)(r.NextDouble() * 2 - 1);
            var fi = target.GetType().GetField(name);
            if (fi == null) return;
            var old = fi.GetValue(target);
            if (fi.FieldType == typeof(float))
            {
                float v = (float)old;
                if (v == 0f) return;
                fi.SetValue(target, v * k);
            }
            else if (fi.FieldType == typeof(int))
            {
                int v = (int)old;
                if (v == 0) return;
                fi.SetValue(target, Mathf.RoundToInt(v * k));
            }
            else return;
            undo.Add(() => fi.SetValue(target, old));
        }
    }

    public enum MatchEventKind { Windfall, Depletion, Reinforcements }

    public struct MatchEvent
    {
        public MatchEventKind kind;
        public float time;
        public MatchEvent(MatchEventKind kind, float time) { this.kind = kind; this.time = time; }
    }

    /// <summary>
    /// Mid-match events that hit both sides alike, so a plan has to cope with change. Windfall: both get 150 ore and
    /// 75 flux. Depletion: every ore crystal loses 30%. Reinforcements: both get two light units at their main base.
    /// Forced with -rts-events, they double as mutators ("windfall@0" starts every match rich).
    /// </summary>
    public static class MatchEvents
    {
        public const float Earliest = 240f, Latest = 900f;

        public static List<MatchEvent> Schedule(System.Random r)
        {
            var list = new List<MatchEvent>();
            int n = r.Next(0, 3);
            var kinds = (MatchEventKind[])System.Enum.GetValues(typeof(MatchEventKind));
            for (int i = 0; i < n; i++)
                list.Add(new MatchEvent(kinds[r.Next(kinds.Length)], Mathf.Round(Earliest + (float)r.NextDouble() * (Latest - Earliest))));
            list.Sort((a, b) => a.time.CompareTo(b.time));
            return list;
        }

        /// <summary>"windfall@300,depletion@600". Unknown kinds throw.</summary>
        public static List<MatchEvent> Parse(string s)
        {
            var list = new List<MatchEvent>();
            if (string.IsNullOrEmpty(s)) return list;
            foreach (var part in s.Split(','))
            {
                var bits = part.Trim().Split('@');
                // names only: Enum.TryParse would also take "99" or "1"
                bool named = bits.Length == 2 && bits[0].Trim().Length > 0 && !char.IsDigit(bits[0].Trim()[0]) && bits[0].Trim()[0] != '-';
                if (!named || !System.Enum.TryParse<MatchEventKind>(bits[0].Trim(), true, out var kind) || !System.Enum.IsDefined(typeof(MatchEventKind), kind) ||
                    !float.TryParse(bits[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var t) ||
                    float.IsNaN(t) || float.IsInfinity(t))
                    throw new System.ArgumentException("bad event '" + part + "' (windfall|depletion|reinforcements@seconds)");
                list.Add(new MatchEvent(kind, t));
            }
            list.Sort((a, b) => a.time.CompareTo(b.time));
            return list;
        }

        public static string Describe(List<MatchEvent> events)
        {
            if (events.Count == 0) return "none";
            var parts = new string[events.Count];
            for (int i = 0; i < events.Count; i++) parts[i] = events[i].kind.ToString().ToLowerInvariant() + "@" + events[i].time.ToString("0", System.Globalization.CultureInfo.InvariantCulture);
            return string.Join(",", parts);
        }

        /// <summary>Applies an event to a running match. Both players are treated alike.</summary>
        public static void Fire(World w, MatchEvent e, Player a, Player b)
        {
            switch (e.kind)
            {
                case MatchEventKind.Windfall:
                    foreach (var p in new[] { a, b }) { p.ore += 150f; p.flux += 75f; }
                    break;
                case MatchEventKind.Depletion:
                    foreach (var n in w.resources)
                        if (n != null && !n.depleted && n.type == ResourceType.Ore) n.amount = Mathf.Max(1, Mathf.RoundToInt(n.amount * 0.7f));
                    break;
                case MatchEventKind.Reinforcements:
                    foreach (var p in new[] { a, b })
                    {
                        Building hq = null;
                        foreach (var bl in w.buildings) if (bl.owner == p && bl.alive && bl.complete && bl.def.dropOff) { hq = bl; break; }
                        if (hq == null) continue;
                        UnitDef light = null;
                        foreach (var u in p.faction.units.Values) if (u.role == UnitRole.Light) { light = u; break; }
                        if (light == null) continue;
                        for (int i = 0; i < 2; i++)
                        {
                            var cell = w.grid.NearestFree(w.grid.WorldToCell(hq.Center + new Vector3(3f + i, 0f, 3f)), 8);
                            w.SpawnUnit(light, p, MapGrid.CellCenter(cell));
                        }
                    }
                    break;
            }
        }
    }
}

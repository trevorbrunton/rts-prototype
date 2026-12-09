using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace RTS
{
    /// <summary>
    /// Self-play only (-rts-fights): finds each engagement between the two sides and logs one "RTS aitest fight:" line
    /// when it ends, so FightPredictor's numbers can be fitted from real fights (arXiv build plan item E,
    /// tools/fit_fights.py). Changes nothing in the match.
    ///
    /// Every <see cref="SampleEvery"/> seconds the caller passes every fighting unit (no workers) with its power
    /// (CombatMath.Power) and whether it was hurt in the last <see cref="HotFor"/> seconds. A hurt unit joins the nearest
    /// open engagement within <see cref="JoinRadius"/> of its centre, or starts one. Each sample, every fighting unit of
    /// either side within <see cref="ContactRadius"/> of an engagement's centre joins it too, with its power at that moment
    /// (reinforcements count when they arrive). An engagement ends after <see cref="QuietFor"/> seconds with no hurt unit
    /// in it. Its line gives each side's committed power, the power at first contact, the share of committed power still
    /// standing, and how many turrets of each side were in reach (fights at a turret are left out of the fit).
    /// Pure numbers, no scene, so the rules are tested on their own (FightLogTests).
    /// </summary>
    public sealed class FightLog
    {
        public const float SampleEvery = 1f;
        public const float HotFor = 2f;
        public const float JoinRadius = 12f;
        public const float ContactRadius = 10f;
        public const float QuietFor = 6f;

        public struct Combatant
        {
            public int id, side;     // side 0 or 1
            public float x, z, power;
            public bool hot;         // hurt in the last HotFor seconds
        }

        public struct Turret { public int side; public float x, z; }

        /// <summary>One finished engagement.</summary>
        public sealed class Fight
        {
            public float start, end, cx, cz;
            public readonly float[] committed = new float[2], first = new float[2], left = new float[2];
            public readonly int[] units = new int[2], lost = new int[2], turrets = new int[2];
            public bool unfinished;

            public float ShareLeft(int side) => committed[side] > 0f ? Mathf.Clamp01(left[side] / committed[side]) : 0f;

            /// <summary>0 or 1: the side keeping the larger share of what it committed; -1 when even (both wiped, or equal).</summary>
            public int Winner
            {
                get
                {
                    float a = ShareLeft(0), b = ShareLeft(1);
                    return Mathf.Abs(a - b) < 0.01f ? -1 : a > b ? 0 : 1;
                }
            }

            public string Line(int seed)
            {
                var c = CultureInfo.InvariantCulture;
                string F(float v) => v.ToString("0.###", c);
                return "seed=" + seed + " t=" + start.ToString("0", c) + " dur=" + (end - start).ToString("0", c) +
                       " p0=" + F(committed[0]) + " p1=" + F(committed[1]) + " first0=" + F(first[0]) + " first1=" + F(first[1]) +
                       " left0=" + F(ShareLeft(0)) + " left1=" + F(ShareLeft(1)) + " n0=" + units[0] + " n1=" + units[1] +
                       " lost0=" + lost[0] + " lost1=" + lost[1] + " turrets0=" + turrets[0] + " turrets1=" + turrets[1] +
                       " winner=" + (Winner < 0 ? "even" : "p" + Winner) + (unfinished ? " unfinished=1" : "");
            }
        }

        sealed class Open
        {
            public readonly Fight fight = new Fight();
            public float cx, cz, lastHot;
            public readonly Dictionary<int, int> side = new Dictionary<int, int>();       // unit id -> side, everyone who joined
            public readonly Dictionary<int, float> joined = new Dictionary<int, float>(); // unit id -> power when it joined
            public readonly HashSet<int> hotNow = new HashSet<int>();
        }

        readonly List<Open> open = new List<Open>();
        readonly Dictionary<int, Open> inFight = new Dictionary<int, Open>();   // unit id -> the open engagement it is in (one at most)
        readonly Dictionary<int, Combatant> alive = new Dictionary<int, Combatant>();
        float nextSample;

        public bool Due(float now) => now >= nextSample;

        /// <summary>
        /// One sample. <paramref name="units"/>: every living fighting unit of both sides now. Returns the engagements
        /// that ended at this sample (possibly none).
        /// </summary>
        public List<Fight> Sample(float now, IReadOnlyList<Combatant> units, IReadOnlyList<Turret> turrets)
        {
            nextSample = now + SampleEvery;
            alive.Clear();
            foreach (var u in units) alive[u.id] = u;

            foreach (var o in open) o.hotNow.Clear();
            // hurt units join the nearest open engagement, or start one where they stand
            foreach (var u in units)
            {
                if (!u.hot) continue;
                // a unit already in an engagement stays in it; otherwise the nearest one in reach
                inFight.TryGetValue(u.id, out var best);
                float bestD = JoinRadius * JoinRadius;
                if (best == null)
                    foreach (var o in open)
                    {
                        float d = Sq(u.x - o.cx, u.z - o.cz);
                        if (d <= bestD) { bestD = d; best = o; }
                    }
                if (best == null)
                {
                    best = new Open { cx = u.x, cz = u.z };
                    best.fight.start = now;
                    open.Add(best);
                }
                best.hotNow.Add(u.id);
                best.lastHot = now;
                Join(best, u, now);
            }
            foreach (var o in open)
            {
                if (o.hotNow.Count > 0)
                {
                    // the centre follows the fighting
                    float sx = 0f, sz = 0f;
                    foreach (var id in o.hotNow) { var u = alive[id]; sx += u.x; sz += u.z; }
                    o.cx = sx / o.hotNow.Count; o.cz = sz / o.hotNow.Count;
                }
                if (o.lastHot < now) continue;   // only a live fight pulls in more units
                float r2 = ContactRadius * ContactRadius;
                foreach (var u in units) if (Sq(u.x - o.cx, u.z - o.cz) <= r2) Join(o, u, now);
                for (int side = 0; side < 2; side++)
                    o.fight.turrets[side] = Mathf.Max(o.fight.turrets[side], CountTurrets(turrets, side, o.cx, o.cz, r2));
            }

            var done = new List<Fight>();
            for (int i = open.Count - 1; i >= 0; i--)
            {
                var o = open[i];
                if (now - o.lastHot < QuietFor) continue;
                open.RemoveAt(i);
                var f = Close(o, o.lastHot);
                if (f != null) done.Add(f);
            }
            done.Reverse();
            return done;
        }

        /// <summary>The match is over: closes every open engagement (marked unfinished) and returns them.</summary>
        public List<Fight> Flush(float now, IReadOnlyList<Combatant> units)
        {
            alive.Clear();
            foreach (var u in units) alive[u.id] = u;
            var done = new List<Fight>();
            foreach (var o in open)
            {
                var f = Close(o, now);
                if (f == null) continue;
                f.unfinished = true;
                done.Add(f);
            }
            open.Clear();
            inFight.Clear();
            return done;
        }

        void Join(Open o, Combatant u, float now)
        {
            if (inFight.ContainsKey(u.id)) return;   // in this engagement already, or in another one
            inFight[u.id] = o;
            o.side[u.id] = u.side;
            o.joined[u.id] = u.power;
            o.fight.committed[u.side] += u.power;
            o.fight.units[u.side]++;
            if (now <= o.fight.start) o.fight.first[u.side] += u.power;   // in reach at the first sample: power at contact
        }

        Fight Close(Open o, float end)
        {
            foreach (var id in o.side.Keys) inFight.Remove(id);
            var f = o.fight;
            // a real fight: both sides put something in
            if (f.committed[0] <= 0f || f.committed[1] <= 0f) return null;
            f.end = end; f.cx = o.cx; f.cz = o.cz;
            foreach (var kv in o.side)
            {
                if (alive.TryGetValue(kv.Key, out var u)) f.left[kv.Value] += Mathf.Min(u.power, o.joined[kv.Key]);
                else f.lost[kv.Value]++;
            }
            return f;
        }

        static int CountTurrets(IReadOnlyList<Turret> turrets, int side, float cx, float cz, float r2)
        {
            int n = 0;
            foreach (var t in turrets) if (t.side == side && Sq(t.x - cx, t.z - cz) <= r2) n++;
            return n;
        }

        static float Sq(float dx, float dz) => dx * dx + dz * dz;
    }
}

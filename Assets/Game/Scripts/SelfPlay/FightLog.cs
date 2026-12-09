using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace RTS
{
    /// <summary>
    /// Self-play only (-rts-fights): finds each engagement between the two sides and logs one "RTS aitest fight:" line
    /// when it ends, so FightPredictor's numbers can be fitted from real fights (arXiv build plan item E,
    /// tools/fit_fights.py). Reads the match and changes nothing in it.
    ///
    /// Every <see cref="SampleEvery"/> seconds the caller passes every fighting unit (no workers) with its power
    /// (CombatMath.Power) and whether it was hurt in the last <see cref="HotFor"/> seconds.
    /// - A hurt unit belongs to the engagement it is already in while it stays within <see cref="JoinRadius"/> of its
    ///   centre. Otherwise it joins the nearest open engagement within JoinRadius, or starts one where it stands.
    /// - Each engagement's centre is the middle of its hurt units. Two open engagements whose centres come within
    ///   JoinRadius merge into one.
    /// - While an engagement has hurt units, every fighting unit of either side within <see cref="ContactRadius"/> of its
    ///   centre joins it (reinforcements count when they arrive), unless it is fighting in another one right now.
    /// - A unit's power when it joins is its power at the sample before, so the first second of damage still counts, and
    ///   a unit that was in reach at the sample before and died before this one still joins (as lost).
    /// - An engagement ends after <see cref="QuietFor"/> seconds with no hurt unit in it. One still open when the match
    ///   ends is logged too, marked unfinished.
    /// Its line gives each side's committed power, its power at first contact, the share of committed power still
    /// standing, units lost, and the turrets of each side that could reach the fight (the fit leaves those out).
    /// Damage from faction powers isn't told apart: a power used in a fight counts like any other damage there.
    /// Pure numbers, no scene, so the rules are tested on their own (FightLogTests).
    /// </summary>
    public sealed class FightLog
    {
        public const float SampleEvery = 0.5f;
        public const float HotFor = 2f;
        public const float JoinRadius = 12f;
        public const float ContactRadius = 13f;
        public const float QuietFor = 6f;

        public struct Combatant
        {
            public int id, side;     // side 0 or 1
            public float x, z, power;
            public bool hot;         // hurt in the last HotFor seconds
        }

        /// <summary>A finished structure with a gun, and how far it shoots.</summary>
        public struct Turret { public int side; public float x, z, range; }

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
                return "seed=" + seed + " t=" + start.ToString("0.#", c) + " dur=" + (end - start).ToString("0.#", c) +
                       " p0=" + F(committed[0]) + " p1=" + F(committed[1]) + " first0=" + F(first[0]) + " first1=" + F(first[1]) +
                       " left0=" + F(ShareLeft(0)) + " left1=" + F(ShareLeft(1)) + " n0=" + units[0] + " n1=" + units[1] +
                       " lost0=" + lost[0] + " lost1=" + lost[1] + " turrets0=" + turrets[0] + " turrets1=" + turrets[1] +
                       " winner=" + (Winner < 0 ? "even" : "p" + Winner) + (unfinished ? " unfinished=1" : "");
            }
        }

        sealed class Member
        {
            public int side; public float power; public bool atFirst;
            /// <summary>Power when it moved on to another engagement (what it kept from this one); negative while it is still here.</summary>
            public float leftAt = -1f;
            /// <summary>When it moved on, in the order of all departures (a merge keeps the later of two).</summary>
            public int leftOrder = -1;
            /// <summary>When it joined (power is its power then); a merge keeps the earlier join.</summary>
            public float joinedAt;
        }

        sealed class Open
        {
            public float start, cx, cz, lastHot;
            public readonly int[] turrets = new int[2];
            public readonly Dictionary<int, Member> members = new Dictionary<int, Member>();
            public readonly HashSet<int> hotNow = new HashSet<int>();
        }

        readonly List<Open> open = new List<Open>();
        readonly Dictionary<int, Open> current = new Dictionary<int, Open>();   // unit id -> the open engagement it fights in now
        readonly Dictionary<int, Combatant> alive = new Dictionary<int, Combatant>();
        Dictionary<int, Combatant> before = new Dictionary<int, Combatant>();   // the sample before
        float nextSample;

        public bool Due(float now) => now >= nextSample;

        /// <summary>
        /// One sample. <paramref name="units"/>: every living fighting unit of both sides now. Returns the engagements
        /// that ended at this sample (possibly none), oldest first.
        /// </summary>
        public List<Fight> Sample(float now, IReadOnlyList<Combatant> units, IReadOnlyList<Turret> turrets)
        {
            nextSample = now + SampleEvery;
            alive.Clear();
            foreach (var u in units) alive[u.id] = u;
            foreach (var o in open) o.hotNow.Clear();

            float join2 = JoinRadius * JoinRadius, contact2 = ContactRadius * ContactRadius;
            foreach (var u in units)
            {
                if (!u.hot) continue;
                // it stays in its engagement while it fights near it; otherwise the nearest one in reach, or a new one
                current.TryGetValue(u.id, out var best);
                if (best != null && Sq(u.x - best.cx, u.z - best.cz) > join2) best = null;
                if (best == null)
                {
                    float bestD = join2;
                    foreach (var o in open)
                    {
                        float d = Sq(u.x - o.cx, u.z - o.cz);
                        if (d <= bestD) { bestD = d; best = o; }
                    }
                }
                if (best == null)
                {
                    best = new Open { start = now, cx = u.x, cz = u.z };
                    open.Add(best);
                }
                best.hotNow.Add(u.id);
                best.lastHot = now;
                MoveTo(best, u);
                Join(best, u.id, u.side, PowerBefore(u), now);
            }
            // a unit killed since the sample before, in no engagement yet, with an enemy unit in reach of where it stood:
            // a fight too quick for anyone to be seen hurt (a one-sided wipe). It keeps a nearby engagement going or starts
            // one there, and the loop below adds it as lost.
            foreach (var kv in before)
            {
                var d = kv.Value;
                if (alive.ContainsKey(d.id) || current.ContainsKey(d.id) || !EnemyNear(units, d, contact2)) continue;
                Open at = null; float bestD = join2;
                foreach (var o in open)
                {
                    float dist = Sq(d.x - o.cx, d.z - o.cz);
                    if (dist <= bestD) { bestD = dist; at = o; }
                }
                if (at == null) { at = new Open { start = now, cx = d.x, cz = d.z }; open.Add(at); }
                at.lastHot = now;
            }
            foreach (var o in open)
            {
                if (o.hotNow.Count == 0) continue;
                float sx = 0f, sz = 0f;
                foreach (var id in o.hotNow) { var u = alive[id]; sx += u.x; sz += u.z; }
                o.cx = sx / o.hotNow.Count; o.cz = sz / o.hotNow.Count;   // the centre follows the fighting
            }
            Merge(join2);
            foreach (var o in open)
            {
                if (o.lastHot < now) continue;   // only a live fight pulls in more units
                foreach (var u in units)
                {
                    if (Sq(u.x - o.cx, u.z - o.cz) > contact2) continue;
                    if (current.TryGetValue(u.id, out var other) && other != o && other.lastHot >= now) continue;   // fighting elsewhere now
                    MoveTo(o, u);
                    Join(o, u.id, u.side, PowerBefore(u), now);
                }
                // units in reach at the sample before that died since: they fought here and were lost
                foreach (var kv in before)
                {
                    var u = kv.Value;
                    if (alive.ContainsKey(u.id) || o.members.ContainsKey(u.id) || Sq(u.x - o.cx, u.z - o.cz) > contact2) continue;
                    if (current.TryGetValue(u.id, out var other) && other != o) continue;   // it fell in another engagement
                    current[u.id] = o;
                    Join(o, u.id, u.side, u.power, now);
                }
                TurretPeak(o, turrets);
            }

            var done = new List<Fight>();
            for (int i = 0; i < open.Count; i++)
            {
                var o = open[i];
                if (now - o.lastHot < QuietFor) continue;
                open.RemoveAt(i--);
                var f = Close(o, o.lastHot);
                if (f != null) done.Add(f);
            }
            before = new Dictionary<int, Combatant>(alive);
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
            current.Clear();
            return done;
        }

        /// <summary>The unit fights in <paramref name="to"/> from now on. If it was in another open engagement, that one keeps
        /// the unit as it was at the sample before, so what happens to it next isn't charged there too.</summary>
        void MoveTo(Open to, Combatant u)
        {
            if (current.TryGetValue(u.id, out var from) && from != to && from.members.TryGetValue(u.id, out var m) && m.leftAt < 0f)
            {
                m.leftAt = Mathf.Min(PowerBefore(u), m.power);
                m.leftOrder = ++departures;
            }
            if (to.members.TryGetValue(u.id, out var back)) back.leftAt = -1f;   // back where it was: its fate counts here again
            current[u.id] = to;
        }

        int departures;

        float PowerBefore(Combatant u) => before.TryGetValue(u.id, out var b) ? Mathf.Max(b.power, u.power) : u.power;

        static void Join(Open o, int id, int side, float power, float now)
        {
            if (o.members.ContainsKey(id)) return;
            o.members[id] = new Member { side = side, power = power, atFirst = now <= o.start, joinedAt = now };
        }

        void Merge(float join2)
        {
            for (int i = 0; i < open.Count; i++)
                for (int j = open.Count - 1; j > i; j--)
                {
                    Open a = open[i], b = open[j];
                    if (Sq(a.cx - b.cx, a.cz - b.cz) > join2) continue;
                    // b joins a: the older start, the later last hit, everyone in either
                    // only the older engagement's first contact counts as first contact
                    if (b.start < a.start)
                    {
                        a.start = b.start;
                        foreach (var m in a.members.Values) m.atFirst = false;
                    }
                    else if (b.start > a.start) foreach (var m in b.members.Values) m.atFirst = false;
                    a.lastHot = Mathf.Max(a.lastHot, b.lastHot);
                    foreach (var kv in b.members)
                    {
                        if (!a.members.TryGetValue(kv.Key, out var mine)) a.members[kv.Key] = kv.Value;
                        else
                        {
                            var theirs = kv.Value;
                            if (theirs.leftAt < 0f) mine.leftAt = -1f;   // it left a for b and was still in b: its fate counts here
                            else if (mine.leftAt >= 0f && theirs.leftOrder > mine.leftOrder)
                            {
                                mine.leftAt = theirs.leftAt;   // it left both: what it kept is what it had when it left the later one
                                mine.leftOrder = theirs.leftOrder;
                            }
                            if (theirs.joinedAt < mine.joinedAt)
                            {
                                mine.power = theirs.power;   // it was in b first: what it brought counts from then
                                mine.joinedAt = theirs.joinedAt;
                            }
                            mine.atFirst |= theirs.atFirst;   // b's flags are already cleared unless it started at the merged start
                        }
                    }
                    foreach (var id in b.hotNow) a.hotNow.Add(id);
                    for (int s = 0; s < 2; s++) a.turrets[s] = Mathf.Max(a.turrets[s], b.turrets[s]);
                    var ids = new List<int>();
                    foreach (var kv in current) if (kv.Value == b) ids.Add(kv.Key);
                    foreach (var id in ids) current[id] = a;
                    open.RemoveAt(j);
                    if (a.hotNow.Count > 0)
                    {
                        float sx = 0f, sz = 0f;
                        foreach (var id in a.hotNow) { var u = alive[id]; sx += u.x; sz += u.z; }
                        a.cx = sx / a.hotNow.Count; a.cz = sz / a.hotNow.Count;
                    }
                }
        }

        // the most turrets of each side that could reach the fight at any one sample
        readonly int[] seen = new int[2];
        void TurretPeak(Open o, IReadOnlyList<Turret> turrets)
        {
            seen[0] = seen[1] = 0;
            foreach (var t in turrets)
            {
                float reach = ContactRadius + Mathf.Max(0f, t.range);
                if (Sq(t.x - o.cx, t.z - o.cz) <= reach * reach) seen[t.side]++;
            }
            for (int s = 0; s < 2; s++) o.turrets[s] = Mathf.Max(o.turrets[s], seen[s]);
        }

        Fight Close(Open o, float end)
        {
            var ids = new List<int>();
            foreach (var kv in current) if (kv.Value == o) ids.Add(kv.Key);
            foreach (var id in ids) current.Remove(id);
            var f = new Fight { start = o.start, end = end, cx = o.cx, cz = o.cz };
            foreach (var kv in o.members)
            {
                var m = kv.Value;
                f.committed[m.side] += m.power;
                f.units[m.side]++;
                if (m.atFirst) f.first[m.side] += m.power;
                if (m.leftAt >= 0f) f.left[m.side] += m.leftAt;   // moved on to another fight alive
                else if (alive.TryGetValue(kv.Key, out var u)) f.left[m.side] += Mathf.Min(u.power, m.power);
                else f.lost[m.side]++;
            }
            for (int s = 0; s < 2; s++) f.turrets[s] = o.turrets[s];
            // a real fight: both sides put something in
            return f.committed[0] > 0f && f.committed[1] > 0f ? f : null;
        }

        static bool EnemyNear(IReadOnlyList<Combatant> units, Combatant d, float reach2)
        {
            foreach (var u in units) if (u.side != d.side && Sq(u.x - d.x, u.z - d.z) <= reach2) return true;
            return false;
        }

        static float Sq(float dx, float dz) => dx * dx + dz * dz;
    }
}

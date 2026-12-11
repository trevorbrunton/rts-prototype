using System.Collections.Generic;
using UnityEngine;

namespace RTS
{
    /// <summary>Walkability grid (1 world unit per cell) with A* pathfinding and path smoothing.</summary>
    public class MapGrid
    {
        public readonly int w, h;
        readonly byte[] blocked; // 0 free, 1 terrain, 2 structure, 3 resource

        // A* working arrays, reused between searches
        readonly float[] g;
        readonly int[] parent;
        readonly int[] stamp;
        readonly bool[] closed;
        readonly List<Vector3> cells = new List<Vector3>();
        int searchId;
        readonly List<(float f, int idx)> heap = new List<(float, int)>();

        public MapGrid(int w, int h)
        {
            this.w = w; this.h = h;
            int n = w * h;
            blocked = new byte[n]; g = new float[n]; parent = new int[n]; stamp = new int[n]; closed = new bool[n];
        }

        public bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < w && y < h;
        public bool IsBlocked(int x, int y) => !InBounds(x, y) || blocked[y * w + x] != 0;
        public bool IsBlocked(Vector2Int c) => IsBlocked(c.x, c.y);
        public byte Kind(int x, int y) => InBounds(x, y) ? blocked[y * w + x] : (byte)1;

        public void SetRect(int x0, int y0, int sx, int sy, byte value)
        {
            for (int y = y0; y < y0 + sy; y++)
                for (int x = x0; x < x0 + sx; x++)
                    if (InBounds(x, y))
                    {
                        int i = y * w + x;
                        if ((blocked[i] == 1) != (value == 1)) regionsDirty = true;   // rock added or removed
                        blocked[i] = value;
                    }
        }

        public bool IsRectFree(int x0, int y0, int sx, int sy)
        {
            for (int y = y0; y < y0 + sy; y++)
                for (int x = x0; x < x0 + sx; x++)
                    if (IsBlocked(x, y)) return false;
            return true;
        }

        public Vector2Int WorldToCell(Vector3 p) => new Vector2Int(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.z));
        public static Vector3 CellCenter(Vector2Int c) => new Vector3(c.x + 0.5f, 0f, c.y + 0.5f);
        public bool IsBlockedWorld(Vector3 p) => IsBlocked(WorldToCell(p));

        public Vector2Int NearestFree(Vector2Int c, int maxR = 12)
        {
            if (!IsBlocked(c)) return c;
            for (int r = 1; r <= maxR; r++)
            {
                Vector2Int best = c; float bestD = float.MaxValue; bool found = false;
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Mathf.Abs(dx) != r && Mathf.Abs(dy) != r) continue;
                        int x = c.x + dx, y = c.y + dy;
                        if (IsBlocked(x, y)) continue;
                        float d = dx * dx + dy * dy;
                        if (d < bestD) { bestD = d; best = new Vector2Int(x, y); found = true; }
                    }
                if (found) return best;
            }
            return c;
        }

        /// <summary>
        /// Whether a free cell opens onto at least <paramref name="room"/> free cells (4-connected, itself included): a
        /// unit put there can walk away, rather than sit in a small pocket walled in by structures or rock.
        /// </summary>
        public bool HasWayOut(Vector2Int c, int room)
        {
            if (IsBlocked(c)) return false;
            wayOutSeen.Clear(); wayOutQueue.Clear();
            int start = c.y * w + c.x;
            wayOutSeen.Add(start); wayOutQueue.Enqueue(start);
            while (wayOutQueue.Count > 0)
            {
                if (wayOutSeen.Count >= room) return true;
                int cur = wayOutQueue.Dequeue();
                int cx = cur % w, cy = cur / w;
                for (int k = 0; k < 4; k++)
                {
                    int nx = cx + DX[k], ny = cy + DY[k];
                    if (IsBlocked(nx, ny)) continue;
                    int ni = ny * w + nx;
                    if (wayOutSeen.Add(ni)) wayOutQueue.Enqueue(ni);
                }
            }
            return wayOutSeen.Count >= room;
        }
        // terrain regions: cells joined through anything but rock (structures and ore can go away, rock can't)
        int[] region;
        int mainRegion = -1;
        bool regionsDirty = true;

        /// <summary>
        /// Whether a cell is on the main ground: not rock, and joined to the largest stretch of non-rock ground. A
        /// sealed rock pocket fails however roomy it is. Structures don't cut the ground (they can be destroyed), so a
        /// structure's own footprint counts. Recomputed lazily after rock is added or removed (SetRect).
        /// </summary>
        public bool OnMainGround(Vector2Int c)
        {
            if (!InBounds(c.x, c.y) || blocked[c.y * w + c.x] == 1) return false;
            if (regionsDirty) LabelRegions();
            return region[c.y * w + c.x] == mainRegion;
        }

        void LabelRegions()
        {
            region ??= new int[w * h];
            for (int i = 0; i < region.Length; i++) region[i] = -1;
            var queue = new Queue<int>();
            int next = 0, bestSize = -1;
            mainRegion = -1;
            for (int start = 0; start < region.Length; start++)
            {
                if (region[start] >= 0 || blocked[start] == 1) continue;
                int id = next++, size = 0;
                region[start] = id; queue.Enqueue(start);
                while (queue.Count > 0)
                {
                    int cur = queue.Dequeue(); size++;
                    int cx = cur % w, cy = cur / w;
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = cx + DX[k], ny = cy + DY[k];
                        if (!InBounds(nx, ny)) continue;
                        int ni = ny * w + nx;
                        if (region[ni] >= 0 || blocked[ni] == 1) continue;
                        region[ni] = id; queue.Enqueue(ni);
                    }
                }
                if (size > bestSize) { bestSize = size; mainRegion = id; }
            }
            regionsDirty = false;
        }
        readonly HashSet<int> wayOutSeen = new HashSet<int>();
        readonly Queue<int> wayOutQueue = new Queue<int>();

        /// <summary>Clear straight line between two points (sampled), used for path smoothing.</summary>
        public bool LineOfSight(Vector3 a, Vector3 b)
        {
            Vector3 d = b - a; d.y = 0;
            float len = d.magnitude;
            int steps = Mathf.CeilToInt(len / 0.3f);
            for (int i = 1; i <= steps; i++)
            {
                Vector3 p = a + d * (i / (float)steps);
                // The clearance square spans at most two columns and two rows, including the centre cell.
                int left = Mathf.FloorToInt(p.x - 0.3f), right = Mathf.FloorToInt(p.x + 0.3f);
                int bottom = Mathf.FloorToInt(p.z - 0.3f), top = Mathf.FloorToInt(p.z + 0.3f);
                if (!InBounds(left, bottom) || !InBounds(right, top)) return false;
                int lo = bottom * w, hi = top * w;
                if (blocked[lo + left] != 0 || blocked[lo + right] != 0 ||
                    blocked[hi + left] != 0 || blocked[hi + right] != 0) return false;
            }
            return true;
        }

        static readonly int[] DX = { 1, -1, 0, 0, 1, 1, -1, -1 };
        static readonly int[] DY = { 0, 0, 1, -1, 1, -1, 1, -1 };
        static readonly float[] COST = { 1, 1, 1, 1, 1.4142f, 1.4142f, 1.4142f, 1.4142f };

        /// <summary>Writes waypoints to the goal or the closest reachable cell, excluding the start.</summary>
        public void FindPath(Vector3 from, Vector3 to, List<Vector3> result)
        {
            result.Clear();
            Vector2Int s = NearestFree(WorldToCell(from));
            if (IsBlocked(s)) return;
            Vector2Int goal = WorldToCell(to);
            goal.Clamp(Vector2Int.zero, new Vector2Int(w - 1, h - 1));
            Vector2Int t = NearestFree(goal);
            Vector3 finalPoint = IsBlockedWorld(to) ? CellCenter(t) : new Vector3(to.x, 0, to.z);

            if (!IsBlockedWorld(from) && LineOfSight(from, finalPoint)) { result.Add(finalPoint); return; }
            if (s == t) { result.Add(finalPoint); return; }

            searchId++;
            heap.Clear();
            int si = s.y * w + s.x, ti = t.y * w + t.x;
            Touch(si); g[si] = 0; parent[si] = -1;
            Push(Heuristic(s.x, s.y, t), si);
            int expansions = 0, bestIdx = si; float bestH = float.MaxValue;

            while (heap.Count > 0 && expansions < 30000)
            {
                int cur = Pop();
                if (closed[cur]) continue;
                closed[cur] = true; expansions++;
                int cx = cur % w, cy = cur / w;
                float hcur = Heuristic(cx, cy, t);
                if (hcur < bestH) { bestH = hcur; bestIdx = cur; }
                if (cur == ti) { bestIdx = cur; break; }
                for (int k = 0; k < 8; k++)
                {
                    int nx = cx + DX[k], ny = cy + DY[k];
                    if (IsBlocked(nx, ny)) continue;
                    if (k >= 4 && (IsBlocked(cx + DX[k], cy) || IsBlocked(cx, cy + DY[k]))) continue; // no corner cutting
                    int ni = ny * w + nx;
                    Touch(ni);
                    if (closed[ni]) continue;
                    float ng = g[cur] + COST[k];
                    if (ng < g[ni])
                    {
                        g[ni] = ng; parent[ni] = cur;
                        Push(ng + Heuristic(nx, ny, t), ni);
                    }
                }
            }

            // Walk back from the goal (or the closest reachable cell)
            cells.Clear();
            int idx = bestIdx;
            while (idx != -1 && idx != si) { cells.Add(CellCenter(new Vector2Int(idx % w, idx / w))); idx = parent[idx]; }
            cells.Reverse();
            if (bestIdx == ti) cells.Add(finalPoint);
            if (cells.Count == 0) return;

            // String-pull smoothing: from each anchor, extend as far as there is a clear straight line
            Vector3 anchor = from;
            int i = 0;
            while (i < cells.Count)
            {
                int far = i;
                for (int j = i + 1; j < cells.Count && j < i + 40; j++)
                {
                    if (LineOfSight(anchor, cells[j])) far = j;
                    else break;
                }
                result.Add(cells[far]);
                anchor = cells[far];
                i = far + 1;
            }
        }

        void Touch(int i)
        {
            if (stamp[i] != searchId) { stamp[i] = searchId; g[i] = float.MaxValue; closed[i] = false; parent[i] = -1; }
        }

        static float Heuristic(int x, int y, Vector2Int t)
        {
            int dx = Mathf.Abs(x - t.x), dy = Mathf.Abs(y - t.y);
            return (dx + dy) + (1.4142f - 2f) * Mathf.Min(dx, dy);
        }

        void Push(float f, int idx)
        {
            heap.Add((f, idx));
            int c = heap.Count - 1;
            while (c > 0)
            {
                int p = (c - 1) / 2;
                if (heap[p].f <= heap[c].f) break;
                (heap[p], heap[c]) = (heap[c], heap[p]);
                c = p;
            }
        }

        int Pop()
        {
            int top = heap[0].idx;
            int last = heap.Count - 1;
            heap[0] = heap[last];
            heap.RemoveAt(last);
            int c = 0;
            while (true)
            {
                int l = c * 2 + 1, r = l + 1, m = c;
                if (l < heap.Count && heap[l].f < heap[m].f) m = l;
                if (r < heap.Count && heap[r].f < heap[m].f) m = r;
                if (m == c) break;
                (heap[m], heap[c]) = (heap[c], heap[m]);
                c = m;
            }
            return top;
        }
    }
}

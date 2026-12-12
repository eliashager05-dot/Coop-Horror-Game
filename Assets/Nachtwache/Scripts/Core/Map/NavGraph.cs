using System;
using System.Collections.Generic;

namespace Nachtwache.Core.Map
{
    /// <summary>
    /// Navigation graph over grid cells of all storeys (enemy pathfinding, noise
    /// propagation). Stair cells exist on two storeys and are canonicalised to the
    /// stair's lower storey so a staircase is a single corridor.
    /// Node id = storey * W * D + z * W + x.
    /// </summary>
    public sealed class NavGraph
    {
        public readonly MapData Map;
        private readonly int _w, _d, _layer;
        public readonly int Size;
        private readonly float[] _g;
        private readonly int[] _came;
        private readonly uint[] _stamp, _closed;
        private uint _gen = 1;
        private readonly List<(int id, float cost)> _nbBuf = new List<(int id, float cost)>(16);

        public NavGraph(MapData map)
        {
            Map = map;
            _w = map.W;
            _d = map.D;
            _layer = _w * _d;
            Size = _layer * map.StoreyCount;
            _g = new float[Size];
            _came = new int[Size];
            _stamp = new uint[Size];
            _closed = new uint[Size];
        }

        public int Id(int storey, int x, int z) => storey * _layer + z * _w + x;

        public void Decode(int id, out int storey, out int x, out int z)
        {
            storey = id / _layer;
            int r = id - storey * _layer;
            x = r % _w;
            z = r / _w;
        }

        /// <summary>Walkable for navigation (doors count regardless of state; exits never).</summary>
        public bool Walkable(int storey, int x, int z)
        {
            var k = Map.KindAt(storey, x, z);
            if (k == CellKind.Floor) return !Map.IsPropBlocked(storey, x, z);
            return k == CellKind.Door || k == CellKind.Stair;
        }

        public int Canonical(int storey, int x, int z)
        {
            var st = Map.StairAt(x, z);
            if (st != null && Map.KindAt(storey, x, z) == CellKind.Stair) return Id(st.Lower, x, z);
            return Id(storey, x, z);
        }

        /// <summary>Canonical node for a body at a world position (or -1).</summary>
        public int NodeAt(int storey, float wx, float wz)
        {
            int x = (int)MathF.Floor(wx), z = (int)MathF.Floor(wz);
            var st = Map.StairAt(x, z);
            if (st != null && (storey == st.Lower || storey == st.Upper)) return Id(st.Lower, x, z);
            if (Walkable(storey, x, z)) return Canonical(storey, x, z);
            // bodies may overlap a blocked cell slightly – use the nearest walkable neighbour
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                    if ((dx != 0 || dz != 0) && Walkable(storey, x + dx, z + dz)) return Canonical(storey, x + dx, z + dz);
            return -1;
        }

        /// <summary>World position of a node centre (y interpolated on stairs).</summary>
        public void NodePos(int id, out float x, out float y, out float z, out int storey)
        {
            Decode(id, out storey, out int cx, out int cz);
            x = cx + 0.5f;
            z = cz + 0.5f;
            y = Map.HeightAt(x, z, storey);
        }

        /// <summary>Neighbours of a node. doorCost returns extra cost (or +inf = impassable).</summary>
        public List<(int id, float cost)> Neighbors(int id, Func<Door, float> doorCost)
        {
            _nbBuf.Clear();
            Decode(id, out int storey, out int x, out int z);
            var st = Map.StairAt(x, z);
            bool onStair = st != null && Map.KindAt(storey, x, z) == CellKind.Stair;
            int sCount = onStair ? 2 : 1;
            for (int si = 0; si < sCount; si++)
            {
                int s = onStair ? (si == 0 ? st.Lower : st.Upper) : storey;
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dz == 0) continue;
                        int nx = x + dx, nz = z + dz;
                        if (!Walkable(s, nx, nz)) continue;
                        bool diag = dx != 0 && dz != 0;
                        var nk = Map.KindAt(s, nx, nz);
                        if (diag)
                        {
                            if (onStair || nk == CellKind.Stair || nk == CellKind.Door) continue;
                            if (Map.KindAt(s, x, z) == CellKind.Door) continue;
                            if (!Walkable(s, x + dx, z) || !Walkable(s, x, z + dz)) continue;
                            if (Map.KindAt(s, x + dx, z) == CellKind.Door || Map.KindAt(s, x, z + dz) == CellKind.Door) continue;
                        }
                        float cost = diag ? 1.41421356f : 1f;
                        if (nk == CellKind.Door)
                        {
                            float extra = doorCost != null ? doorCost(Map.DoorAt(s, nx, nz)) : 0f;
                            if (float.IsPositiveInfinity(extra)) continue;
                            cost += extra;
                        }
                        int nid = Canonical(s, nx, nz);
                        if (nid != id) _nbBuf.Add((nid, cost));
                    }
            }
            return _nbBuf;
        }

        public float Heuristic(int a, int b)
        {
            Decode(a, out int sa, out int ax, out int az);
            Decode(b, out int sb, out int bx, out int bz);
            float dx = Math.Abs(ax - bx), dz = Math.Abs(az - bz);
            return MathF.Max(dx, dz) + 0.41421356f * MathF.Min(dx, dz) + Math.Abs(sa - sb) * 4f;
        }

        /// <summary>A* search. Returns node ids from start (exclusive) to goal (inclusive), or null.</summary>
        public List<int> FindPath(int start, int goal, Func<Door, float> doorCost, int maxExpand = 6000)
        {
            if (start < 0 || goal < 0) return null;
            if (start == goal) return new List<int>();
            uint gen = ++_gen;
            var heap = new MinHeap();
            _stamp[start] = gen;
            _g[start] = 0;
            _came[start] = -1;
            heap.Push(start, Heuristic(start, goal));
            int expanded = 0;
            while (heap.Count > 0)
            {
                int cur = heap.Pop(out _);
                if (cur == goal)
                {
                    var path = new List<int>();
                    int n = goal;
                    while (n != start && n != -1) { path.Add(n); n = _came[n]; }
                    path.Reverse();
                    return path;
                }
                if (_closed[cur] == gen) continue;
                _closed[cur] = gen;
                if (++expanded > maxExpand) return null;
                var nbs = Neighbors(cur, doorCost);
                for (int i = 0; i < nbs.Count; i++)
                {
                    var (nb, cost) = nbs[i];
                    float ng = _g[cur] + cost;
                    if (_stamp[nb] != gen || ng < _g[nb])
                    {
                        _stamp[nb] = gen;
                        _g[nb] = ng;
                        _came[nb] = cur;
                        heap.Push(nb, ng + Heuristic(nb, goal));
                    }
                }
            }
            return null;
        }

        /// <summary>Dijkstra distance field from start up to maxDist.</summary>
        public Dictionary<int, float> DistanceField(int start, float maxDist, Func<Door, float> doorCost)
        {
            var dist = new Dictionary<int, float>();
            if (start < 0) return dist;
            var heap = new MinHeap();
            dist[start] = 0;
            heap.Push(start, 0);
            while (heap.Count > 0)
            {
                int cur = heap.Pop(out float d0);
                if (d0 > dist[cur]) continue;
                var nbs = Neighbors(cur, doorCost);
                for (int i = 0; i < nbs.Count; i++)
                {
                    var (nb, cost) = nbs[i];
                    float nd = d0 + cost;
                    if (nd > maxDist) continue;
                    if (!dist.TryGetValue(nb, out float old) || nd < old)
                    {
                        dist[nb] = nd;
                        heap.Push(nb, nd);
                    }
                }
            }
            return dist;
        }

        /// <summary>All nodes reachable from start.</summary>
        public HashSet<int> Reachable(int start, Func<Door, float> doorCost)
        {
            var seen = new HashSet<int> { start };
            var stack = new Stack<int>();
            stack.Push(start);
            var tmp = new List<int>();
            while (stack.Count > 0)
            {
                int cur = stack.Pop();
                tmp.Clear();
                foreach (var (nb, _) in Neighbors(cur, doorCost)) tmp.Add(nb);
                foreach (int nb in tmp)
                    if (seen.Add(nb)) stack.Push(nb);
            }
            return seen;
        }
    }

    /// <summary>Binary min-heap of (value, priority).</summary>
    public sealed class MinHeap
    {
        private readonly List<int> _v = new List<int>();
        private readonly List<float> _p = new List<float>();
        public int Count => _v.Count;

        public void Push(int value, float prio)
        {
            _v.Add(value);
            _p.Add(prio);
            int i = _v.Count - 1;
            while (i > 0)
            {
                int parent = (i - 1) >> 1;
                if (_p[parent] <= _p[i]) break;
                Swap(i, parent);
                i = parent;
            }
        }

        public int Pop(out float prio)
        {
            int top = _v[0];
            prio = _p[0];
            int last = _v.Count - 1;
            _v[0] = _v[last];
            _p[0] = _p[last];
            _v.RemoveAt(last);
            _p.RemoveAt(last);
            int n = _v.Count, i = 0;
            while (true)
            {
                int l = 2 * i + 1, r = l + 1, m = i;
                if (l < n && _p[l] < _p[m]) m = l;
                if (r < n && _p[r] < _p[m]) m = r;
                if (m == i) break;
                Swap(i, m);
                i = m;
            }
            return top;
        }

        private void Swap(int a, int b)
        {
            (_v[a], _v[b]) = (_v[b], _v[a]);
            (_p[a], _p[b]) = (_p[b], _p[a]);
        }
    }
}

using System;
using System.Collections.Generic;

namespace Nachtwache.Core.Map
{
    public enum CellKind : byte { Void = 0, Floor = 1, Wall = 2, Door = 3, Stair = 4, Exit = 5 }

    /// <summary>Furniture metadata: block = impassable, tall = blocks sight, h = height.</summary>
    public readonly struct PropTraits
    {
        public readonly bool Block, Tall;
        public readonly float H;
        public PropTraits(bool block, bool tall, float h) { Block = block; Tall = tall; H = h; }

        public static readonly Dictionary<string, PropTraits> Table = new Dictionary<string, PropTraits>
        {
            ["bookshelf"] = new PropTraits(true, true, 2.4f), ["lectern"] = new PropTraits(true, false, 1.1f),
            ["table"] = new PropTraits(true, false, 0.8f), ["armchair"] = new PropTraits(true, false, 1.0f),
            ["clock"] = new PropTraits(true, true, 2.2f), ["pedestal"] = new PropTraits(true, false, 1.0f),
            ["crate"] = new PropTraits(true, false, 1.0f), ["candles"] = new PropTraits(false, false, 0.3f),
            ["shelf"] = new PropTraits(true, true, 2.0f), ["barrel"] = new PropTraits(true, false, 1.0f),
            ["bench"] = new PropTraits(true, false, 0.5f), ["sidetable"] = new PropTraits(true, false, 0.8f),
            ["counter"] = new PropTraits(true, false, 0.95f), ["stove"] = new PropTraits(true, false, 1.0f),
            ["cupboard"] = new PropTraits(true, true, 2.1f), ["fireplace"] = new PropTraits(true, false, 1.4f),
            ["sofa"] = new PropTraits(true, false, 0.9f), ["coffeetable"] = new PropTraits(true, false, 0.5f),
            ["rockingchair"] = new PropTraits(true, false, 1.1f), ["piano"] = new PropTraits(true, false, 1.15f),
            ["wardrobe"] = new PropTraits(true, true, 2.2f), ["bed"] = new PropTraits(true, false, 0.55f),
            ["dresser"] = new PropTraits(true, false, 0.85f), ["mirror"] = new PropTraits(false, false, 1.8f),
            ["statue"] = new PropTraits(true, true, 2.0f), ["desk"] = new PropTraits(true, false, 0.8f),
            ["cradle"] = new PropTraits(true, false, 0.7f), ["winerack"] = new PropTraits(true, true, 2.2f),
            ["boiler"] = new PropTraits(true, true, 2.3f), ["fusebox"] = new PropTraits(false, false, 1.4f),
            ["altar"] = new PropTraits(true, false, 1.0f), ["sarcophagus"] = new PropTraits(true, false, 0.9f),
            ["pillar"] = new PropTraits(true, true, 3.2f), ["chest"] = new PropTraits(true, false, 0.7f),
            ["sheet"] = new PropTraits(true, false, 1.2f), ["lever"] = new PropTraits(false, false, 1.2f),
            ["mannequin"] = new PropTraits(true, true, 1.8f), ["crib"] = new PropTraits(true, false, 0.9f),
            ["rockinghorse"] = new PropTraits(true, false, 0.8f), ["smallbed"] = new PropTraits(true, false, 0.5f),
        };
    }

    public sealed class Door
    {
        public int Index;
        public string Id;
        public int Storey, X, Z;
        public char Char;
        public bool IsExit;
        public string Name;
        public string Lock;
        public string LockedHint;
        public string Style;
        public bool Secret;
        /// <summary>true = walls left/right (x±1): the passage runs along Z.</summary>
        public bool PassageAlongZ;
        public float CX => X + 0.5f;
        public float CZ => Z + 0.5f;
    }

    public sealed class Room
    {
        public int Index;
        public RoomDef Def;
        public string Id => Def.Id;
        public string Name => Def.Name;
        public int Storey => Def.Storey;
        public readonly List<(int x, int z)> Cells = new List<(int x, int z)>();
    }

    public sealed class Prop
    {
        public int Index;
        public PropDef Def;
        public string Id;
        public string Type => Def.Type;
        public int Storey => Def.Storey;
        public bool Block, Tall, Hide;
        public float H;
        public float CX, CZ;
        /// <summary>Yaw (Unity convention) of the side the prop's front faces.</summary>
        public float Yaw;
        public char Face => Def.Face;

        public static float FaceYaw(char face) => face switch
        {
            's' => 0f,
            'n' => MathF.PI,
            'e' => MathF.PI / 2f,
            'w' => -MathF.PI / 2f,
            _ => 0f,
        };

        public static (int dx, int dz) FaceDir(char face) => face switch
        {
            's' => (0, 1),
            'n' => (0, -1),
            'e' => (1, 0),
            'w' => (-1, 0),
            _ => (0, 1),
        };
    }

    /// <summary>
    /// Parsed, queryable map. Holds the static grid plus the *dynamic* door-open
    /// flags so the same collision code runs on host (authority) and client (prediction).
    /// </summary>
    public sealed class MapData
    {
        public readonly MapDef Def;
        public readonly int W, D, StoreyCount;
        public readonly List<Door> Doors = new List<Door>();
        public readonly List<Room> Rooms = new List<Room>();
        public readonly List<Prop> Props = new List<Prop>();
        public readonly StairDef[] Stairs;

        private readonly CellKind[][] _kind;
        private readonly bool[][] _propBlock;
        private readonly bool[][] _propTall;
        private readonly int[][] _doorIndex;
        private readonly int[][] _roomIndex;
        private readonly int[] _stairIndex;
        private bool[] _doorOpen;
        private readonly Dictionary<string, Prop> _propById = new Dictionary<string, Prop>();
        private readonly Dictionary<string, Door> _doorById = new Dictionary<string, Door>();

        public MapData(MapDef def)
        {
            Def = def;
            W = def.Width;
            D = def.Depth;
            StoreyCount = def.Storeys.Length;
            int n = W * D;
            _kind = new CellKind[StoreyCount][];
            _propBlock = new bool[StoreyCount][];
            _propTall = new bool[StoreyCount][];
            _doorIndex = new int[StoreyCount][];
            _roomIndex = new int[StoreyCount][];
            _stairIndex = new int[n];
            for (int i = 0; i < n; i++) _stairIndex[i] = -1;

            for (int s = 0; s < StoreyCount; s++)
            {
                var rows = def.Storeys[s].Rows;
                if (rows.Length != D) throw new InvalidOperationException($"Map {def.Id}: storey {s} has {rows.Length} rows, expected {D}");
                var kind = new CellKind[n];
                var di = new int[n];
                var ri = new int[n];
                for (int i = 0; i < n; i++) { di[i] = -1; ri[i] = -1; }
                for (int z = 0; z < D; z++)
                {
                    string row = rows[z];
                    if (row.Length != W) throw new InvalidOperationException($"Map {def.Id}: storey {s} row {z} has length {row.Length}");
                    for (int x = 0; x < W; x++)
                    {
                        char ch = row[x];
                        int i = z * W + x;
                        switch (ch)
                        {
                            case '#': kind[i] = CellKind.Wall; break;
                            case '.': kind[i] = CellKind.Floor; break;
                            case 'S': kind[i] = CellKind.Stair; break;
                            case ' ': kind[i] = CellKind.Void; break;
                            default:
                                if (ch == 'D' || ch == 'E' || (ch >= '1' && ch <= '9'))
                                {
                                    kind[i] = ch == 'E' ? CellKind.Exit : CellKind.Door;
                                    DoorDef cfg;
                                    if (ch == 'D') cfg = new DoorDef { Name = "Tür" };
                                    else if (ch == 'E') cfg = new DoorDef { Name = "Hauptportal", Lock = "curse", Style = "portal" };
                                    else if (!def.SpecialDoors.TryGetValue(s, out var dict) || !dict.TryGetValue(ch, out cfg))
                                        throw new InvalidOperationException($"Map {def.Id}: no config for door '{ch}' on storey {s}");
                                    var door = new Door
                                    {
                                        Index = Doors.Count, Id = $"door_{s}_{x}_{z}", Storey = s, X = x, Z = z, Char = ch,
                                        IsExit = ch == 'E', Name = cfg.Name ?? "Tür", Lock = cfg.Lock,
                                        LockedHint = cfg.LockedHint ?? "Verschlossen.", Style = cfg.Style ?? "door", Secret = cfg.Secret,
                                    };
                                    di[i] = door.Index;
                                    Doors.Add(door);
                                    _doorById[door.Id] = door;
                                }
                                else throw new InvalidOperationException($"Map {def.Id}: unknown char '{ch}' at storey {s} ({x},{z})");
                                break;
                        }
                    }
                }
                _kind[s] = kind;
                _doorIndex[s] = di;
                _roomIndex[s] = ri;
                _propBlock[s] = new bool[n];
                _propTall[s] = new bool[n];
            }
            _doorOpen = new bool[Doors.Count];

            foreach (var d in Doors)
                d.PassageAlongZ = d.IsExit || (IsSolid(d.Storey, d.X - 1, d.Z) && IsSolid(d.Storey, d.X + 1, d.Z));

            Stairs = def.Stairs;
            for (int si = 0; si < Stairs.Length; si++)
            {
                var st = Stairs[si];
                st.Index = si;
                for (int z = st.Z0; z <= st.Z1; z++)
                    for (int x = st.X0; x <= st.X1; x++)
                        _stairIndex[z * W + x] = si;
            }

            for (int r = 0; r < def.Rooms.Length; r++)
            {
                var room = new Room { Index = r, Def = def.Rooms[r] };
                Rooms.Add(room);
                foreach (var rect in room.Def.Rects)
                    for (int z = rect[1]; z <= rect[3]; z++)
                        for (int x = rect[0]; x <= rect[2]; x++)
                        {
                            _roomIndex[room.Storey][z * W + x] = r;
                            room.Cells.Add((x, z));
                        }
            }

            for (int pi = 0; pi < def.Props.Length; pi++)
            {
                var p = def.Props[pi];
                if (!PropTraits.Table.TryGetValue(p.Type, out var tr)) throw new InvalidOperationException($"Map {def.Id}: unknown prop type {p.Type}");
                var prop = new Prop
                {
                    Index = pi, Def = p, Id = p.Id ?? $"prop_{pi}", Block = p.Block ?? tr.Block, Tall = tr.Tall, Hide = p.Hide,
                    H = tr.H, CX = p.X + p.W / 2f, CZ = p.Z + p.D / 2f, Yaw = Prop.FaceYaw(p.Face),
                };
                Props.Add(prop);
                _propById[prop.Id] = prop;
                if (!prop.Block) continue;
                for (int z = p.Z; z < p.Z + p.D; z++)
                    for (int x = p.X; x < p.X + p.W; x++)
                    {
                        if (KindAt(p.Storey, x, z) != CellKind.Floor)
                            throw new InvalidOperationException($"Map {def.Id}: prop {p.Type} #{pi} overlaps non-floor cell ({x},{z})");
                        _propBlock[p.Storey][z * W + x] = true;
                        if (tr.Tall) _propTall[p.Storey][z * W + x] = true;
                    }
            }
        }

        public bool InBounds(int x, int z) => x >= 0 && z >= 0 && x < W && z < D;

        public CellKind KindAt(int storey, int x, int z)
        {
            if (storey < 0 || storey >= StoreyCount || !InBounds(x, z)) return CellKind.Void;
            return _kind[storey][z * W + x];
        }

        public bool IsSolid(int storey, int x, int z)
        {
            var k = KindAt(storey, x, z);
            return k == CellKind.Wall || k == CellKind.Void;
        }

        public bool IsPropBlocked(int storey, int x, int z) => InBounds(x, z) && storey >= 0 && storey < StoreyCount && _propBlock[storey][z * W + x];

        public Door DoorAt(int storey, int x, int z)
        {
            if (!InBounds(x, z) || storey < 0 || storey >= StoreyCount) return null;
            int i = _doorIndex[storey][z * W + x];
            return i >= 0 ? Doors[i] : null;
        }

        public Door DoorById(string id) => id != null && _doorById.TryGetValue(id, out var d) ? d : null;

        public StairDef StairAt(int x, int z)
        {
            if (!InBounds(x, z)) return null;
            int i = _stairIndex[z * W + x];
            return i >= 0 ? Stairs[i] : null;
        }

        public Room RoomAt(int storey, float x, float z)
        {
            int cx = (int)MathF.Floor(x), cz = (int)MathF.Floor(z);
            if (!InBounds(cx, cz) || storey < 0 || storey >= StoreyCount) return null;
            int i = _roomIndex[storey][cz * W + cx];
            return i >= 0 ? Rooms[i] : null;
        }

        public Prop PropById(string id) => id != null && _propById.TryGetValue(id, out var p) ? p : null;

        public bool IsDoorOpen(int index) => _doorOpen[index];
        public void SetDoorOpen(int index, bool open) => _doorOpen[index] = open;

        /// <summary>Whether a cell blocks bodies (players).</summary>
        public bool CellBlocked(int storey, int cx, int cz)
        {
            var k = KindAt(storey, cx, cz);
            if (k == CellKind.Wall || k == CellKind.Void) return true;
            int i = cz * W + cx;
            if (k == CellKind.Door || k == CellKind.Exit) return !_doorOpen[_doorIndex[storey][i]];
            return _propBlock[storey][i];
        }

        /// <summary>Whether a cell blocks line of sight.</summary>
        public bool CellOpaque(int storey, int cx, int cz)
        {
            var k = KindAt(storey, cx, cz);
            if (k == CellKind.Wall || k == CellKind.Void) return true;
            int i = cz * W + cx;
            if (k == CellKind.Door || k == CellKind.Exit) return !_doorOpen[_doorIndex[storey][i]];
            return _propTall[storey][i];
        }

        /// <summary>Stair parameter t in [0,1] from the low edge to the high edge (stairs run along Z).</summary>
        public float StairT(StairDef st, float z)
        {
            float lowEdge = st.LowAtMinZ ? st.Z0 : st.Z1 + 1;
            float highEdge = st.LowAtMinZ ? st.Z1 + 1 : st.Z0;
            return MathUtil.Clamp((z - lowEdge) / (highEdge - lowEdge), 0f, 1f);
        }

        /// <summary>Floor height at a position, given the storey the body is currently on.</summary>
        public float HeightAt(float x, float z, int storey)
        {
            var st = StairAt((int)MathF.Floor(x), (int)MathF.Floor(z));
            if (st != null && (storey == st.Lower || storey == st.Upper))
            {
                float t = StairT(st, z);
                return GameConst.FloorY(st.Lower) + t * (GameConst.FloorY(st.Upper) - GameConst.FloorY(st.Lower));
            }
            return GameConst.FloorY(storey);
        }

        /// <summary>True if a circle at (x,z) on a storey overlaps a blocked cell.</summary>
        public bool CircleBlocked(int storey, float x, float z, float r = GameConst.PlayerRadius)
        {
            int x0 = (int)MathF.Floor(x - r), x1 = (int)MathF.Floor(x + r);
            int z0 = (int)MathF.Floor(z - r), z1 = (int)MathF.Floor(z + r);
            for (int cz = z0; cz <= z1; cz++)
                for (int cx = x0; cx <= x1; cx++)
                {
                    if (!CellBlocked(storey, cx, cz)) continue;
                    float px = MathUtil.Clamp(x, cx, cx + 1), pz = MathUtil.Clamp(z, cz, cz + 1);
                    float dx = x - px, dz = z - pz;
                    if (dx * dx + dz * dz < r * r - 1e-6f) return true;
                }
            return false;
        }

        /// <summary>Push a circle out of blocked cells.</summary>
        public void ResolveCircle(int storey, ref float x, ref float z, float r = GameConst.PlayerRadius)
        {
            for (int iter = 0; iter < 3; iter++)
            {
                bool moved = false;
                int x0 = (int)MathF.Floor(x - r), x1 = (int)MathF.Floor(x + r);
                int z0 = (int)MathF.Floor(z - r), z1 = (int)MathF.Floor(z + r);
                for (int cz = z0; cz <= z1; cz++)
                    for (int cx = x0; cx <= x1; cx++)
                    {
                        if (!CellBlocked(storey, cx, cz)) continue;
                        float px = MathUtil.Clamp(x, cx, cx + 1), pz = MathUtil.Clamp(z, cz, cz + 1);
                        float dx = x - px, dz = z - pz;
                        float d2 = dx * dx + dz * dz;
                        if (d2 >= r * r) continue;
                        if (d2 > 1e-9f)
                        {
                            float d = MathF.Sqrt(d2);
                            x += dx / d * (r - d);
                            z += dz / d * (r - d);
                        }
                        else
                        {
                            // centre inside the cell: push out along the smallest penetration
                            float l = x - cx + r, rr = cx + 1 - x + r, t = z - cz + r, b = cz + 1 - z + r;
                            float m = MathF.Min(MathF.Min(l, rr), MathF.Min(t, b));
                            if (m == l) x -= l; else if (m == rr) x += rr; else if (m == t) z -= t; else z += b;
                        }
                        moved = true;
                    }
                if (!moved) break;
            }
        }

        /// <summary>Move a body with collision and sliding; updates y on stairs.</summary>
        public void MoveBody(ref float x, ref float y, ref float z, float dx, float dz, float r = GameConst.PlayerRadius)
        {
            float len = MathF.Sqrt(dx * dx + dz * dz);
            int steps = Math.Max(1, (int)MathF.Ceiling(len / 0.2f));
            float sx = dx / steps, sz = dz / steps;
            for (int i = 0; i < steps; i++)
            {
                int storey = GameConst.StoreyFromY(y);
                float nx = x + sx, nz = z + sz;
                ResolveCircle(storey, ref nx, ref nz, r);
                x = nx;
                z = nz;
                y = HeightAt(x, z, storey);
            }
        }

        /// <summary>
        /// Grid line of sight (Amanatides &amp; Woo DDA) on one storey. Start and end cells are
        /// ignored so bodies standing in doorways still see / are seen.
        /// </summary>
        public bool LineOfSight(int storey, float ax, float az, float bx, float bz)
        {
            int cx = (int)MathF.Floor(ax), cz = (int)MathF.Floor(az);
            int ex = (int)MathF.Floor(bx), ez = (int)MathF.Floor(bz);
            float dx = bx - ax, dz = bz - az;
            int stepX = dx > 0 ? 1 : -1, stepZ = dz > 0 ? 1 : -1;
            float tDeltaX = dx != 0 ? MathF.Abs(1f / dx) : float.PositiveInfinity;
            float tDeltaZ = dz != 0 ? MathF.Abs(1f / dz) : float.PositiveInfinity;
            float tMaxX = dx != 0 ? (dx > 0 ? cx + 1 - ax : ax - cx) * tDeltaX : float.PositiveInfinity;
            float tMaxZ = dz != 0 ? (dz > 0 ? cz + 1 - az : az - cz) * tDeltaZ : float.PositiveInfinity;
            int guard = 0;
            while ((cx != ex || cz != ez) && guard++ < 256)
            {
                if (tMaxX < tMaxZ) { tMaxX += tDeltaX; cx += stepX; }
                else { tMaxZ += tDeltaZ; cz += stepZ; }
                if (cx == ex && cz == ez) break;
                if (CellOpaque(storey, cx, cz)) return false;
            }
            return true;
        }

        public bool IsFreeFloor(int storey, int x, int z) => KindAt(storey, x, z) == CellKind.Floor && !_propBlock[storey][z * W + x];
    }
}

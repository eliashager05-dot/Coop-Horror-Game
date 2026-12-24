using System.Collections.Generic;
using Nachtwache.Core;
using Nachtwache.Core.Map;
using UnityEngine;
using UnityEngine.Rendering;

namespace Nachtwache.Game.View
{
    /// <summary>
    /// Turns the ASCII grid (MapData) into renderable geometry: one combined mesh per storey and
    /// material, plus doors, props, lamps, windows and a small exterior. Collision is NOT done with
    /// Unity physics – the shared core grid handles it identically on host and clients.
    /// </summary>
    public sealed class LevelBuilder
    {
        private readonly MapData _map;
        private readonly Transform _root;
        private readonly Dictionary<Material, MeshBuilder> _builders = new Dictionary<Material, MeshBuilder>();

        public readonly List<DoorView> Doors = new List<DoorView>();
        public readonly Dictionary<string, PropView> Props = new Dictionary<string, PropView>();
        public readonly List<LampView> Lamps = new List<LampView>();
        public readonly List<Light> WindowLights = new List<Light>();

        // shared materials
        private Material _wood, _darkWood, _stoneWall, _roughStone, _plaster, _atticWood, _vault, _stairMat, _ground, _window, _windowFrame, _trimWood, _ceiling;
        private readonly Dictionary<string, Material> _floorByTheme = new Dictionary<string, Material>();
        private readonly Dictionary<string, Material> _wallByTheme = new Dictionary<string, Material>();

        public LevelBuilder(MapData map, Transform root)
        {
            _map = map;
            _root = root;
        }

        public void Build()
        {
            CreateMaterials();
            for (int s = 0; s < _map.StoreyCount; s++) BuildStorey(s);
            BuildStairs();
            FlushMeshes();
            BuildDoors();
            BuildProps();
            BuildLamps();
            BuildExterior();
        }

        // ------------------------------------------------------------------ materials
        private void CreateMaterials()
        {
            var boards = Gfx.FloorBoards();
            var brick = Gfx.Bricks();
            var slabs = Gfx.Flagstones();
            _wood = Gfx.Lit("floor_wood", new Color(0.80f, 0.70f, 0.62f), boards, 0.18f);
            _darkWood = Gfx.Lit("floor_darkwood", new Color(0.56f, 0.44f, 0.38f), boards, 0.22f);
            _atticWood = Gfx.Lit("attic_wood", new Color(0.72f, 0.68f, 0.64f), boards, 0.05f);
            _stoneWall = Gfx.Lit("stone_wall", new Color(0.72f, 0.68f, 0.64f), brick, 0.05f);
            _roughStone = Gfx.Lit("rough_stone", new Color(0.56f, 0.54f, 0.51f), Gfx.RoughStone(), 0.12f);
            _plaster = Gfx.Lit("plaster", new Color(0.55f, 0.53f, 0.5f), Gfx.Plaster(), 0.02f);
            _ceiling = Gfx.Lit("ceiling", new Color(0.42f, 0.4f, 0.37f), Gfx.Plaster(), 0.02f);
            _vault = Gfx.Lit("vault", new Color(0.46f, 0.45f, 0.43f), Gfx.RoughStone(), 0.05f);
            _stairMat = Gfx.Lit("stairs", new Color(0.62f, 0.50f, 0.42f), Gfx.Wood(), 0.2f);
            _ground = Gfx.Lit("ground", new Color(0.34f, 0.34f, 0.31f), Gfx.Ground(), 0.0f);
            _window = Gfx.Glow("window", new Color(0.02f, 0.03f, 0.05f), new Color(0.05f, 0.09f, 0.16f));
            _windowFrame = Gfx.Lit("window_frame", new Color(0.40f, 0.32f, 0.27f), Gfx.Wood(), 0.1f);

            _trimWood = Gfx.Lit("trim_wood", new Color(0.44f, 0.33f, 0.27f), Gfx.Wood(), 0.22f);

            var tiles = Gfx.Tiles();
            _floorByTheme["kitchen"] = Gfx.Lit("floor_tiles", new Color(0.74f, 0.72f, 0.68f), tiles, 0.3f);
            _floorByTheme["pantry"] = _floorByTheme["kitchen"];
            _floorByTheme["entrance"] = Gfx.Lit("floor_marble", new Color(0.70f, 0.67f, 0.63f), tiles, 0.45f);
            _floorByTheme["library"] = _darkWood;
            _floorByTheme["living"] = _darkWood;
            _floorByTheme["dining"] = _darkWood;
            _floorByTheme["hall"] = _wood;
            _floorByTheme["bedroom"] = _wood;
            _floorByTheme["bedroom2"] = _wood;
            _floorByTheme["cellar"] = Gfx.Lit("floor_stone", new Color(0.58f, 0.55f, 0.51f), slabs, 0.25f);
            _floorByTheme["crypt"] = _floorByTheme["cellar"];
            _floorByTheme["hidden"] = _floorByTheme["cellar"];
            _floorByTheme["passage"] = _floorByTheme["cellar"];
            _floorByTheme["ritual"] = Gfx.Lit("floor_ritual", new Color(0.50f, 0.42f, 0.39f), slabs, 0.3f);
            _floorByTheme["attic"] = _atticWood;
            _floorByTheme["nursery"] = _wood;

            var paper = Gfx.Wallpaper();
            _wallByTheme["library"] = Gfx.Lit("wp_library", new Color(0.24f, 0.33f, 0.26f), paper);
            _wallByTheme["living"] = Gfx.Lit("wp_living", new Color(0.42f, 0.2f, 0.18f), paper);
            _wallByTheme["dining"] = Gfx.Lit("wp_dining", new Color(0.24f, 0.28f, 0.36f), paper);
            _wallByTheme["bedroom"] = Gfx.Lit("wp_bedroom", new Color(0.38f, 0.28f, 0.36f), paper);
            _wallByTheme["bedroom2"] = Gfx.Lit("wp_guest", new Color(0.36f, 0.36f, 0.24f), paper);
            _wallByTheme["hall"] = Gfx.Lit("wp_hall", new Color(0.45f, 0.4f, 0.3f), paper);
            _wallByTheme["entrance"] = Gfx.Lit("wp_entrance", new Color(0.38f, 0.32f, 0.26f), paper);
            _wallByTheme["kitchen"] = _plaster;
            _wallByTheme["pantry"] = _plaster;
            _wallByTheme["hidden"] = _stoneWall;
            _wallByTheme["passage"] = _stoneWall;
            _wallByTheme["cellar"] = _stoneWall;
            _wallByTheme["ritual"] = _roughStone;
            _wallByTheme["crypt"] = _roughStone;
            _wallByTheme["attic"] = Gfx.Lit("attic_wall", new Color(0.64f, 0.58f, 0.53f), boards, 0.05f);
            _wallByTheme["nursery"] = Gfx.Lit("wp_nursery", new Color(0.45f, 0.42f, 0.38f), paper);
        }

        private string ThemeAt(int s, int x, int z)
        {
            var room = _map.RoomAt(s, x + 0.5f, z + 0.5f);
            if (room != null && room.Def.Theme != null) return room.Def.Theme;
            return s == 0 ? "cellar" : s == 2 ? "attic" : "hall";
        }

        private Material FloorMat(int s, int x, int z) => _floorByTheme.TryGetValue(ThemeAt(s, x, z), out var m) ? m : _wood;
        private Material WallMat(int s, int x, int z) => _wallByTheme.TryGetValue(ThemeAt(s, x, z), out var m) ? m : _plaster;
        private Material CeilingMat(int s) => s == 0 ? _vault : s == 2 ? _atticWood : _ceiling;

        private MeshBuilder B(Material m)
        {
            if (!_builders.TryGetValue(m, out var b))
            {
                b = new MeshBuilder();
                _builders[m] = b;
            }
            return b;
        }

        private bool Open(CellKind k) => k == CellKind.Floor || k == CellKind.Door || k == CellKind.Stair || k == CellKind.Exit;

        // ------------------------------------------------------------------ storeys
        private void BuildStorey(int s)
        {
            float y0 = GameConst.FloorY(s), y1 = y0 + GameConst.WallHeight;
            for (int z = 0; z < _map.D; z++)
                for (int x = 0; x < _map.W; x++)
                {
                    var k = _map.KindAt(s, x, z);
                    if (k == CellKind.Void) continue;
                    if (k == CellKind.Wall)
                    {
                        WallFaces(s, x, z, y0, y1);
                        continue;
                    }
                    var stair = k == CellKind.Stair ? _map.StairAt(x, z) : null;
                    // floor (stairs build their own steps on the lower storey; the upper storey has a hole)
                    if (stair == null) B(FloorMat(s, x, z)).Horizontal(x, z, x + 1, z + 1, y0, true);
                    // ceiling – open above stair cells that lead upward
                    bool stairUp = stair != null && stair.Lower == s;
                    if (!stairUp && k != CellKind.Door && k != CellKind.Exit) B(CeilingMat(s)).Horizontal(x, z, x + 1, z + 1, y1, false);
                    if (k == CellKind.Door || k == CellKind.Exit) Lintel(s, x, z, y0, y1);
                }
            if (s == 2) Rafters(s, y1);
        }

        private void WallFaces(int s, int x, int z, float y0, float y1)
        {
            // emit one face towards every open neighbour
            TryFace(s, x, z, 1, 0, y0, y1);
            TryFace(s, x, z, -1, 0, y0, y1);
            TryFace(s, x, z, 0, 1, y0, y1);
            TryFace(s, x, z, 0, -1, y0, y1);
        }

        private void TryFace(int s, int x, int z, int dx, int dz, float y0, float y1)
        {
            int nx = x + dx, nz = z + dz;
            var nk = _map.KindAt(s, nx, nz);
            if (!Open(nk)) return;
            float bottom = y0;
            if (nk == CellKind.Stair)
            {
                var st = _map.StairAt(nx, nz);
                if (st != null && st.Upper == s && _map.KindAt(st.Lower, x, z) != CellKind.Wall) bottom = GameConst.FloorY(st.Lower);
            }
            // face lies on the shared edge, normal points towards the neighbour
            Vector3 n = new Vector3(dx, 0, dz);
            Vector3 p0, p1;
            if (dx != 0)
            {
                float ex = dx > 0 ? x + 1 : x;
                p0 = new Vector3(ex, 0, z);
                p1 = new Vector3(ex, 0, z + 1);
            }
            else
            {
                float ez = dz > 0 ? z + 1 : z;
                p0 = new Vector3(x, 0, ez);
                p1 = new Vector3(x + 1, 0, ez);
            }
            var mat = WallMat(s, nx, nz);
            string theme = ThemeAt(s, nx, nz);
            bool wainscot = s == 1 && (theme == "library" || theme == "living" || theme == "dining" || theme == "hall" || theme == "entrance" || theme == "bedroom" || theme == "bedroom2");
            if (wainscot && bottom == y0)
            {
                B(_darkWood).Wall(p0, p1, y0, y0 + 0.95f, n, true); // upright boards
                B(mat).Wall(p0, p1, y0 + 0.95f, y1, n);
                Trim(_trimWood, p0, p1, n, y0 + 0.92f, y0 + 0.99f, 0.028f); // chair rail
            }
            else B(mat).Wall(p0, p1, bottom, y1, n);

            // skirting boards and crown moulding give the rooms their edges (not in the cellar)
            if (s >= 1 && bottom == y0) Trim(_trimWood, p0, p1, n, y0, y0 + (wainscot ? 0.16f : 0.12f), 0.022f);
            if (s == 1)
            {
                Trim(wainscot ? _trimWood : _plaster, p0, p1, n, y1 - 0.12f, y1, 0.03f);
                Trim(wainscot ? _trimWood : _plaster, p0, p1, n, y1 - 0.16f, y1 - 0.12f, 0.016f);
            }

            // windows on outer walls (ground floor + attic)
            bool outer = _map.KindAt(s, x - dx, z - dz) == CellKind.Void || !_map.InBounds(x - dx, z - dz);
            if (outer && s >= 1 && nk == CellKind.Floor && Hash(x, z, s) < 0.22f) AddWindow(s, p0, p1, n, y0);
        }

        /// <summary>A strip along a wall face, standing out by depth; overlaps the neighbours so outer corners close.</summary>
        private void Trim(Material m, Vector3 p0, Vector3 p1, Vector3 n, float ya, float yb, float depth)
        {
            var along = (p1 - p0).normalized * depth;
            var a = p0 - along;
            var b = p1 + along + n * depth;
            B(m).Box(new Vector3(Mathf.Min(a.x, b.x), ya, Mathf.Min(a.z, b.z)), new Vector3(Mathf.Max(a.x, b.x), yb, Mathf.Max(a.z, b.z)), false);
        }

        private static float Hash(int x, int z, int s)
        {
            unchecked
            {
                uint h = (uint)(x * 73856093 ^ z * 19349663 ^ s * 83492791);
                h = (h ^ (h >> 13)) * 1274126177u;
                return (h & 0xffff) / 65535f;
            }
        }

        private void AddWindow(int s, Vector3 p0, Vector3 p1, Vector3 n, float y0)
        {
            var mid = (p0 + p1) * 0.5f + n * 0.012f;
            float bottom = y0 + (s == 2 ? 1.2f : 0.95f), height = s == 2 ? 0.8f : 1.5f;
            var go = new GameObject("window");
            go.transform.SetParent(_root, false);
            go.transform.position = new Vector3(mid.x, bottom, mid.z);
            go.transform.rotation = Quaternion.LookRotation(-n);
            // glass (faces into the room: quad front is -Z local, LookRotation(-n) makes local +Z point out of the room)
            Shapes.Part(go.transform, Shapes.QuadMesh, _window, new Vector3(0, height / 2f, 0), new Vector3(0.7f, height, 1f), new Vector3(0, 0, 0), "glass", false);
            Shapes.Box(go.transform, _windowFrame, new Vector3(0, -0.05f, -0.03f), new Vector3(0.86f, 0.08f, 0.1f));
            Shapes.Box(go.transform, _windowFrame, new Vector3(0, height - 0.03f, -0.02f), new Vector3(0.86f, 0.08f, 0.06f));
            Shapes.Box(go.transform, _windowFrame, new Vector3(0, 0, -0.02f), new Vector3(0.05f, height, 0.05f));
            Shapes.Box(go.transform, _windowFrame, new Vector3(-0.39f, 0, -0.02f), new Vector3(0.07f, height, 0.06f));
            Shapes.Box(go.transform, _windowFrame, new Vector3(0.39f, 0, -0.02f), new Vector3(0.07f, height, 0.06f));
            Shapes.Box(go.transform, _windowFrame, new Vector3(0, height * 0.5f, -0.02f), new Vector3(0.8f, 0.04f, 0.05f));
            if (Hash((int)(mid.x * 7), (int)(mid.z * 3), s + 9) < 0.45f)
            {
                var lgo = new GameObject("moonlight");
                lgo.transform.SetParent(go.transform, false);
                lgo.transform.localPosition = new Vector3(0, height * 0.6f, -0.6f);
                var l = lgo.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = new Color(0.45f, 0.55f, 0.85f);
                l.range = 3.2f;
                l.intensity = 0.35f;
                l.shadows = LightShadows.None;
                l.renderMode = LightRenderMode.ForceVertex;
                WindowLights.Add(l);
            }
        }

        private void Lintel(int s, int x, int z, float y0, float y1)
        {
            var door = _map.DoorAt(s, x, z);
            bool alongZ = door != null && door.PassageAlongZ;
            float top = y0 + (door != null && door.IsExit ? 2.9f : GameConst.DoorHeight);
            // each side of the wall above the door continues the wallpaper of its own room
            var near = B(WallMat(s, alongZ ? x : x - 1, alongZ ? z - 1 : z));
            var far = B(WallMat(s, alongZ ? x : x + 1, alongZ ? z + 1 : z));
            if (top < y1)
            {
                near.Horizontal(x, z, x + 1, z + 1, top, false);
                if (alongZ)
                {
                    near.Wall(new Vector3(x, 0, z), new Vector3(x + 1, 0, z), top, y1, Vector3.back);
                    far.Wall(new Vector3(x, 0, z + 1), new Vector3(x + 1, 0, z + 1), top, y1, Vector3.forward);
                }
                else
                {
                    near.Wall(new Vector3(x, 0, z), new Vector3(x, 0, z + 1), top, y1, Vector3.left);
                    far.Wall(new Vector3(x + 1, 0, z), new Vector3(x + 1, 0, z + 1), top, y1, Vector3.right);
                }
            }
            // door frame trim
            var trim = B(_trimWood);
            if (alongZ)
            {
                trim.Box(new Vector3(x, y0, z + 0.4f), new Vector3(x + 0.06f, top, z + 0.6f), false);
                trim.Box(new Vector3(x + 0.94f, y0, z + 0.4f), new Vector3(x + 1f, top, z + 0.6f), false);
                trim.Box(new Vector3(x, top - 0.06f, z + 0.4f), new Vector3(x + 1f, top, z + 0.6f), false);
            }
            else
            {
                trim.Box(new Vector3(x + 0.4f, y0, z), new Vector3(x + 0.6f, top, z + 0.06f), false);
                trim.Box(new Vector3(x + 0.4f, y0, z + 0.94f), new Vector3(x + 0.6f, top, z + 1f), false);
                trim.Box(new Vector3(x + 0.4f, top - 0.06f, z), new Vector3(x + 0.6f, top, z + 1f), false);
            }
        }

        private void Rafters(int s, float y1)
        {
            var b = B(_trimWood);
            for (int z = 2; z < _map.D; z += 3)
            {
                int start = -1;
                for (int x = 0; x <= _map.W; x++)
                {
                    bool open = x < _map.W && Open(_map.KindAt(s, x, z)) && _map.KindAt(s, x, z) != CellKind.Stair;
                    if (open && start < 0) start = x;
                    if (!open && start >= 0)
                    {
                        if (x - start >= 2) b.Box(new Vector3(start, y1 - 0.28f, z + 0.42f), new Vector3(x, y1, z + 0.58f));
                        start = -1;
                    }
                }
            }
        }

        // ------------------------------------------------------------------ stairs
        private void BuildStairs()
        {
            foreach (var st in _map.Stairs)
            {
                var b = B(_stairMat);
                float ylo = GameConst.FloorY(st.Lower), yhi = GameConst.FloorY(st.Upper);
                int steps = 16;
                float zLow = st.LowAtMinZ ? st.Z0 : st.Z1 + 1;
                float zHigh = st.LowAtMinZ ? st.Z1 + 1 : st.Z0;
                for (int i = 0; i < steps; i++)
                {
                    float t0 = (float)i / steps, t1 = (float)(i + 1) / steps;
                    float za = Mathf.Lerp(zLow, zHigh, t0), zb = Mathf.Lerp(zLow, zHigh, t1);
                    float top = ylo + (yhi - ylo) * (t0 + t1) * 0.5f + 0.04f;
                    b.Box(new Vector3(st.X0, ylo, Mathf.Min(za, zb)), new Vector3(st.X1 + 1, top, Mathf.Max(za, zb)), false);
                }
                // handrail on one side
                var rail = B(_trimWood);
                float rx = st.X1 + 0.92f;
                for (int i = 0; i <= 5; i++)
                {
                    float t = i / 5f;
                    float z = Mathf.Lerp(zLow, zHigh, t);
                    float y = ylo + (yhi - ylo) * t;
                    rail.Box(new Vector3(rx - 0.03f, y, z - 0.03f), new Vector3(rx + 0.03f, y + 0.9f, z + 0.03f), false);
                }
            }
        }

        // ------------------------------------------------------------------ mesh output
        private void FlushMeshes()
        {
            int i = 0;
            foreach (var kv in _builders)
            {
                if (kv.Value.VertexCount == 0) continue;
                var go = new GameObject($"level_{kv.Key.name}_{i++}");
                go.transform.SetParent(_root, false);
                go.AddComponent<MeshFilter>().sharedMesh = kv.Value.Build(go.name);
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = kv.Key;
                r.shadowCastingMode = ShadowCastingMode.TwoSided;
                r.receiveShadows = true;
                go.isStatic = true;
            }
            _builders.Clear();
        }

        // ------------------------------------------------------------------ dynamic parts
        private void BuildDoors()
        {
            foreach (var d in _map.Doors)
            {
                var view = DoorView.Create(_map, d, _root);
                Doors.Add(view);
            }
        }

        private void BuildProps()
        {
            var parent = new GameObject("props").transform;
            parent.SetParent(_root, false);
            foreach (var p in _map.Props)
            {
                var view = PropFactory.Build(p, parent);
                if (view != null) Props[p.Id] = view;
            }
        }

        private void BuildLamps()
        {
            var parent = new GameObject("lamps").transform;
            parent.SetParent(_root, false);
            for (int i = 0; i < _map.Def.Lamps.Length; i++) Lamps.Add(LampView.Create(i, _map.Def.Lamps[i], parent));
        }

        private void BuildExterior()
        {
            var ext = new GameObject("exterior").transform;
            ext.SetParent(_root, false);
            // ground around the house (below the ground floor level so it never z-fights with floors)
            var b = new MeshBuilder();
            float m = 40f;
            // four strips around the footprint – never inside the house (stairwells must stay open)
            b.Horizontal(-m, -m, _map.W + m, 0, -0.03f, true);
            b.Horizontal(-m, _map.D, _map.W + m, _map.D + m, -0.03f, true);
            b.Horizontal(-m, 0, 0, _map.D, -0.03f, true);
            b.Horizontal(_map.W, 0, _map.W + m, _map.D, -0.03f, true);
            var g = new GameObject("ground");
            g.transform.SetParent(ext, false);
            g.AddComponent<MeshFilter>().sharedMesh = b.Build("ground");
            var gr = g.AddComponent<MeshRenderer>();
            gr.sharedMaterial = _ground;
            gr.shadowCastingMode = ShadowCastingMode.Off;

            // outer shell so the house reads as a solid block from outside the portal
            var shell = new MeshBuilder();
            float top = GameConst.FloorY(_map.StoreyCount - 1) + GameConst.WallHeight;
            shell.Wall(new Vector3(0, 0, _map.D), new Vector3(_map.W, 0, _map.D), -0.03f, top, Vector3.forward);
            shell.Wall(new Vector3(0, 0, 0), new Vector3(_map.W, 0, 0), -0.03f, top, Vector3.back);
            shell.Wall(new Vector3(0, 0, 0), new Vector3(0, 0, _map.D), -0.03f, top, Vector3.left);
            shell.Wall(new Vector3(_map.W, 0, 0), new Vector3(_map.W, 0, _map.D), -0.03f, top, Vector3.right);
            var sg = new GameObject("shell");
            sg.transform.SetParent(ext, false);
            sg.AddComponent<MeshFilter>().sharedMesh = shell.Build("shell");
            sg.AddComponent<MeshRenderer>().sharedMaterial = _stoneWall;

            // porch steps and a dead tree line beyond the portal
            var exit = _map.Def.Exit;
            if (exit != null && exit.Cells.Length > 0)
            {
                float cx = 0, cz = 0;
                foreach (var c in exit.Cells) { cx += c[0] + 0.5f; cz += c[1] + 0.5f; }
                cx /= exit.Cells.Length;
                cz /= exit.Cells.Length;
                var stoneMat = _stoneWall;
                Shapes.Box(ext, stoneMat, new Vector3(cx, -0.03f, cz + 1.2f), new Vector3(3.4f, 0.03f, 1.4f), default, "porch");
                var bark = Gfx.Lit("bark", new Color(0.24f, 0.21f, 0.19f), Gfx.Wood(), 0f);
                var rnd = new System.Random(7);
                for (int i = 0; i < 14; i++)
                {
                    float tx = cx + (float)(rnd.NextDouble() * 30 - 15);
                    float tz = cz + 6f + (float)(rnd.NextDouble() * 14);
                    float h = 4f + (float)rnd.NextDouble() * 4f;
                    var tree = Shapes.Cyl(ext, bark, new Vector3(tx, 0, tz), 0.25f + (float)rnd.NextDouble() * 0.2f, h, new Vector3(0, 0, (float)rnd.NextDouble() * 8 - 4), "tree");
                    for (int k = 0; k < 3; k++)
                        Shapes.Cyl(tree.transform, bark, new Vector3(0, -0.2f + k * 0.25f, 0), 0.25f, 0.5f, new Vector3((float)rnd.NextDouble() * 90 - 45, (float)rnd.NextDouble() * 360, 50 + (float)rnd.NextDouble() * 30), "branch");
                }
                var moon = new GameObject("porch_moonlight").AddComponent<Light>();
                moon.transform.SetParent(ext, false);
                moon.transform.position = new Vector3(cx, 4f, cz + 5f);
                moon.type = LightType.Point;
                moon.range = 16f;
                moon.intensity = 0.6f;
                moon.color = new Color(0.4f, 0.5f, 0.8f);
                moon.shadows = LightShadows.None;
                WindowLights.Add(moon);
            }
        }
    }
}

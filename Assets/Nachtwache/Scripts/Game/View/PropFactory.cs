using Nachtwache.Core;
using Nachtwache.Core.Map;
using UnityEngine;

namespace Nachtwache.Game.View
{
    /// <summary>Builds furniture from primitives. Local space: origin = footprint centre on the floor, +Z = front.</summary>
    public static class PropFactory
    {
        private static Material _woodDark, _woodMid, _woodLight, _fabricRed, _fabricGreen, _fabricDark, _metal, _stone, _sheet, _brass, _porcelain, _wax, _flame, _glass, _paper;

        private static void Init()
        {
            if (_woodDark != null) return;
            var wood = Gfx.Wood();
            _woodDark = Gfx.Lit("p_wood_dark", new Color(0.25f, 0.17f, 0.12f), wood, 1f, 0.25f);
            _woodMid = Gfx.Lit("p_wood_mid", new Color(0.42f, 0.29f, 0.19f), wood, 1f, 0.2f);
            _woodLight = Gfx.Lit("p_wood_light", new Color(0.6f, 0.47f, 0.33f), wood, 1f, 0.15f);
            var fab = Gfx.Fabric();
            _fabricRed = Gfx.Lit("p_fab_red", new Color(0.4f, 0.09f, 0.08f), fab, 2f, 0.05f);
            _fabricGreen = Gfx.Lit("p_fab_green", new Color(0.13f, 0.24f, 0.16f), fab, 2f, 0.05f);
            _fabricDark = Gfx.Lit("p_fab_dark", new Color(0.18f, 0.16f, 0.17f), fab, 2f, 0.05f);
            _metal = Gfx.Lit("p_metal", new Color(0.3f, 0.3f, 0.32f), Gfx.Metal(), 1f, 0.45f);
            _stone = Gfx.Lit("p_stone", new Color(0.5f, 0.48f, 0.46f), Gfx.RoughStone(), 1f, 0.1f);
            _sheet = Gfx.Lit("p_sheet", new Color(0.72f, 0.7f, 0.66f), fab, 1.5f, 0.02f);
            _brass = Gfx.Lit("p_brass", new Color(0.7f, 0.52f, 0.25f), null, 1f, 0.7f);
            _porcelain = Gfx.Lit("p_porcelain", new Color(0.85f, 0.83f, 0.8f), null, 1f, 0.6f);
            _wax = Gfx.Lit("p_wax", new Color(0.85f, 0.8f, 0.68f), null, 1f, 0.3f);
            _flame = Gfx.Glow("p_flame", new Color(1f, 0.7f, 0.3f), new Color(1f, 0.55f, 0.2f) * 2f);
            _glass = Gfx.Lit("p_glass", new Color(0.08f, 0.09f, 0.1f), null, 1f, 0.95f);
            _paper = Gfx.Lit("p_paper", new Color(0.8f, 0.76f, 0.65f), Gfx.Paper(), 1f, 0.05f);
        }

        public static PropView Build(Prop p, Transform parent)
        {
            Init();
            var go = new GameObject($"prop_{p.Type}_{p.Id}");
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(p.CX, GameConst.FloorY(p.Storey), p.CZ);
            go.transform.rotation = Quaternion.Euler(0, p.Yaw * Mathf.Rad2Deg, 0);
            bool rotated = p.Face == 'e' || p.Face == 'w';
            float w = rotated ? p.Def.D : p.Def.W;
            float d = rotated ? p.Def.W : p.Def.D;
            float h = p.H;
            var view = go.AddComponent<PropView>();
            view.Prop = p;
            var t = go.transform;
            switch (p.Type)
            {
                case "bookshelf": Bookshelf(t, w, d, h); break;
                case "shelf": Shelf(t, w, d, h); break;
                case "lectern": Lectern(t, view); break;
                case "table": Table(t, w * 0.92f, d * 0.85f, h, _woodMid); break;
                case "desk": Desk(t, w, d, h); break;
                case "sidetable": Table(t, w * 0.6f, d * 0.6f, h, _woodDark); Candle(t, new Vector3(0.1f, h, 0)); break;
                case "coffeetable": Table(t, w * 0.8f, d * 0.6f, h, _woodDark); break;
                case "armchair": Chair(t, w, d, h, _fabricRed, false); break;
                case "rockingchair": view.Rocker = Chair(t, 0.7f, 0.8f, h, _woodMid, true); break;
                case "sofa": Sofa(t, w, d, h); break;
                case "clock": view.Pendulum = Clock(t, h); break;
                case "pedestal": Pedestal(t, h); break;
                case "crate": Crate(t, w, d, h); break;
                case "barrel": Barrel(t, h); break;
                case "candles": for (int i = 0; i < 5; i++) Candle(t, new Vector3(Mathf.Cos(i * 1.3f) * 0.25f, 0, Mathf.Sin(i * 1.3f) * 0.25f), 0.15f + i % 3 * 0.08f); break;
                case "bench": Table(t, w * 0.95f, d * 0.4f, h, _woodMid); break;
                case "counter": Counter(t, w, d, h); break;
                case "stove": Stove(t, w, d, h); break;
                case "cupboard": Cupboard(t, w, d, h); break;
                case "fireplace": Fireplace(t, w, d, h); break;
                case "piano": Piano(t, w, d, h); break;
                case "wardrobe": Wardrobe(t, w, d, h, view); break;
                case "bed": Bed(t, w, d, h, _fabricRed); break;
                case "smallbed": Bed(t, w, d, h, _sheet); break;
                case "crib":
                case "cradle": Crib(t, w, d, h); break;
                case "dresser": Dresser(t, w, d, h); break;
                case "mirror": Mirror(t, h); break;
                case "statue": Statue(t, h); break;
                case "mannequin": Mannequin(t, h); break;
                case "winerack": WineRack(t, w, d, h); break;
                case "boiler": Boiler(t, h); break;
                case "fusebox": Fusebox(t, view); break;
                case "altar": Altar(t, w, d, h, view); break;
                case "sarcophagus": Sarcophagus(t, w, d, h); break;
                case "pillar": Shapes.Cyl(t, _stone, Vector3.zero, 0.7f, 3.2f); break;
                case "chest": Chest(t, view); break;
                case "sheet": Sheet(t, w, d, h); break;
                case "lever": Lever(t, view); break;
                case "rockinghorse": RockingHorse(t, view); break;
                default: Shapes.Box(t, _woodMid, Vector3.zero, new Vector3(w * 0.9f, h, d * 0.9f)); break;
            }
            view.InteractHeight = Mathf.Clamp(h * 0.6f, 0.6f, 1.4f);
            return view;
        }

        // ------------------------------------------------------------------ pieces
        private static void Bookshelf(Transform t, float w, float d, float h)
        {
            float dd = Mathf.Min(d, 0.45f);
            float z = -d / 2f + dd / 2f;
            Shapes.Box(t, _woodDark, new Vector3(0, 0, z), new Vector3(w * 0.98f, h, dd));
            var rnd = new System.Random(t.GetInstanceID());
            Color[] cols = { new Color(0.35f, 0.08f, 0.06f), new Color(0.1f, 0.2f, 0.12f), new Color(0.15f, 0.12f, 0.25f), new Color(0.4f, 0.3f, 0.15f), new Color(0.22f, 0.15f, 0.1f) };
            int rows = 5;
            for (int r = 0; r < rows; r++)
            {
                float y = 0.1f + r * (h - 0.15f) / rows;
                float x = -w / 2f + 0.06f;
                while (x < w / 2f - 0.1f)
                {
                    float bw = 0.04f + (float)rnd.NextDouble() * 0.05f;
                    if (rnd.NextDouble() < 0.08) { x += 0.1f; continue; }
                    float bh = 0.22f + (float)rnd.NextDouble() * 0.14f;
                    var m = Gfx.Lit("book" + rnd.Next(5), cols[rnd.Next(cols.Length)], null, 1f, 0.15f);
                    var b = Shapes.Box(t, m, new Vector3(x + bw / 2f, y, z + dd / 2f + 0.005f), new Vector3(bw, bh, 0.06f));
                    b.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    x += bw + 0.006f;
                }
            }
        }

        private static void Shelf(Transform t, float w, float d, float h)
        {
            float dd = Mathf.Min(d, 0.5f);
            float z = -d / 2f + dd / 2f;
            for (int i = 0; i < 4; i++) Shapes.Box(t, _woodMid, new Vector3(0, i * (h / 4f) + 0.1f, z), new Vector3(w * 0.95f, 0.04f, dd));
            Shapes.Box(t, _woodMid, new Vector3(-w * 0.47f, 0, z), new Vector3(0.05f, h, dd));
            Shapes.Box(t, _woodMid, new Vector3(w * 0.47f, 0, z), new Vector3(0.05f, h, dd));
            var rnd = new System.Random(t.GetInstanceID());
            for (int i = 0; i < 4; i++)
                for (int k = 0; k < (int)(w * 3); k++)
                    if (rnd.NextDouble() < 0.55)
                    {
                        float x = -w * 0.4f + k * 0.33f;
                        if (rnd.NextDouble() < 0.5) Shapes.Cyl(t, _glass, new Vector3(x, i * (h / 4f) + 0.14f, z), 0.09f, 0.26f);
                        else Shapes.Box(t, _woodLight, new Vector3(x, i * (h / 4f) + 0.14f, z), new Vector3(0.22f, 0.18f, 0.25f));
                    }
        }

        private static void Lectern(Transform t, PropView v)
        {
            Shapes.Box(t, _woodDark, Vector3.zero, new Vector3(0.45f, 0.08f, 0.45f));
            Shapes.Box(t, _woodDark, new Vector3(0, 0.08f, 0), new Vector3(0.14f, 0.85f, 0.14f));
            var top = Shapes.Box(t, _woodDark, new Vector3(0, 0.93f, 0), new Vector3(0.6f, 0.06f, 0.45f), new Vector3(-20, 0, 0));
            Shapes.Box(top.transform, _paper, new Vector3(0, 0.5f, 0), new Vector3(0.75f, 0.4f, 0.8f));
            // the brass dial with the six symbols
            var dial = Shapes.Cyl(t, _brass, new Vector3(0, 1.0f, 0.18f), 0.3f, 0.04f, new Vector3(70, 0, 0));
            v.Glow = Gfx.GlowInstance("lectern_glow", new Color(0.5f, 0.4f, 0.2f), Color.black);
            Shapes.Ball(t, v.Glow, new Vector3(0, 1.12f, 0.2f), 0.06f);
        }

        private static void Table(Transform t, float w, float d, float h, Material m)
        {
            Shapes.Box(t, m, new Vector3(0, h - 0.05f, 0), new Vector3(w, 0.05f, d));
            float lx = w / 2f - 0.06f, lz = d / 2f - 0.06f;
            foreach (var sx in new[] { -1, 1 })
                foreach (var sz in new[] { -1, 1 })
                    Shapes.Box(t, m, new Vector3(sx * lx, 0, sz * lz), new Vector3(0.06f, h - 0.05f, 0.06f));
        }

        private static void Desk(Transform t, float w, float d, float h)
        {
            Table(t, w * 0.9f, d * 0.75f, h, _woodDark);
            Shapes.Box(t, _woodDark, new Vector3(w * 0.25f, 0, 0), new Vector3(w * 0.3f, h - 0.05f, d * 0.7f));
            Shapes.Box(t, _paper, new Vector3(-0.1f, h, 0), new Vector3(0.3f, 0.01f, 0.22f), new Vector3(0, 12, 0));
            Candle(t, new Vector3(-w * 0.3f, h, -0.1f));
        }

        private static Transform Chair(Transform t, float w, float d, float h, Material m, bool rocking)
        {
            var root = new GameObject("chair").transform;
            root.SetParent(t, false);
            float seat = 0.45f;
            Shapes.Box(root, m, new Vector3(0, seat - 0.1f, 0), new Vector3(w * 0.8f, 0.12f, d * 0.7f));
            Shapes.Box(root, m, new Vector3(0, seat, -d * 0.32f), new Vector3(w * 0.8f, h - seat, 0.12f));
            if (rocking)
            {
                Shapes.Box(root, _woodMid, new Vector3(-w * 0.35f, 0, 0), new Vector3(0.05f, 0.06f, d), new Vector3(0, 0, 0));
                Shapes.Box(root, _woodMid, new Vector3(w * 0.35f, 0, 0), new Vector3(0.05f, 0.06f, d), new Vector3(0, 0, 0));
                for (int i = 0; i < 4; i++) Shapes.Box(root, _woodMid, new Vector3((i % 2 == 0 ? -1 : 1) * w * 0.35f, 0.05f, (i < 2 ? -1 : 1) * d * 0.25f), new Vector3(0.04f, seat - 0.12f, 0.04f));
                // a shawl draped over it
                Shapes.Box(root, _fabricDark, new Vector3(0, h - 0.3f, -d * 0.36f), new Vector3(w * 0.85f, 0.35f, 0.04f), new Vector3(8, 0, 0));
            }
            else
            {
                Shapes.Box(root, m, new Vector3(-w * 0.42f, 0, 0), new Vector3(0.14f, seat + 0.18f, d * 0.7f));
                Shapes.Box(root, m, new Vector3(w * 0.42f, 0, 0), new Vector3(0.14f, seat + 0.18f, d * 0.7f));
            }
            return root;
        }

        private static void Sofa(Transform t, float w, float d, float h)
        {
            Shapes.Box(t, _fabricGreen, new Vector3(0, 0.05f, 0.05f), new Vector3(w * 0.92f, 0.4f, d * 0.7f));
            Shapes.Box(t, _fabricGreen, new Vector3(0, 0.05f, -d * 0.33f), new Vector3(w * 0.92f, h, 0.2f));
            Shapes.Box(t, _fabricGreen, new Vector3(-w * 0.44f, 0.05f, 0.02f), new Vector3(0.16f, 0.62f, d * 0.75f));
            Shapes.Box(t, _fabricGreen, new Vector3(w * 0.44f, 0.05f, 0.02f), new Vector3(0.16f, 0.62f, d * 0.75f));
            Shapes.Box(t, _sheet, new Vector3(-w * 0.1f, 0.45f, 0.05f), new Vector3(w * 0.6f, 0.04f, d * 0.6f), new Vector3(0, 6, 3));
        }

        private static Transform Clock(Transform t, float h)
        {
            Shapes.Box(t, _woodDark, new Vector3(0, 0, -0.1f), new Vector3(0.5f, h, 0.35f));
            Shapes.Cyl(t, _porcelain, new Vector3(0, h - 0.45f, 0.08f), 0.34f, 0.02f, new Vector3(90, 0, 0));
            Shapes.Box(t, _glass, new Vector3(0, 0.35f, 0.08f), new Vector3(0.32f, 1.1f, 0.01f));
            var pend = new GameObject("pendulum").transform;
            pend.SetParent(t, false);
            pend.localPosition = new Vector3(0, 1.45f, 0.06f);
            Shapes.Box(pend, _brass, new Vector3(0, -0.9f, 0), new Vector3(0.02f, 0.9f, 0.01f));
            Shapes.Cyl(pend, _brass, new Vector3(0, -0.95f, 0), 0.14f, 0.02f, new Vector3(90, 0, 0));
            return pend;
        }

        private static void Pedestal(Transform t, float h)
        {
            Shapes.Box(t, _stone, Vector3.zero, new Vector3(0.5f, 0.1f, 0.5f));
            Shapes.Cyl(t, _stone, new Vector3(0, 0.1f, 0), 0.32f, h - 0.2f);
            Shapes.Box(t, _stone, new Vector3(0, h - 0.1f, 0), new Vector3(0.5f, 0.1f, 0.5f));
        }

        private static void Crate(Transform t, float w, float d, float h)
        {
            float s = Mathf.Min(w, d) * 0.85f;
            Shapes.Box(t, _woodLight, Vector3.zero, new Vector3(s, h * 0.85f, s), new Vector3(0, 7, 0));
            Shapes.Box(t, _woodMid, new Vector3(0, h * 0.85f, 0), new Vector3(s * 0.7f, h * 0.15f, s * 0.7f), new Vector3(0, -12, 0));
        }

        private static void Barrel(Transform t, float h)
        {
            Shapes.Cyl(t, _woodMid, Vector3.zero, 0.7f, h);
            Shapes.Cyl(t, _metal, new Vector3(0, h * 0.2f, 0), 0.72f, 0.05f);
            Shapes.Cyl(t, _metal, new Vector3(0, h * 0.75f, 0), 0.72f, 0.05f);
        }

        public static void Candle(Transform t, Vector3 pos, float height = 0.2f)
        {
            Shapes.Cyl(t, _wax, pos, 0.05f, height);
            Shapes.Ball(t, _flame, pos + new Vector3(0, height + 0.03f, 0), 0.035f).GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private static void Counter(Transform t, float w, float d, float h)
        {
            Shapes.Box(t, _woodMid, new Vector3(0, 0, 0), new Vector3(w * 0.98f, h - 0.05f, d * 0.9f));
            Shapes.Box(t, _stone, new Vector3(0, h - 0.05f, 0), new Vector3(w, 0.05f, d * 0.95f));
            for (int i = 0; i < (int)w; i++) Shapes.Box(t, _woodDark, new Vector3(-w / 2f + 0.5f + i, 0.15f, d * 0.45f), new Vector3(0.8f, h - 0.35f, 0.02f));
        }

        private static void Stove(Transform t, float w, float d, float h)
        {
            Shapes.Box(t, _metal, Vector3.zero, new Vector3(w * 0.9f, h, d * 0.85f));
            Shapes.Cyl(t, _metal, new Vector3(-w * 0.2f, h, 0), 0.25f, 0.03f);
            Shapes.Cyl(t, _metal, new Vector3(w * 0.2f, h, 0), 0.25f, 0.03f);
            Shapes.Cyl(t, _metal, new Vector3(w * 0.3f, h, -d * 0.3f), 0.12f, 1.4f);
            Shapes.Box(t, Gfx.Lit("stove_door", new Color(0.05f, 0.05f, 0.05f)), new Vector3(0, 0.2f, d * 0.43f), new Vector3(w * 0.5f, 0.4f, 0.02f));
        }

        private static void Cupboard(Transform t, float w, float d, float h)
        {
            Shapes.Box(t, _woodMid, new Vector3(0, 0, -0.05f), new Vector3(w * 0.95f, h, Mathf.Min(d, 0.55f)));
            Shapes.Box(t, _glass, new Vector3(-w * 0.22f, h * 0.5f, Mathf.Min(d, 0.55f) / 2f - 0.04f), new Vector3(w * 0.38f, h * 0.4f, 0.01f));
            Shapes.Box(t, _glass, new Vector3(w * 0.22f, h * 0.5f, Mathf.Min(d, 0.55f) / 2f - 0.04f), new Vector3(w * 0.38f, h * 0.4f, 0.01f));
        }

        private static void Fireplace(Transform t, float w, float d, float h)
        {
            Shapes.Box(t, _stone, new Vector3(0, 0, -0.1f), new Vector3(w * 0.95f, h, d * 0.7f));
            Shapes.Box(t, Gfx.Lit("soot", new Color(0.03f, 0.03f, 0.03f)), new Vector3(0, 0.05f, d * 0.26f), new Vector3(w * 0.55f, h * 0.6f, 0.02f));
            Shapes.Box(t, _woodDark, new Vector3(0, h, 0), new Vector3(w, 0.08f, d * 0.85f));
            var ember = Gfx.Glow("ember", new Color(0.2f, 0.05f, 0f), new Color(0.6f, 0.15f, 0.02f));
            Shapes.Box(t, ember, new Vector3(0, 0.05f, d * 0.15f), new Vector3(w * 0.4f, 0.06f, 0.2f));
            Candle(t, new Vector3(-w * 0.35f, h + 0.08f, 0));
        }

        private static void Piano(Transform t, float w, float d, float h)
        {
            var black = Gfx.Lit("piano_black", new Color(0.04f, 0.035f, 0.035f), null, 1f, 0.75f);
            Shapes.Box(t, black, new Vector3(0, 0, -d * 0.2f), new Vector3(w * 0.95f, h, d * 0.45f));
            Shapes.Box(t, black, new Vector3(0, 0.65f, d * 0.12f), new Vector3(w * 0.95f, 0.1f, d * 0.3f));
            Shapes.Box(t, _porcelain, new Vector3(0, 0.75f, d * 0.15f), new Vector3(w * 0.85f, 0.02f, d * 0.2f));
            Shapes.Box(t, black, new Vector3(0, 0, d * 0.4f), new Vector3(w * 0.4f, 0.45f, 0.3f));
        }

        private static void Wardrobe(Transform t, float w, float d, float h, PropView v)
        {
            float dd = Mathf.Min(d, 0.75f);
            Shapes.Box(t, _woodDark, new Vector3(0, 0, -0.05f), new Vector3(w * 0.95f, h, dd));
            Shapes.Box(t, _woodDark, new Vector3(0, h, -0.05f), new Vector3(w, 0.08f, dd + 0.06f));
            // two doors that can swing open
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1 : 1;
                var hinge = new GameObject(i == 0 ? "door_l" : "door_r").transform;
                hinge.SetParent(t, false);
                hinge.localPosition = new Vector3(side * w * 0.46f, 0.05f, dd / 2f - 0.04f);
                Shapes.Box(hinge, _woodMid, new Vector3(-side * w * 0.23f, 0, 0.02f), new Vector3(w * 0.45f, h - 0.15f, 0.04f));
                Shapes.Ball(hinge, _brass, new Vector3(-side * w * 0.42f, h * 0.5f, 0.06f), 0.04f);
                if (i == 0) v.DoorL = hinge; else v.DoorR = hinge;
            }
        }

        private static void Bed(Transform t, float w, float d, float h, Material cover)
        {
            Shapes.Box(t, _woodDark, new Vector3(0, 0, 0), new Vector3(w * 0.95f, 0.3f, d * 0.95f));
            Shapes.Box(t, cover, new Vector3(0, 0.3f, 0.05f), new Vector3(w * 0.9f, h - 0.3f, d * 0.85f));
            Shapes.Box(t, _sheet, new Vector3(0, h, -d * 0.35f), new Vector3(w * 0.7f, 0.12f, 0.3f));
            Shapes.Box(t, _woodDark, new Vector3(0, 0, -d * 0.46f), new Vector3(w * 0.98f, h + 0.7f, 0.08f));
        }

        private static void Crib(Transform t, float w, float d, float h)
        {
            Shapes.Box(t, _woodLight, new Vector3(0, 0.2f, 0), new Vector3(w * 0.7f, 0.05f, d * 0.7f));
            for (int i = 0; i < 7; i++)
            {
                float x = -w * 0.35f + i * (w * 0.7f / 6f);
                Shapes.Box(t, _woodLight, new Vector3(x, 0, -d * 0.35f), new Vector3(0.025f, h, 0.025f));
                Shapes.Box(t, _woodLight, new Vector3(x, 0, d * 0.35f), new Vector3(0.025f, h, 0.025f));
            }
            Shapes.Box(t, _sheet, new Vector3(0, 0.25f, 0), new Vector3(w * 0.6f, 0.08f, d * 0.6f));
        }

        private static void Dresser(Transform t, float w, float d, float h)
        {
            Shapes.Box(t, _woodMid, new Vector3(0, 0, -0.05f), new Vector3(w * 0.9f, h, d * 0.7f));
            for (int i = 0; i < 3; i++) Shapes.Ball(t, _brass, new Vector3(0, 0.18f + i * 0.25f, d * 0.31f), 0.04f);
            Candle(t, new Vector3(w * 0.3f, h, 0));
        }

        private static void Mirror(Transform t, float h)
        {
            Shapes.Box(t, _woodDark, new Vector3(0, 0.3f, -0.4f), new Vector3(0.7f, h - 0.2f, 0.06f));
            var m = Gfx.Lit("mirror", new Color(0.25f, 0.27f, 0.3f), null, 1f, 0.98f);
            Shapes.Box(t, m, new Vector3(0, 0.4f, -0.36f), new Vector3(0.58f, h - 0.4f, 0.01f));
        }

        private static void Statue(Transform t, float h)
        {
            Shapes.Box(t, _stone, Vector3.zero, new Vector3(0.7f, 0.3f, 0.7f));
            Shapes.Cyl(t, _stone, new Vector3(0, 0.3f, 0), 0.4f, h - 0.75f);
            Shapes.Ball(t, _stone, new Vector3(0, h - 0.25f, 0), 0.32f);
            Shapes.Cyl(t, _stone, new Vector3(0.22f, h - 0.9f, 0.1f), 0.1f, 0.55f, new Vector3(-40, 0, 20));
        }

        private static void Mannequin(Transform t, float h)
        {
            Shapes.Cyl(t, _woodDark, Vector3.zero, 0.3f, 0.04f);
            Shapes.Cyl(t, _woodDark, Vector3.zero, 0.04f, h * 0.45f);
            Shapes.Cyl(t, _sheet, new Vector3(0, h * 0.42f, 0), 0.36f, h * 0.45f);
            Shapes.Ball(t, _sheet, new Vector3(0, h * 0.92f, 0), 0.22f);
        }

        private static void WineRack(Transform t, float w, float d, float h)
        {
            float dd = Mathf.Min(d, 0.5f);
            Shapes.Box(t, _woodDark, new Vector3(0, 0, -d / 2f + dd / 2f - 0.02f), new Vector3(w * 0.95f, h, 0.04f));
            var bottle = Gfx.Lit("bottle", new Color(0.05f, 0.12f, 0.06f), null, 1f, 0.9f);
            for (int r = 0; r < 6; r++)
                for (int c = 0; c < (int)(w * 5); c++)
                    if ((r * 7 + c * 3) % 5 != 0)
                        Shapes.Cyl(t, bottle, new Vector3(-w * 0.42f + c * 0.2f, 0.2f + r * 0.33f, -d / 2f + dd / 2f), 0.08f, 0.3f, new Vector3(90, 0, 0));
        }

        private static void Boiler(Transform t, float h)
        {
            Shapes.Cyl(t, _metal, Vector3.zero, 0.85f, h * 0.8f);
            Shapes.Ball(t, _metal, new Vector3(0, h * 0.8f, 0), 0.85f);
            Shapes.Cyl(t, _metal, new Vector3(0.2f, h * 0.8f, 0), 0.15f, 1.2f);
            Shapes.Cyl(t, _brass, new Vector3(0, h * 0.5f, 0.42f), 0.15f, 0.03f, new Vector3(90, 0, 0));
        }

        private static void Fusebox(Transform t, PropView v)
        {
            Shapes.Box(t, _metal, new Vector3(0, 1.1f, -0.42f), new Vector3(0.5f, 0.6f, 0.15f));
            Shapes.Box(t, Gfx.Lit("fuse_panel", new Color(0.1f, 0.1f, 0.1f)), new Vector3(0, 1.18f, -0.34f), new Vector3(0.36f, 0.4f, 0.01f));
            v.Glow = Gfx.GlowInstance("fuse_led", new Color(0.3f, 0.05f, 0.05f), new Color(0.6f, 0.05f, 0.02f));
            Shapes.Ball(t, v.Glow, new Vector3(0.15f, 1.6f, -0.33f), 0.04f);
            v.InteractOffset = new Vector3(0, 0, -0.35f);
        }

        private static void Altar(Transform t, float w, float d, float h, PropView v)
        {
            Shapes.Box(t, _stone, Vector3.zero, new Vector3(w * 0.9f, h, d * 0.8f));
            Shapes.Box(t, Gfx.Lit("altar_cloth", new Color(0.3f, 0.02f, 0.03f), Gfx.Fabric(), 2f), new Vector3(0, h, 0), new Vector3(w * 0.95f, 0.02f, d * 0.5f));
            for (int i = 0; i < 4; i++) Candle(t, new Vector3((i - 1.5f) * w * 0.22f, h, -d * 0.3f), 0.12f + (i % 2) * 0.1f);
            // three sockets for the seal fragments
            v.Sockets = new GameObject[3];
            Color[] cols = { new Color(0.62f, 0.82f, 1f), new Color(1f, 0.62f, 0.62f), new Color(0.84f, 1f, 0.62f) };
            for (int i = 0; i < 3; i++)
            {
                Shapes.Cyl(t, _metal, new Vector3((i - 1) * 0.35f, h, 0.1f), 0.16f, 0.04f);
                var shard = Shapes.Part(t, Shapes.CubeMesh, Gfx.Glow("frag" + i, cols[i] * 0.4f, cols[i] * 1.6f), new Vector3((i - 1) * 0.35f, h + 0.17f, 0.1f), new Vector3(0.09f, 0.22f, 0.04f), new Vector3(0, 0, 18), "shard");
                shard.SetActive(false);
                v.Sockets[i] = shard;
            }
            // ritual circle on the floor
            v.Glow = Gfx.GlowInstance("ritual_circle", new Color(0.05f, 0.02f, 0.02f), Color.black);
            for (int i = 0; i < 24; i++)
            {
                float a = i / 24f * Mathf.PI * 2f;
                Shapes.Part(t, Shapes.CubeMesh, v.Glow, new Vector3(Mathf.Cos(a) * 2.4f, 0.01f, Mathf.Sin(a) * 2.4f + 1.2f), new Vector3(0.62f, 0.01f, 0.06f), new Vector3(0, -a * Mathf.Rad2Deg + 90, 0), "circle", false);
            }
        }

        private static void Sarcophagus(Transform t, float w, float d, float h)
        {
            Shapes.Box(t, _stone, Vector3.zero, new Vector3(w * 0.85f, h * 0.8f, d * 0.85f));
            Shapes.Box(t, _stone, new Vector3(0.05f, h * 0.8f, 0.03f), new Vector3(w * 0.9f, h * 0.2f, d * 0.9f), new Vector3(0, 3, 0));
        }

        private static void Chest(Transform t, PropView v)
        {
            Shapes.Box(t, _woodDark, Vector3.zero, new Vector3(0.9f, 0.5f, 0.6f));
            Shapes.Box(t, _metal, new Vector3(0, 0.0f, 0.3f), new Vector3(0.92f, 0.5f, 0.02f));
            var lid = new GameObject("lid").transform;
            lid.SetParent(t, false);
            lid.localPosition = new Vector3(0, 0.5f, -0.3f);
            Shapes.Box(lid, _woodDark, new Vector3(0, 0, 0.3f), new Vector3(0.92f, 0.18f, 0.62f));
            Shapes.Box(lid, _brass, new Vector3(0, -0.05f, 0.61f), new Vector3(0.12f, 0.14f, 0.03f));
            v.Lid = lid;
            // the two cables running to the levers
            Shapes.Box(t, _metal, new Vector3(-0.47f, 0.25f, 0), new Vector3(0.6f, 0.02f, 0.02f));
            Shapes.Box(t, _metal, new Vector3(0.47f, 0.25f, 0), new Vector3(0.6f, 0.02f, 0.02f));
        }

        private static void Sheet(Transform t, float w, float d, float h)
        {
            // furniture under a dust sheet
            Shapes.Box(t, _sheet, Vector3.zero, new Vector3(w * 0.85f, h, d * 0.8f));
            Shapes.Box(t, _sheet, new Vector3(0, 0, 0), new Vector3(w * 0.92f, h * 0.15f, d * 0.88f), new Vector3(0, 4, 0));
            Shapes.Box(t, _sheet, new Vector3(-w * 0.15f, h, 0), new Vector3(w * 0.45f, h * 0.4f, d * 0.55f), new Vector3(0, 0, 8));
        }

        private static void Lever(Transform t, PropView v)
        {
            Shapes.Box(t, _metal, new Vector3(0, 0.7f, -0.42f), new Vector3(0.3f, 0.6f, 0.12f));
            var handle = new GameObject("handle").transform;
            handle.SetParent(t, false);
            handle.localPosition = new Vector3(0, 1.0f, -0.34f);
            Shapes.Box(handle, _metal, new Vector3(0, 0, 0), new Vector3(0.05f, 0.45f, 0.05f));
            Shapes.Ball(handle, Gfx.Lit("lever_knob", new Color(0.5f, 0.08f, 0.06f)), new Vector3(0, 0.47f, 0), 0.09f);
            v.Handle = handle;
            v.InteractOffset = new Vector3(0, 0, -0.3f);
            v.SetLever(false, true);
        }

        private static void RockingHorse(Transform t, PropView v)
        {
            var root = new GameObject("horse").transform;
            root.SetParent(t, false);
            Shapes.Box(root, _woodLight, new Vector3(0, 0.35f, 0), new Vector3(0.22f, 0.22f, 0.6f));
            Shapes.Box(root, _woodLight, new Vector3(0, 0.5f, 0.3f), new Vector3(0.16f, 0.3f, 0.16f), new Vector3(-25, 0, 0));
            Shapes.Box(root, _woodDark, new Vector3(-0.12f, 0, 0), new Vector3(0.04f, 0.05f, 0.8f));
            Shapes.Box(root, _woodDark, new Vector3(0.12f, 0, 0), new Vector3(0.04f, 0.05f, 0.8f));
            v.Rocker = root;
        }
    }
}

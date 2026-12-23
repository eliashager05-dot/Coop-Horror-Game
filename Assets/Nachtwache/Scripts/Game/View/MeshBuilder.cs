using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Nachtwache.Game.View
{
    /// <summary>Accumulates quads/boxes into one mesh. UVs are in metres for seamless tiling at real size.</summary>
    public sealed class MeshBuilder
    {
        public readonly List<Vector3> V = new List<Vector3>();
        public readonly List<Vector3> N = new List<Vector3>();
        public readonly List<Vector2> UV = new List<Vector2>();
        public readonly List<int> T = new List<int>();
        public int VertexCount => V.Count;

        /// <summary>Quad with corners a,b,c,d in counter-clockwise order seen from the front... (Unity: clockwise = front).</summary>
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, Vector2 uva, Vector2 uvb, Vector2 uvc, Vector2 uvd)
        {
            int i = V.Count;
            V.Add(a); V.Add(b); V.Add(c); V.Add(d);
            N.Add(normal); N.Add(normal); N.Add(normal); N.Add(normal);
            UV.Add(uva); UV.Add(uvb); UV.Add(uvc); UV.Add(uvd);
            T.Add(i); T.Add(i + 1); T.Add(i + 2);
            T.Add(i); T.Add(i + 2); T.Add(i + 3);
        }

        /// <summary>Horizontal quad (floor when up=true, ceiling otherwise).</summary>
        public void Horizontal(float x0, float z0, float x1, float z1, float y, bool up)
        {
            var a = new Vector3(x0, y, z0);
            var b = new Vector3(x0, y, z1);
            var c = new Vector3(x1, y, z1);
            var d = new Vector3(x1, y, z0);
            Vector2 ua = new Vector2(x0, z0), ub = new Vector2(x0, z1), uc = new Vector2(x1, z1), ud = new Vector2(x1, z0);
            if (up) Quad(a, b, c, d, Vector3.up, ua, ub, uc, ud);
            else Quad(a, d, c, b, Vector3.down, ua, ud, uc, ub);
        }

        /// <summary>
        /// Vertical wall quad from (x0,z0) to (x1,z1) between heights y0..y1 facing 'normal'.
        /// upright turns the texture by 90° (boards and wood fibres run up instead of along).
        /// </summary>
        public void Wall(Vector3 p0, Vector3 p1, float y0, float y1, Vector3 normal, bool upright = false)
        {
            var a = new Vector3(p0.x, y0, p0.z);
            var b = new Vector3(p0.x, y1, p0.z);
            var c = new Vector3(p1.x, y1, p1.z);
            var d = new Vector3(p1.x, y0, p1.z);
            float len = Vector2.Distance(new Vector2(p0.x, p0.z), new Vector2(p1.x, p1.z));
            float u0 = p0.x + p0.z;
            Vector2 ua = new Vector2(u0, y0), ub = new Vector2(u0, y1), uc = new Vector2(u0 + len, y1), ud = new Vector2(u0 + len, y0);
            if (upright)
            {
                ua = new Vector2(ua.y, ua.x);
                ub = new Vector2(ub.y, ub.x);
                uc = new Vector2(uc.y, uc.x);
                ud = new Vector2(ud.y, ud.x);
            }
            // ensure the quad faces 'normal'
            var cross = Vector3.Cross(b - a, c - a);
            if (Vector3.Dot(cross, normal) >= 0) Quad(a, b, c, d, normal, ua, ub, uc, ud);
            else Quad(d, c, b, a, normal, ud, uc, ub, ua);
        }

        /// <summary>Axis-aligned box (all 6 faces) given min/max corners. Wood fibres follow the long side.</summary>
        public void Box(Vector3 min, Vector3 max, bool bottom = true)
        {
            float h = max.y - min.y;
            Horizontal(min.x, min.z, max.x, max.z, max.y, true);
            if (bottom) Horizontal(min.x, min.z, max.x, max.z, min.y, false);
            bool upX = h > max.x - min.x, upZ = h > max.z - min.z;
            Wall(new Vector3(min.x, 0, max.z), new Vector3(max.x, 0, max.z), min.y, max.y, Vector3.forward, upX);
            Wall(new Vector3(min.x, 0, min.z), new Vector3(max.x, 0, min.z), min.y, max.y, Vector3.back, upX);
            Wall(new Vector3(max.x, 0, min.z), new Vector3(max.x, 0, max.z), min.y, max.y, Vector3.right, upZ);
            Wall(new Vector3(min.x, 0, min.z), new Vector3(min.x, 0, max.z), min.y, max.y, Vector3.left, upZ);
        }

        /// <summary>Generic triangle with flat normal.</summary>
        public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector2 ua, Vector2 ub, Vector2 uc)
        {
            var n = Vector3.Cross(b - a, c - a).normalized;
            int i = V.Count;
            V.Add(a); V.Add(b); V.Add(c);
            N.Add(n); N.Add(n); N.Add(n);
            UV.Add(ua); UV.Add(ub); UV.Add(uc);
            T.Add(i); T.Add(i + 1); T.Add(i + 2);
        }

        public Mesh Build(string name)
        {
            var m = new Mesh { name = name };
            if (V.Count > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(V);
            m.SetNormals(N);
            m.SetUVs(0, UV);
            m.SetTriangles(T, 0);
            m.RecalculateBounds();
            m.RecalculateTangents();
            return m;
        }
    }

    /// <summary>Small helpers to compose props from primitives.</summary>
    public static class Shapes
    {
        private static Mesh _cube, _cyl, _sphere, _quad;

        public static Mesh CubeMesh => _cube != null ? _cube : (_cube = PrimitiveMesh(PrimitiveType.Cube));
        public static Mesh CylinderMesh => _cyl != null ? _cyl : (_cyl = PrimitiveMesh(PrimitiveType.Cylinder));
        public static Mesh SphereMesh => _sphere != null ? _sphere : (_sphere = PrimitiveMesh(PrimitiveType.Sphere));
        public static Mesh QuadMesh => _quad != null ? _quad : (_quad = PrimitiveMesh(PrimitiveType.Quad));

        private static Mesh PrimitiveMesh(PrimitiveType t)
        {
            var go = GameObject.CreatePrimitive(t);
            var mesh = go.GetComponent<MeshFilter>().sharedMesh;
            Object.DestroyImmediate(go); // built-in mesh asset survives; avoids a stray collider for one frame
            return mesh;
        }

        public static GameObject Part(Transform parent, Mesh mesh, Material mat, Vector3 localPos, Vector3 scale, Vector3 euler = default, string name = "part", bool shadows = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = scale;
            // Unity's cube and cylinder have razor edges and stretch the texture over every face:
            // use a version made for this size, with rounded edges and the texture at real scale
            if (mesh == CubeMesh) mesh = SizedMeshes.Box(go.transform.lossyScale, Gfx.IsSoft(mat));
            else if (mesh == CylinderMesh) mesh = SizedMeshes.Cylinder(go.transform.lossyScale);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return go;
        }

        /// <summary>Box from bottom-centre position (y = bottom) and size.</summary>
        public static GameObject Box(Transform parent, Material mat, Vector3 bottomCenter, Vector3 size, Vector3 euler = default, string name = "box")
            => Part(parent, CubeMesh, mat, bottomCenter + new Vector3(0, size.y / 2f, 0), size, euler, name);

        /// <summary>Cylinder standing on bottomCenter with diameter d and height h.</summary>
        public static GameObject Cyl(Transform parent, Material mat, Vector3 bottomCenter, float d, float h, Vector3 euler = default, string name = "cyl")
            => Part(parent, CylinderMesh, mat, bottomCenter + new Vector3(0, h / 2f, 0), new Vector3(d, h / 2f, d), euler, name);

        public static GameObject Ball(Transform parent, Material mat, Vector3 center, float d, string name = "ball")
            => Part(parent, SphereMesh, mat, center, new Vector3(d, d, d), default, name);

        public static GameObject Plane(Transform parent, Material mat, Vector3 center, Vector2 size, Vector3 euler, string name = "quad")
            => Part(parent, QuadMesh, mat, center, new Vector3(size.x, size.y, 1f), euler, name, false);
    }

    /// <summary>
    /// Boxes and cylinders built for one particular size. The vertices are stored in the unit space
    /// of Unity's own primitives (so the transform keeps its scale and children stay in place), but
    /// edge rounding and UVs are worked out in metres. Meshes are shared between equal sizes.
    /// </summary>
    internal static class SizedMeshes
    {
        private static readonly Dictionary<(int, int, int, bool), Mesh> Boxes = new Dictionary<(int, int, int, bool), Mesh>();
        private static readonly Dictionary<(int, int), Mesh> Cylinders = new Dictionary<(int, int), Mesh>();

        private static int Key(float metres) => Mathf.RoundToInt(metres * 1000f); // to the millimetre

        /// <summary>A stable offset per size, so neighbouring parts do not show the same knot in the wood.</summary>
        private static Vector2 Offset(int a, int b, int c)
        {
            unchecked
            {
                uint h = (uint)(a * 73856093 ^ b * 19349663 ^ c * 83492791);
                h = (h ^ (h >> 13)) * 1274126177u;
                return new Vector2((h & 0xff) / 256f, ((h >> 8) & 0xff) / 256f);
            }
        }

        public static Mesh Box(Vector3 scale, bool soft)
        {
            var size = new Vector3(Mathf.Max(1e-4f, Mathf.Abs(scale.x)), Mathf.Max(1e-4f, Mathf.Abs(scale.y)), Mathf.Max(1e-4f, Mathf.Abs(scale.z)));
            var key = (Key(size.x), Key(size.y), Key(size.z), soft);
            if (Boxes.TryGetValue(key, out var cached) && cached != null) return cached;

            float smallest = Mathf.Min(size.x, Mathf.Min(size.y, size.z));
            float radius = soft ? Mathf.Min(0.045f, smallest * 0.42f) : Mathf.Min(0.006f, smallest * 0.2f);
            int arc = soft ? 2 : 1; // steps per half rounding
            var offset = Offset(key.Item1, key.Item2, key.Item3);

            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var tan = new List<Vector4>();
            var uv = new List<Vector2>();
            var tris = new List<int>();
            for (int axis = 0; axis < 3; axis++)
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    // the texture's u axis (wood fibres) follows the longer side of the face
                    int ua = (axis + 1) % 3, va = (axis + 2) % 3;
                    if (size[ua] < size[va]) (ua, va) = (va, ua);
                    Vector3 normal = Vector3.zero, uDir = Vector3.zero, vDir = Vector3.zero;
                    normal[axis] = sign;
                    uDir[ua] = 1f;
                    vDir[va] = 1f;
                    float hand = Vector3.Dot(Vector3.Cross(normal, uDir), vDir) > 0f ? 1f : -1f;
                    var us = Steps(size[ua] * 0.5f, radius, arc);
                    var vs = Steps(size[va] * 0.5f, radius, arc);
                    int start = v.Count;
                    foreach (float pv in vs)
                        foreach (float pu in us)
                        {
                            var p = normal * (size[axis] * 0.5f) + uDir * pu + vDir * pv;
                            Vector3 inner = p;
                            for (int k = 0; k < 3; k++) inner[k] = Mathf.Clamp(p[k], radius - size[k] * 0.5f, size[k] * 0.5f - radius);
                            var dir = (p - inner).normalized;
                            var pos = inner + dir * radius;
                            var t = (uDir - dir * Vector3.Dot(uDir, dir)).normalized;
                            // to unit space; normals transform with the inverse scale, hence the multiplication
                            v.Add(new Vector3(pos.x / size.x, pos.y / size.y, pos.z / size.z));
                            n.Add(new Vector3(dir.x * size.x, dir.y * size.y, dir.z * size.z).normalized);
                            t = new Vector3(t.x / size.x, t.y / size.y, t.z / size.z).normalized;
                            tan.Add(new Vector4(t.x, t.y, t.z, hand));
                            uv.Add(new Vector2(pu, pv) + offset + new Vector2(axis * 0.31f, sign * 0.17f));
                        }
                    int w = us.Length;
                    for (int y = 0; y < vs.Length - 1; y++)
                        for (int x = 0; x < w - 1; x++)
                        {
                            int a = start + y * w + x, b = a + w, c = b + 1, d = a + 1;
                            // Unity: clockwise seen from outside
                            if (hand > 0f) { tris.Add(a); tris.Add(d); tris.Add(c); tris.Add(a); tris.Add(c); tris.Add(b); }
                            else { tris.Add(a); tris.Add(b); tris.Add(c); tris.Add(a); tris.Add(c); tris.Add(d); }
                        }
                }
            var m = Finish("box", v, n, tan, uv, tris);
            Boxes[key] = m;
            return m;
        }

        /// <summary>Grid lines across a face: dense in the rounded border, nothing in the flat middle.</summary>
        private static float[] Steps(float half, float radius, int arc)
        {
            var s = new float[2 * (arc + 1)];
            for (int i = 0; i <= arc; i++)
            {
                // points on the cube border that end up evenly spaced on the arc (0..45°)
                float a = Mathf.Tan((1f - i / (float)arc) * Mathf.PI * 0.25f) * radius;
                s[i] = -(half - radius) - a;
                s[s.Length - 1 - i] = half - radius + a;
            }
            return s;
        }

        /// <summary>Same space as Unity's cylinder: radius 0.5, y from -1 to 1. Fibres run along the axis.</summary>
        public static Mesh Cylinder(Vector3 scale)
        {
            float d = Mathf.Max(1e-4f, Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z))), len = Mathf.Max(1e-4f, Mathf.Abs(scale.y) * 2f);
            var key = (Key(d), Key(len));
            if (Cylinders.TryGetValue(key, out var cached) && cached != null) return cached;

            float r = d * 0.5f, bevel = Mathf.Min(0.005f, Mathf.Min(r, len * 0.5f) * 0.3f);
            int segs = d < 0.06f ? 12 : d < 0.25f ? 20 : 32;
            var offset = Offset(key.Item1, key.Item2, 7);
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var tan = new List<Vector4>();
            var uv = new List<Vector2>();
            var tris = new List<int>();
            void Add(Vector3 pos, Vector3 normal, Vector3 tangent, float hand, Vector2 tex)
            {
                v.Add(new Vector3(pos.x / d, pos.y / len * 2f, pos.z / d));
                n.Add(new Vector3(normal.x * d, normal.y * len * 0.5f, normal.z * d).normalized);
                var t = new Vector3(tangent.x / d, tangent.y / len * 2f, tangent.z / d).normalized;
                tan.Add(new Vector4(t.x, t.y, t.z, hand));
                uv.Add(tex + offset);
            }

            // side: on thick columns and barrels the girth is rounded to whole metres (every surface
            // repeats after 1 or 2 m, so there is no seam); on thin ones the texture runs round one
            // half and is mirrored on the other
            float girth = d > 0.5f ? Mathf.Max(2f, Mathf.Round(Mathf.PI * d * 0.5f) * 2f) : 0f;
            float h = len * 0.5f;
            var ys = new[] { -h, -h + bevel, h - bevel, h };
            var rs = new[] { r - bevel, r, r, r - bevel };
            var ny = new[] { -0.7071f, 0f, 0f, 0.7071f };
            for (int side = 0; side < 2; side++)
            {
                int start = v.Count, half = segs / 2;
                for (int i = 0; i <= half; i++)
                {
                    float a = (i + side * half) / (float)segs * Mathf.PI * 2f;
                    float turn = girth > 0f ? -(i + side * half) / (float)segs * girth : (side == 0 ? i : half - i) / (float)segs * Mathf.PI * d;
                    var o = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    for (int k = 0; k < 4; k++)
                    {
                        float nr = Mathf.Sqrt(1f - ny[k] * ny[k]);
                        // u (fibres) goes up the axis, v goes round
                        Add(o * rs[k] + Vector3.up * ys[k], o * nr + Vector3.up * ny[k], Vector3.up - o * (ny[k] / nr), side == 0 && girth <= 0f ? 1f : -1f, new Vector2(ys[k], turn));
                    }
                }
                for (int i = 0; i < half; i++)
                    for (int k = 0; k < 3; k++)
                    {
                        int a = start + i * 4 + k, b = a + 1, c = b + 4, e = a + 4;
                        tris.Add(a); tris.Add(b); tris.Add(c);
                        tris.Add(a); tris.Add(c); tris.Add(e);
                    }
            }
            // flat ends
            for (int sign = -1; sign <= 1; sign += 2)
            {
                int centre = v.Count;
                var up = new Vector3(0, sign, 0);
                Add(up * h, up, Vector3.right, -sign, Vector2.zero);
                for (int i = 0; i <= segs; i++)
                {
                    float a = i / (float)segs * Mathf.PI * 2f;
                    var o = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (r - bevel);
                    Add(o + up * h, up, Vector3.right, -sign, new Vector2(o.x, o.z));
                    if (i == 0) continue;
                    int p = centre + i, q = centre + i + 1;
                    if (sign > 0) { tris.Add(centre); tris.Add(q); tris.Add(p); }
                    else { tris.Add(centre); tris.Add(p); tris.Add(q); }
                }
            }
            var m = Finish("cylinder", v, n, tan, uv, tris);
            Cylinders[key] = m;
            return m;
        }

        private static Mesh Finish(string name, List<Vector3> v, List<Vector3> n, List<Vector4> t, List<Vector2> uv, List<int> tris)
        {
            var m = new Mesh { name = name };
            m.SetVertices(v);
            m.SetNormals(n);
            m.SetTangents(t);
            m.SetUVs(0, uv);
            m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            return m;
        }
    }
}

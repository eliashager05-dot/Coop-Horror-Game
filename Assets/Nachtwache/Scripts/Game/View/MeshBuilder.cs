using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Nachtwache.Game.View
{
    /// <summary>Accumulates quads/boxes into one mesh. UVs are world-scaled (1 unit = 1 m) for seamless tiling.</summary>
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
        public void Horizontal(float x0, float z0, float x1, float z1, float y, bool up, float uvScale = 1f)
        {
            var a = new Vector3(x0, y, z0);
            var b = new Vector3(x0, y, z1);
            var c = new Vector3(x1, y, z1);
            var d = new Vector3(x1, y, z0);
            Vector2 ua = new Vector2(x0, z0) * uvScale, ub = new Vector2(x0, z1) * uvScale, uc = new Vector2(x1, z1) * uvScale, ud = new Vector2(x1, z0) * uvScale;
            if (up) Quad(a, b, c, d, Vector3.up, ua, ub, uc, ud);
            else Quad(a, d, c, b, Vector3.down, ua, ud, uc, ub);
        }

        /// <summary>Vertical wall quad from (x0,z0) to (x1,z1) between heights y0..y1 facing 'normal'.</summary>
        public void Wall(Vector3 p0, Vector3 p1, float y0, float y1, Vector3 normal, float uvScale = 1f, float vOffset = 0f)
        {
            var a = new Vector3(p0.x, y0, p0.z);
            var b = new Vector3(p0.x, y1, p0.z);
            var c = new Vector3(p1.x, y1, p1.z);
            var d = new Vector3(p1.x, y0, p1.z);
            float len = Vector2.Distance(new Vector2(p0.x, p0.z), new Vector2(p1.x, p1.z));
            float u0 = (p0.x + p0.z) * uvScale;
            Vector2 ua = new Vector2(u0, (y0 + vOffset) * uvScale), ub = new Vector2(u0, (y1 + vOffset) * uvScale);
            Vector2 uc = new Vector2(u0 + len * uvScale, (y1 + vOffset) * uvScale), ud = new Vector2(u0 + len * uvScale, (y0 + vOffset) * uvScale);
            // ensure the quad faces 'normal'
            var cross = Vector3.Cross(b - a, c - a);
            if (Vector3.Dot(cross, normal) >= 0) Quad(a, b, c, d, normal, ua, ub, uc, ud);
            else Quad(d, c, b, a, normal, ud, uc, ub, ua);
        }

        /// <summary>Axis-aligned box (all 6 faces) given min/max corners.</summary>
        public void Box(Vector3 min, Vector3 max, float uvScale = 1f, bool bottom = true)
        {
            // +Y
            Horizontal(min.x, min.z, max.x, max.z, max.y, true, uvScale);
            if (bottom) Horizontal(min.x, min.z, max.x, max.z, min.y, false, uvScale);
            Wall(new Vector3(min.x, 0, max.z), new Vector3(max.x, 0, max.z), min.y, max.y, Vector3.forward, uvScale);
            Wall(new Vector3(min.x, 0, min.z), new Vector3(max.x, 0, min.z), min.y, max.y, Vector3.back, uvScale);
            Wall(new Vector3(max.x, 0, min.z), new Vector3(max.x, 0, max.z), min.y, max.y, Vector3.right, uvScale);
            Wall(new Vector3(min.x, 0, min.z), new Vector3(min.x, 0, max.z), min.y, max.y, Vector3.left, uvScale);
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
}

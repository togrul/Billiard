using System.Collections.Generic;
using UnityEngine;

namespace Kiy
{
    /// <summary>Small mesh builder: collect triangles, then bake one mesh.</summary>
    public sealed class MeshKit
    {
        readonly List<Vector3> _v = new List<Vector3>();
        readonly List<Vector3> _n = new List<Vector3>();
        readonly List<Vector2> _uv = new List<Vector2>();
        readonly List<Color32> _c = new List<Color32>();
        readonly List<int> _t = new List<int>();

        public Color32 Tint = new Color32(255, 255, 255, 255);
        /// <summary>Turns planar UVs a quarter turn, so a wood grain can follow the piece it lies on.</summary>
        public bool SwapUv;

        public int Vertex(Vector3 p, Vector3 normal, Vector2 uv)
        {
            _v.Add(p); _n.Add(normal); _uv.Add(uv); _c.Add(Tint);
            return _v.Count - 1;
        }

        public void Triangle(int a, int b, int c) { _t.Add(a); _t.Add(b); _t.Add(c); }

        /// <summary>Flat quad a-b-c-d (counter-clockwise seen from the side the normal points to).</summary>
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float uvScale = 1f)
        {
            Vector3 n = Vector3.Cross(b - a, d - a);
            if (n.sqrMagnitude < 1e-14f) n = Vector3.Cross(c - a, d - a);   // a and b coincide: the quad is a triangle
            n = n.normalized;
            // planar UVs from the dominant axes so textures keep a constant world size
            int i0 = Vertex(a, n, Uv(a, n, uvScale)), i1 = Vertex(b, n, Uv(b, n, uvScale));
            int i2 = Vertex(c, n, Uv(c, n, uvScale)), i3 = Vertex(d, n, Uv(d, n, uvScale));
            Triangle(i0, i1, i2); Triangle(i0, i2, i3);
        }

        Vector2 Uv(Vector3 p, Vector3 n, float scale)
        {
            Vector2 uv = PlanarUv(p, n) * scale;
            return SwapUv ? new Vector2(uv.y, uv.x) : uv;
        }

        static Vector2 PlanarUv(Vector3 p, Vector3 n)
        {
            float ax = Mathf.Abs(n.x), ay = Mathf.Abs(n.y), az = Mathf.Abs(n.z);
            if (ay >= ax && ay >= az) return new Vector2(p.x, p.z);
            return ax > az ? new Vector2(p.y, p.z) : new Vector2(p.x, p.y);
        }

        /// <summary>Quad that always faces up, whatever order the corners come in.</summary>
        public void QuadUp(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float uvScale = 1f)
        {
            Vector3 n = Vector3.Cross(b - a, d - a);
            if (n.sqrMagnitude < 1e-14f) n = Vector3.Cross(c - a, d - a);
            if (n.y >= 0f) Quad(a, b, c, d, uvScale); else Quad(a, d, c, b, uvScale);
        }

        /// <summary>Part of a flat ring facing up, between two angles (radians, measured from +X towards +Z).</summary>
        public void Arc(Vector3 centre, float inner, float outer, float from, float to, int segments = 24)
        {
            for (int i = 0; i < segments; i++)
            {
                float a0 = Mathf.Lerp(from, to, i / (float)segments), a1 = Mathf.Lerp(from, to, (i + 1) / (float)segments);
                Vector3 d0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)), d1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
                QuadUp(centre + d0 * inner, centre + d1 * inner, centre + d1 * outer, centre + d0 * outer);
            }
        }

        /// <summary>Quad with explicit 0..1 UVs, lying flat, facing up.</summary>
        /// <summary>A flat quad facing up with its own texture coordinates at each corner (a picture laid on a surface).</summary>
        public void UvQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
        {
            int i0 = Vertex(a, Vector3.up, ua), i1 = Vertex(b, Vector3.up, ub), i2 = Vertex(c, Vector3.up, uc), i3 = Vertex(d, Vector3.up, ud);
            if (Vector3.Cross(b - a, d - a).y >= 0f) { Triangle(i0, i1, i2); Triangle(i0, i2, i3); }
            else { Triangle(i0, i2, i1); Triangle(i0, i3, i2); }
        }

        public void FlatQuad(Vector3 centre, float halfX, float halfZ)
        {
            int i0 = Vertex(centre + new Vector3(-halfX, 0, -halfZ), Vector3.up, new Vector2(0, 0));
            int i1 = Vertex(centre + new Vector3(-halfX, 0, halfZ), Vector3.up, new Vector2(0, 1));
            int i2 = Vertex(centre + new Vector3(halfX, 0, halfZ), Vector3.up, new Vector2(1, 1));
            int i3 = Vertex(centre + new Vector3(halfX, 0, -halfZ), Vector3.up, new Vector2(1, 0));
            Triangle(i0, i1, i2); Triangle(i0, i2, i3);
        }

        /// <summary>Flat disc or ring facing up.</summary>
        public void Ring(Vector3 centre, float inner, float outer, int segments = 40)
        {
            for (int i = 0; i < segments; i++)
            {
                float a0 = i * Mathf.PI * 2 / segments, a1 = (i + 1) * Mathf.PI * 2 / segments;
                Vector3 d0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)), d1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
                if (inner <= 0f)
                {
                    int c = Vertex(centre, Vector3.up, new Vector2(0.5f, 0.5f));
                    int p0 = Vertex(centre + d0 * outer, Vector3.up, new Vector2(0.5f + d0.x / 2, 0.5f + d0.z / 2));
                    int p1 = Vertex(centre + d1 * outer, Vector3.up, new Vector2(0.5f + d1.x / 2, 0.5f + d1.z / 2));
                    Triangle(c, p1, p0);
                }
                else Quad(centre + d0 * inner, centre + d1 * inner, centre + d1 * outer, centre + d0 * outer);
            }
        }

        /// <summary>Surface of revolution around +Z: profile points are (z, radius).</summary>
        public void Lathe(Vector2[] profile, int segments = 16)
        {
            for (int p = 0; p < profile.Length - 1; p++)
            {
                Vector2 a = profile[p], b = profile[p + 1];
                float slope = (b.y - a.y) / Mathf.Max(1e-5f, b.x - a.x);
                for (int s = 0; s < segments; s++)
                {
                    float a0 = s * Mathf.PI * 2 / segments, a1 = (s + 1) * Mathf.PI * 2 / segments;
                    Vector3 r0 = new Vector3(Mathf.Cos(a0), Mathf.Sin(a0), 0), r1 = new Vector3(Mathf.Cos(a1), Mathf.Sin(a1), 0);
                    Vector3 n0 = (r0 - Vector3.forward * slope).normalized, n1 = (r1 - Vector3.forward * slope).normalized;
                    int i0 = Vertex(r0 * a.y + Vector3.forward * a.x, n0, new Vector2(s / (float)segments, a.x));
                    int i1 = Vertex(r1 * a.y + Vector3.forward * a.x, n1, new Vector2((s + 1) / (float)segments, a.x));
                    int i2 = Vertex(r1 * b.y + Vector3.forward * b.x, n1, new Vector2((s + 1) / (float)segments, b.x));
                    int i3 = Vertex(r0 * b.y + Vector3.forward * b.x, n0, new Vector2(s / (float)segments, b.x));
                    Triangle(i0, i1, i2); Triangle(i0, i2, i3);
                }
            }
        }

        /// <summary>Sphere whose UVs match the equirectangular ball textures.</summary>
        public void Sphere(float radius, int lonSegments = 36, int latSegments = 20)
        {
            int start = _v.Count;
            for (int y = 0; y <= latSegments; y++)
            {
                float v = y / (float)latSegments, lat = (v - 0.5f) * Mathf.PI;
                for (int x = 0; x <= lonSegments; x++)
                {
                    float u = x / (float)lonSegments, lon = (u - 0.5f) * Mathf.PI * 2;
                    Vector3 d = new Vector3(Mathf.Cos(lat) * Mathf.Cos(lon), Mathf.Sin(lat), Mathf.Cos(lat) * Mathf.Sin(lon));
                    Vertex(d * radius, d, new Vector2(u, v));
                }
            }
            int row = lonSegments + 1;
            for (int y = 0; y < latSegments; y++)
                for (int x = 0; x < lonSegments; x++)
                {
                    int i = start + y * row + x;
                    Triangle(i, i + row, i + 1); Triangle(i + 1, i + row, i + row + 1);
                }
        }

        public void Clear() { _v.Clear(); _n.Clear(); _uv.Clear(); _c.Clear(); _t.Clear(); }

        /// <summary>Refills an existing mesh (for geometry that changes every frame).</summary>
        public void BakeInto(Mesh mesh)
        {
            mesh.Clear();
            mesh.SetVertices(_v); mesh.SetNormals(_n); mesh.SetUVs(0, _uv); mesh.SetColors(_c);
            mesh.SetTriangles(_t, 0);
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(10, 2, 10));
        }

        public Mesh Bake(string name)
        {
            var mesh = new Mesh { name = name };
            if (_v.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(_v); mesh.SetNormals(_n); mesh.SetUVs(0, _uv); mesh.SetColors(_c);
            mesh.SetTriangles(_t, 0);
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return mesh;
        }

        public static GameObject Object(string name, Transform parent, Mesh mesh, Material material, bool castShadows = true)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = castShadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace FrcRl.EditorTools
{
    /// <summary>
    /// Meshes for everything visible. Texture coordinates are in metres, so a material looks the same
    /// size on every part, and edges are rounded so they catch the light.
    /// </summary>
    static class Shapes
    {
        class Sketch
        {
            public readonly List<Vector3> V = new List<Vector3>(), N = new List<Vector3>();
            public readonly List<Vector2> U = new List<Vector2>();
            public readonly List<int> T = new List<int>();

            public int Add(Vector3 v, Vector3 n, Vector2 u)
            {
                V.Add(v); N.Add(n); U.Add(u);
                return V.Count - 1;
            }

            /// <summary>Adds a triangle facing the way its corners' normals point.</summary>
            public void Tri(int a, int b, int c)
            {
                Vector3 face = Vector3.Cross(V[b] - V[a], V[c] - V[a]);
                if (face.sqrMagnitude < 1e-16f) return;
                if (Vector3.Dot(face, N[a] + N[b] + N[c]) < 0f) (b, c) = (c, b);
                T.Add(a); T.Add(b); T.Add(c);
            }

            public void Quad(int a, int b, int c, int d) { Tri(a, b, c); Tri(a, c, d); }

            public Mesh Mesh()
            {
                var m = new Mesh { indexFormat = V.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
                m.SetVertices(V); m.SetNormals(N); m.SetUVs(0, U); m.SetTriangles(T, 0);
                m.RecalculateTangents();
                m.RecalculateBounds();
                return m;
            }
        }

        /// <summary>Box with rounded edges. The texture runs along the longer side of each face.</summary>
        public static Mesh Block(Vector3 size, float round)
        {
            Vector3 h = size * 0.5f;
            round = Mathf.Min(round, Mathf.Min(h.x, Mathf.Min(h.y, h.z)) * 0.6f);
            var s = new Sketch();
            var at = new int[8, 3];
            for (int c = 0; c < 8; c++)
            {
                Vector3 sign = new Vector3((c & 1) == 0 ? -1f : 1f, (c & 2) == 0 ? -1f : 1f, (c & 4) == 0 ? -1f : 1f);
                for (int axis = 0; axis < 3; axis++)
                {
                    Vector3 p = Vector3.zero, n = Vector3.zero;
                    for (int i = 0; i < 3; i++) p[i] = sign[i] * (i == axis ? h[i] : h[i] - round);
                    n[axis] = sign[axis];
                    int a = (axis + 1) % 3, b = (axis + 2) % 3;
                    Vector2 uv = size[a] >= size[b] ? new Vector2(p[a], p[b]) : new Vector2(p[b], p[a]);
                    at[c, axis] = s.Add(p, n, uv);
                }
            }
            for (int axis = 0; axis < 3; axis++)
            {
                int a = 1 << ((axis + 1) % 3), b = 1 << ((axis + 2) % 3), up = 1 << axis;
                foreach (int side in new[] { 0, up }) s.Quad(at[side, axis], at[side | a, axis], at[side | a | b, axis], at[side | b, axis]);
                if (round <= 0f) continue;
                // The four edges that run along this axis.
                int p = (axis + 1) % 3, q = (axis + 2) % 3;
                foreach (int corner in new[] { 0, a, b, a | b }) s.Quad(at[corner, p], at[corner | up, p], at[corner | up, q], at[corner, q]);
            }
            if (round > 0f) for (int c = 0; c < 8; c++) s.Tri(at[c, 0], at[c, 1], at[c, 2]);
            return s.Mesh();
        }

        /// <summary>Solid of revolution about Y. Each point is (radius, height); sharp corners get their own normals.</summary>
        public static Mesh Lathe(int sides, float smoothAngle, params Vector2[] profile)
        {
            var s = new Sketch();
            float along = 0f, widest = 0.001f;
            foreach (Vector2 p in profile) widest = Mathf.Max(widest, p.x);
            Vector2 NormalOf(int i) { Vector2 d = profile[i + 1] - profile[i]; return new Vector2(d.y, -d.x).normalized; }
            for (int i = 0; i + 1 < profile.Length; i++)
            {
                Vector2 a = profile[i], b = profile[i + 1], n = NormalOf(i), na = n, nb = n;
                if (i > 0 && Vector2.Angle(n, NormalOf(i - 1)) < smoothAngle) na = (n + NormalOf(i - 1)).normalized;
                if (i + 2 < profile.Length && Vector2.Angle(n, NormalOf(i + 1)) < smoothAngle) nb = (n + NormalOf(i + 1)).normalized;
                float length = Vector2.Distance(a, b);
                int first = s.V.Count;
                for (int k = 0; k <= sides; k++)
                {
                    float angle = k * 2f * Mathf.PI / sides;
                    Vector3 d = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
                    s.Add(d * a.x + Vector3.up * a.y, d * na.x + Vector3.up * na.y, new Vector2(along, angle * widest));
                    s.Add(d * b.x + Vector3.up * b.y, d * nb.x + Vector3.up * nb.y, new Vector2(along + length, angle * widest));
                }
                for (int k = 0; k < sides; k++) s.Quad(first + 2 * k, first + 2 * k + 1, first + 2 * k + 3, first + 2 * k + 2);
                along += length;
            }
            return s.Mesh();
        }

        /// <summary>Tapered prism from the origin up Y, with shared corners. As few triangles as a limb can have.</summary>
        public static Mesh Prism(int sides, float r0, float r1, float length, float cap)
        {
            var s = new Sketch();
            for (int ring = 0; ring < 2; ring++)
                for (int k = 0; k < sides; k++)
                {
                    float a = (k + 0.5f) * 2f * Mathf.PI / sides;
                    Vector3 d = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                    s.Add(d * (ring == 0 ? r0 : r1) + Vector3.up * (ring == 0 ? 0f : length), (d + Vector3.up * (ring == 0 ? -0.4f : 0.4f)).normalized, Vector2.zero);
                }
            int tip = s.Add(Vector3.up * (length + cap), Vector3.up, Vector2.zero);
            for (int k = 0; k < sides; k++)
            {
                int j = (k + 1) % sides;
                s.Quad(k, j, sides + j, sides + k);
                s.Tri(sides + k, sides + j, tip);
            }
            return s.Mesh();
        }

        /// <summary>Cylinder about Y, centred, with slightly rounded ends.</summary>
        public static Mesh Cylinder(float radius, float length, int sides = 0)
        {
            if (sides == 0) sides = Mathf.Clamp(Mathf.RoundToInt(8f + radius * 130f), 8, 40);
            float h = length * 0.5f, e = Mathf.Min(0.004f, Mathf.Min(radius, h) * 0.3f);
            return Lathe(sides, 50f, new Vector2(0f, -h), new Vector2(radius - e, -h), new Vector2(radius, -h + e), new Vector2(radius, h - e), new Vector2(radius - e, h), new Vector2(0f, h));
        }

        public static Mesh Tube(float outer, float inner, float length, int sides)
        {
            float h = length * 0.5f, e = Mathf.Min(0.003f, (outer - inner) * 0.3f);
            return Lathe(sides, 50f, new Vector2(inner, h), new Vector2(inner, -h), new Vector2(outer - e, -h), new Vector2(outer, -h + e), new Vector2(outer, h - e), new Vector2(outer - e, h), new Vector2(inner, h));
        }

        public static Mesh Donut(float radius, float thickness, int around, int across)
        {
            var s = new Sketch();
            for (int i = 0; i <= around; i++)
            {
                float a = i * 2f * Mathf.PI / around;
                Vector3 d = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                for (int k = 0; k <= across; k++)
                {
                    float b = k * 2f * Mathf.PI / across;
                    Vector3 n = d * Mathf.Cos(b) + Vector3.up * Mathf.Sin(b);
                    s.Add(d * radius + n * thickness, n, new Vector2(a * radius, b * thickness));
                }
            }
            int w = across + 1;
            for (int i = 0; i < around; i++) for (int k = 0; k < across; k++) s.Quad(i * w + k, (i + 1) * w + k, (i + 1) * w + k + 1, i * w + k + 1);
            return s.Mesh();
        }

        /// <summary>Sphere of diameter 1 whose texture matches the drawn cargo seams.</summary>
        public static Mesh Ball(int around, int down)
        {
            var s = new Sketch();
            for (int j = 0; j <= down; j++)
                for (int i = 0; i <= around; i++)
                {
                    float lon = i * 2f * Mathf.PI / around - Mathf.PI, lat = Mathf.PI * 0.5f - j * Mathf.PI / down;
                    Vector3 n = new Vector3(Mathf.Cos(lat) * Mathf.Sin(lon), Mathf.Sin(lat), Mathf.Cos(lat) * Mathf.Cos(lon));
                    s.Add(n * 0.5f, n, new Vector2((float)i / around, 1f - (float)j / down));
                }
            int w = around + 1;
            for (int j = 0; j < down; j++) for (int i = 0; i < around; i++) s.Quad(j * w + i, j * w + i + 1, (j + 1) * w + i + 1, (j + 1) * w + i);
            return s.Mesh();
        }

        /// <summary>Flat card in the XY plane facing +Z, texture upright and filling it.</summary>
        public static Mesh Card(float width, float height, Rect? part = null)
        {
            Rect r = part ?? new Rect(0f, 0f, 1f, 1f);
            var s = new Sketch();
            for (int i = 0; i < 4; i++)
            {
                float x = i == 0 || i == 3 ? 0f : 1f, y = i < 2 ? 0f : 1f;
                // Seen from +Z, left is +X.
                s.Add(new Vector3((0.5f - x) * width, (y - 0.5f) * height, 0f), Vector3.forward, new Vector2(r.x + x * r.width, r.y + y * r.height));
            }
            s.Quad(0, 1, 2, 3);
            return s.Mesh();
        }

        /// <summary>Flat outline pushed out along Z. The outline must be convex.</summary>
        public static Mesh Plate(Vector2[] outline, float thickness)
        {
            var s = new Sketch();
            float h = thickness * 0.5f;
            Vector2 mid = Vector2.zero;
            foreach (Vector2 p in outline) mid += p / outline.Length;
            foreach (float side in new[] { -1f, 1f })
            {
                int first = s.V.Count;
                foreach (Vector2 p in outline) s.Add(new Vector3(p.x, p.y, side * h), Vector3.forward * side, p);
                for (int i = 1; i + 1 < outline.Length; i++) s.Tri(first, first + i, first + i + 1);
            }
            for (int i = 0; i < outline.Length; i++)
            {
                Vector2 a = outline[i], b = outline[(i + 1) % outline.Length], n = new Vector2(b.y - a.y, a.x - b.x).normalized;
                if (Vector2.Dot(n, a - mid) < 0f) n = -n;
                float l = Vector2.Distance(a, b);
                int p0 = s.Add(new Vector3(a.x, a.y, -h), n, Vector2.zero), p1 = s.Add(new Vector3(b.x, b.y, -h), n, new Vector2(l, 0f));
                int p2 = s.Add(new Vector3(b.x, b.y, h), n, new Vector2(l, thickness)), p3 = s.Add(new Vector3(a.x, a.y, h), n, new Vector2(0f, thickness));
                s.Quad(p0, p1, p2, p3);
            }
            return s.Mesh();
        }

        /// <summary>Flat-shaded copy of any mesh with texture coordinates in metres taken from the side each face points to.</summary>
        public static Mesh Faceted(Mesh source)
        {
            var s = new Sketch();
            Vector3[] v = source.vertices;
            int[] t = source.triangles;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]], n = Vector3.Cross(b - a, c - a).normalized;
                Vector3 m = new Vector3(Mathf.Abs(n.x), Mathf.Abs(n.y), Mathf.Abs(n.z));
                Vector2 Uv(Vector3 p) => m.y >= m.x && m.y >= m.z ? new Vector2(p.x, p.z) : m.x >= m.z ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y);
                s.Tri(s.Add(a, n, Uv(a)), s.Add(b, n, Uv(b)), s.Add(c, n, Uv(c)));
            }
            return s.Mesh();
        }

        /// <summary>Open cone wall with a little thickness, seen from both sides.</summary>
        public static Mesh ConeWall(float bottomRadius, float bottomHeight, float topRadius, float topHeight, float thickness, int sides) =>
            Lathe(sides, 20f, new Vector2(topRadius, topHeight), new Vector2(bottomRadius, bottomHeight), new Vector2(bottomRadius + thickness, bottomHeight), new Vector2(topRadius + thickness, topHeight), new Vector2(topRadius, topHeight));
    }
}

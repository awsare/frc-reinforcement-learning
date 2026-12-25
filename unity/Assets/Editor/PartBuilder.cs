using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace FrcRl.EditorTools
{
    /// <summary>
    /// Collects simple shapes, then writes them out as one mesh per material plus separate colliders.
    /// Fewer objects keeps many fields affordable during training.
    /// </summary>
    [NoAutoStaticsCleanup] // only built-in meshes
    class PartBuilder
    {
        /// <summary>Applied to everything added, so one half of the field can be reused for the other.</summary>
        public Matrix4x4 Frame = Matrix4x4.identity;

        readonly Dictionary<Material, List<CombineInstance>> visuals = new Dictionary<Material, List<CombineInstance>>();
        readonly List<System.Action<Transform>> colliders = new List<System.Action<Transform>>();
        readonly string name;
        int meshCount;

        static readonly Vector3 Unit = Vector3.one;

        public PartBuilder(string name) => this.name = name;

        // ---- Visuals ----

        public void Show(Material material, Mesh mesh, Matrix4x4 local)
        {
            if (!visuals.TryGetValue(material, out var list)) visuals[material] = list = new List<CombineInstance>();
            list.Add(new CombineInstance { mesh = mesh, transform = Frame * local });
        }

        public void Show(Material material, Mesh mesh, Vector3 position, Quaternion? rotation = null) =>
            Show(material, mesh, Matrix4x4.TRS(position, rotation ?? Quaternion.identity, Unit));

        public void Box(Material material, Vector3 centre, Vector3 size, Quaternion? rotation = null, float round = 0.003f) =>
            Show(material, Shapes.Block(size, round), centre, rotation);

        public void Beam(Material material, Vector3 a, Vector3 b, float width, float height, float round = 0.003f) =>
            Show(material, Shapes.Block(new Vector3(width, height, Vector3.Distance(a, b)), round), (a + b) * 0.5f, Along(a, b));

        public void Rod(Material material, Vector3 a, Vector3 b, float radius, int sides = 0) =>
            Show(material, Shapes.Cylinder(radius, Vector3.Distance(a, b), sides), (a + b) * 0.5f, Along(a, b) * Quaternion.Euler(90f, 0f, 0f));

        /// <summary>Lattice truss of round tubes between two points, like the ones that hold up stage lights.</summary>
        public void Truss(Material material, Vector3 a, Vector3 b, float size, float tube = 0.025f)
        {
            Quaternion q = Along(a, b);
            float length = Vector3.Distance(a, b), h = size * 0.5f - tube, brace = tube * 0.45f;
            int cells = Mathf.Max(1, Mathf.RoundToInt(length / size));
            Vector3 P(int corner, float t)
            {
                float x = corner == 0 || corner == 3 ? -h : h, y = corner < 2 ? -h : h;
                return a + q * new Vector3(x, y, t * length);
            }
            for (int c = 0; c < 4; c++)
            {
                Rod(material, P(c, 0f), P(c, 1f), tube, 12);
                int next = (c + 1) % 4;
                for (int i = 0; i < cells; i++)
                {
                    float t0 = (float)i / cells, t1 = (float)(i + 1) / cells;
                    Rod(material, P(c, t0), P(next, t0), brace, 6);
                    Rod(material, i % 2 == 0 ? P(c, t0) : P(next, t0), i % 2 == 0 ? P(next, t1) : P(c, t1), brace, 6);
                }
                Rod(material, P(c, 1f), P(next, 1f), brace, 6);
            }
        }

        /// <summary>Clear or painted cone wall, visible from both sides.</summary>
        public void Cone(Material material, float bottomRadius, float bottomHeight, float topRadius, float topHeight) =>
            Show(material, Shapes.ConeWall(bottomRadius, bottomHeight, topRadius, topHeight, 0.006f, 64), Vector3.zero);

        public void Ring(Material material, float radius, float height, float thickness) =>
            Show(material, Shapes.Donut(radius, thickness, 72, 12), Vector3.up * height);

        // ---- Colliders ----

        public void BoxCollider(string label, Vector3 centre, Vector3 size, PhysicsMaterial material, Quaternion? rotation = null, System.Action<GameObject> also = null)
        {
            Matrix4x4 m = Frame * Matrix4x4.TRS(centre, rotation ?? Quaternion.identity, Vector3.one);
            colliders.Add(parent =>
            {
                var c = Child(parent, label, m).AddComponent<BoxCollider>();
                c.size = size;
                c.sharedMaterial = material;
                also?.Invoke(c.gameObject);
            });
        }

        public void RodCollider(string label, Vector3 a, Vector3 b, float radius, PhysicsMaterial material)
        {
            Matrix4x4 m = Frame * Matrix4x4.TRS((a + b) * 0.5f, Along(a, b), Vector3.one);
            colliders.Add(parent =>
            {
                var c = Child(parent, label, m).AddComponent<CapsuleCollider>();
                c.direction = 2;
                c.radius = radius;
                c.height = Vector3.Distance(a, b);
                c.sharedMaterial = material;
            });
        }

        public void MeshCollider(string label, Mesh convex, PhysicsMaterial material)
        {
            Matrix4x4 m = Frame;
            Mesh saved = Save(convex, label);
            colliders.Add(parent =>
            {
                var c = Child(parent, label, m).AddComponent<MeshCollider>();
                c.convex = true;
                c.sharedMesh = saved;
                c.sharedMaterial = material;
            });
        }

        /// <summary>Ring of flat panels forming a funnel. Radii are for the inside surface.</summary>
        public void FunnelCollider(string label, float bottomRadius, float bottomHeight, float topRadius, float topHeight, PhysicsMaterial material)
        {
            const int n = 16;
            const float thickness = 0.03f;
            Vector2 slope = new Vector2(topRadius - bottomRadius, topHeight - bottomHeight);
            float length = slope.magnitude, width = 2f * topRadius * Mathf.Tan(Mathf.PI / n);
            slope /= length;
            for (int i = 0; i < n; i++)
            {
                Vector3 outward = FieldSpec.Direction(i * 360f / n);
                Vector3 up = outward * slope.x + Vector3.up * slope.y;
                Vector3 normal = outward * slope.y - Vector3.up * slope.x;
                Vector3 middle = outward * (bottomRadius + topRadius) * 0.5f + Vector3.up * (bottomHeight + topHeight) * 0.5f;
                BoxCollider(label, middle + normal * thickness * 0.5f, new Vector3(width, length, thickness), material, Quaternion.LookRotation(normal, up));
            }
        }

        // ---- Output ----

        /// <summary>Creates the objects and returns the one holding everything visible.</summary>
        public GameObject Build(Transform parent, string visualsName = "Visuals", bool shadows = true)
        {
            var look = new GameObject(visualsName).transform;
            look.SetParent(parent, false);
            foreach (var pair in visuals)
            {
                Mesh mesh = Combine(pair.Value);
                mesh.RecalculateBounds();
                MeshUtility.Optimize(mesh);
                var go = new GameObject(pair.Key.name);
                go.transform.SetParent(look, false);
                go.AddComponent<MeshFilter>().sharedMesh = Save(mesh, pair.Key.name);
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = pair.Key;
                if (!shadows || pair.Key.renderQueue >= (int)RenderQueue.Transparent - 200) r.shadowCastingMode = ShadowCastingMode.Off;
            }
            if (colliders.Count == 0) return look.gameObject;
            var solid = new GameObject("Colliders").transform;
            solid.SetParent(parent, false);
            foreach (var add in colliders) add(solid);
            return look.gameObject;
        }

        public static Mesh Combine(List<CombineInstance> parts)
        {
            int corners = 0;
            foreach (CombineInstance part in parts) corners += part.mesh.vertexCount;
            var mesh = new Mesh { indexFormat = corners < 65000 ? IndexFormat.UInt16 : IndexFormat.UInt32 };
            mesh.CombineMeshes(parts.ToArray(), true, true);
            return mesh;
        }

        Mesh Save(Mesh mesh, string label)
        {
            mesh.name = $"{name} {label} {meshCount++}";
            return SceneBuilder.Keep(mesh);
        }

        internal static GameObject Child(Transform parent, string label, Matrix4x4 m)
        {
            var go = new GameObject(label);
            go.transform.SetParent(parent, false);
            go.transform.SetLocalPositionAndRotation(m.GetColumn(3), m.rotation);
            return go;
        }

        public static Quaternion Along(Vector3 a, Vector3 b)
        {
            Vector3 d = (b - a).normalized;
            return Quaternion.LookRotation(d, Mathf.Abs(d.y) > 0.99f ? Vector3.forward : Vector3.up);
        }

        // ---- Convex shapes ----

        /// <summary>Convex solid through stacked loops of points, each loop with the same number of points.</summary>
        public static Mesh Loft(params Vector3[][] loops)
        {
            var v = new List<Vector3>();
            var t = new List<int>();
            Vector3 middle = Vector3.zero;
            int count = 0;
            foreach (var loop in loops) foreach (var p in loop) { middle += p; count++; }
            middle /= count;

            void Face(Vector3 a, Vector3 b, Vector3 c)
            {
                Vector3 normal = Vector3.Cross(b - a, c - a);
                if (normal.sqrMagnitude < 1e-12f) return;
                if (Vector3.Dot(normal, a - middle) < 0f) (b, c) = (c, b);
                t.Add(v.Count); v.Add(a);
                t.Add(v.Count); v.Add(b);
                t.Add(v.Count); v.Add(c);
            }
            for (int l = 0; l + 1 < loops.Length; l++)
                for (int i = 0; i < loops[l].Length; i++)
                {
                    int j = (i + 1) % loops[l].Length;
                    Face(loops[l][i], loops[l][j], loops[l + 1][j]);
                    Face(loops[l][i], loops[l + 1][j], loops[l + 1][i]);
                }
            foreach (var cap in new[] { loops[0], loops[loops.Length - 1] })
                for (int i = 1; i + 1 < cap.Length; i++) Face(cap[0], cap[i], cap[i + 1]);
            return MakeMesh(v, t);
        }

        static void Quad(List<Vector3> v, List<int> t, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int s = v.Count;
            v.AddRange(new[] { a, b, c, d });
            t.AddRange(new[] { s, s + 1, s + 2, s, s + 2, s + 3 });
        }

        static Mesh MakeMesh(List<Vector3> v, List<int> t)
        {
            var mesh = new Mesh();
            mesh.SetVertices(v);
            mesh.SetTriangles(t, 0);
            mesh.uv = new Vector2[v.Count];
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}

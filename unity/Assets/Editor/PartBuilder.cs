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

        static readonly Mesh Cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        static readonly Mesh Cylinder = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");

        public PartBuilder(string name) => this.name = name;

        // ---- Visuals ----

        public void Show(Material material, Mesh mesh, Matrix4x4 local)
        {
            if (!visuals.TryGetValue(material, out var list)) visuals[material] = list = new List<CombineInstance>();
            list.Add(new CombineInstance { mesh = mesh, transform = Frame * local });
        }

        public void Box(Material material, Vector3 centre, Vector3 size, Quaternion? rotation = null) =>
            Show(material, Cube, Matrix4x4.TRS(centre, rotation ?? Quaternion.identity, size));

        public void Beam(Material material, Vector3 a, Vector3 b, float width, float height) =>
            Show(material, Cube, Matrix4x4.TRS((a + b) * 0.5f, Along(a, b), new Vector3(width, height, Vector3.Distance(a, b))));

        public void Rod(Material material, Vector3 a, Vector3 b, float radius) =>
            Show(material, Cylinder, Matrix4x4.TRS((a + b) * 0.5f, Along(a, b) * Quaternion.Euler(90f, 0f, 0f),
                new Vector3(radius * 2f, Vector3.Distance(a, b) * 0.5f, radius * 2f)));

        /// <summary>Square lattice truss between two points.</summary>
        public void Truss(Material material, Vector3 a, Vector3 b, float size)
        {
            Quaternion q = Along(a, b);
            float length = Vector3.Distance(a, b), h = size * 0.5f - 0.02f;
            int cells = Mathf.Max(1, Mathf.RoundToInt(length / size));
            Vector3 P(int corner, float t)
            {
                float x = corner == 0 || corner == 3 ? -h : h, y = corner < 2 ? -h : h;
                return a + q * new Vector3(x, y, t * length);
            }
            for (int c = 0; c < 4; c++)
            {
                Beam(material, P(c, 0f), P(c, 1f), 0.04f, 0.04f);
                int next = (c + 1) % 4;
                for (int i = 0; i < cells; i++)
                {
                    float t0 = (float)i / cells, t1 = (float)(i + 1) / cells;
                    Beam(material, P(c, t0), P(next, t0), 0.02f, 0.02f);
                    Beam(material, i % 2 == 0 ? P(c, t0) : P(next, t0), i % 2 == 0 ? P(next, t1) : P(c, t1), 0.02f, 0.02f);
                }
                Beam(material, P(c, 1f), P(next, 1f), 0.02f, 0.02f);
            }
        }

        /// <summary>Open cone wall, visible from both sides.</summary>
        public void Cone(Material material, float bottomRadius, float bottomHeight, float topRadius, float topHeight)
        {
            const int n = 48;
            var v = new List<Vector3>();
            var t = new List<int>();
            for (int i = 0; i < n; i++)
            {
                Vector3 d0 = FieldSpec.Direction(i * 360f / n), d1 = FieldSpec.Direction((i + 1) * 360f / n);
                Vector3 a = d0 * bottomRadius + Vector3.up * bottomHeight, b = d1 * bottomRadius + Vector3.up * bottomHeight;
                Vector3 c = d1 * topRadius + Vector3.up * topHeight, d = d0 * topRadius + Vector3.up * topHeight;
                Quad(v, t, a, b, c, d);
                Quad(v, t, d, c, b, a);
            }
            Show(material, MakeMesh(v, t), Matrix4x4.identity);
        }

        public void Ring(Material material, float radius, float height, float thickness)
        {
            const int n = 48;
            for (int i = 0; i < n; i++)
                Rod(material, FieldSpec.Direction(i * 360f / n) * radius + Vector3.up * height,
                    FieldSpec.Direction((i + 1.1f) * 360f / n) * radius + Vector3.up * height, thickness);
        }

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
        public GameObject Build(Transform parent, string visualsName = "Visuals")
        {
            var look = new GameObject(visualsName).transform;
            look.SetParent(parent, false);
            foreach (var pair in visuals)
            {
                var mesh = new Mesh { indexFormat = IndexFormat.UInt32 };
                mesh.CombineMeshes(pair.Value.ToArray(), true, true);
                mesh.RecalculateBounds();
                var go = new GameObject(pair.Key.name);
                go.transform.SetParent(look, false);
                go.AddComponent<MeshFilter>().sharedMesh = Save(mesh, pair.Key.name);
                go.AddComponent<MeshRenderer>().sharedMaterial = pair.Key;
            }
            if (colliders.Count == 0) return look.gameObject;
            var solid = new GameObject("Colliders").transform;
            solid.SetParent(parent, false);
            foreach (var add in colliders) add(solid);
            return look.gameObject;
        }

        Mesh Save(Mesh mesh, string label)
        {
            mesh.name = $"{name} {label}";
            AssetDatabase.CreateAsset(mesh, $"{SceneBuilder.Generated}/Meshes/{name} {label} {meshCount++}.asset");
            return mesh;
        }

        static GameObject Child(Transform parent, string label, Matrix4x4 m)
        {
            var go = new GameObject(label);
            go.transform.SetParent(parent, false);
            go.transform.SetLocalPositionAndRotation(m.GetColumn(3), m.rotation);
            return go;
        }

        static Quaternion Along(Vector3 a, Vector3 b)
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

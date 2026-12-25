using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace FrcRl.EditorTools
{
    enum Pose { Sitting, Cheering, Standing, Driving }

    /// <summary>Simple people made of rounded limbs. Every part takes its color from one square of the palette texture.</summary>
    static class Figures
    {
        public struct Clothes
        {
            public int skin, hair, shirt, trousers;
            public static Clothes Random(System.Random r, int shirt) => new Clothes { skin = r.Next(16), hair = r.Next(16), shirt = shirt, trousers = r.Next(16) };
        }

        const int SkinRow = 0, HairRow = 1, ShirtRow = 2, TrouserRow = 3;
        /// <summary>Shirt colors at these columns.</summary>
        public const int BlueShirt = 0, RedShirt = 1, WhiteShirt = 2, BlackShirt = 3, OrangeShirt = 4, YellowShirt = 6;

        /// <summary>Feet at the origin, facing +Z. Sitting people sit at 0.42 m.</summary>
        public static Mesh Make(Pose pose, Clothes look, int sides, float height = 1f)
        {
            var parts = new List<CombineInstance>();
            void Limb(Vector3 a, Vector3 b, float r0, float r1, int row, int column)
            {
                float l = Vector3.Distance(a, b);
                Mesh m = sides <= 5
                    ? Shapes.Prism(4, r0, r1, l, r1 * 0.5f)
                    : Shapes.Lathe(sides, 60f, new Vector2(0f, -r0), new Vector2(r0 * 0.7f, -r0 * 0.7f), new Vector2(r0, 0f), new Vector2(r1, l), new Vector2(r1 * 0.7f, l + r1 * 0.7f), new Vector2(0f, l + r1));
                Add(m, Matrix4x4.TRS(a, Quaternion.FromToRotation(Vector3.up, b - a), Vector3.one), row, column);
            }
            void Add(Mesh m, Matrix4x4 at, int row, int column)
            {
                var uv = new Vector2[m.vertexCount];
                System.Array.Fill(uv, new Vector2((column + 0.5f) / 16f, 1f - (row + 0.5f) / 16f));
                m.uv = uv;
                parts.Add(new CombineInstance { mesh = m, transform = Matrix4x4.Scale(Vector3.one * height) * at });
            }

            bool seated = pose == Pose.Sitting;
            float hip = seated ? 0.50f : 0.88f, shoulder = hip + 0.48f, head = shoulder + 0.24f;
            foreach (float s in new[] { -1f, 1f })
            {
                Vector3 h = new Vector3(s * 0.09f, hip, 0f);
                Vector3 knee = seated ? new Vector3(s * 0.11f, 0.48f, 0.40f) : new Vector3(s * 0.10f, 0.47f, 0.02f);
                Vector3 foot = seated ? new Vector3(s * 0.11f, 0.06f, 0.42f) : new Vector3(s * 0.11f, 0.06f, 0f);
                Limb(h, knee, 0.085f, 0.06f, TrouserRow, look.trousers);
                Limb(knee, foot, 0.06f, 0.045f, TrouserRow, look.trousers);
                if (sides > 5) Limb(foot + new Vector3(0f, -0.02f, -0.03f), foot + new Vector3(0f, -0.02f, 0.13f), 0.045f, 0.04f, ShirtRow, BlackShirt);

                Vector3 top = new Vector3(s * 0.19f, shoulder - 0.03f, 0f);
                Vector3 elbow, hand;
                switch (pose)
                {
                    case Pose.Cheering: elbow = top + new Vector3(s * 0.12f, 0.20f, 0.05f); hand = elbow + new Vector3(s * 0.02f, 0.27f, 0.02f); break;
                    case Pose.Driving: elbow = top + new Vector3(s * 0.04f, -0.24f, 0.06f); hand = new Vector3(s * 0.08f, shoulder - 0.25f, 0.33f); break;
                    case Pose.Sitting: elbow = top + new Vector3(s * 0.03f, -0.25f, 0.05f); hand = new Vector3(s * 0.09f, 0.57f, 0.30f); break;
                    default: elbow = top + new Vector3(s * 0.05f, -0.27f, -0.02f); hand = elbow + new Vector3(0f, -0.25f, 0.06f); break;
                }
                Limb(top, elbow, 0.055f, 0.045f, ShirtRow, look.shirt);
                Limb(elbow, hand, 0.04f, 0.035f, SkinRow, look.skin);
            }
            // Torso wider than it is deep.
            Mesh torso = sides <= 5
                ? Shapes.Prism(6, 0.14f, 0.18f, 0.44f, 0.08f)
                : Shapes.Lathe(sides, 70f, new Vector2(0f, -0.04f), new Vector2(0.145f, -0.02f), new Vector2(0.14f, 0.15f), new Vector2(0.175f, 0.38f), new Vector2(0.15f, 0.47f), new Vector2(0.05f, 0.54f), new Vector2(0f, 0.55f));
            Add(torso, Matrix4x4.TRS(new Vector3(0f, hip - 0.02f, 0f), Quaternion.identity, new Vector3(1.12f, 1f, 0.68f)), ShirtRow, look.shirt);
            Mesh ball = Shapes.Ball(sides <= 5 ? 5 : 14, sides <= 5 ? 3 : 10);
            Add(ball, Matrix4x4.TRS(new Vector3(0f, head, 0.01f), Quaternion.identity, new Vector3(0.18f, 0.24f, 0.21f)), SkinRow, look.skin);
            Add(Shapes.Ball(sides <= 5 ? 5 : 14, sides <= 5 ? 3 : 10), Matrix4x4.TRS(new Vector3(0f, head + 0.035f, -0.022f), Quaternion.identity, new Vector3(0.205f, 0.225f, 0.215f)), HairRow, look.hair);

            Mesh whole = PartBuilder.Combine(parts);
            whole.tangents = Tangents(whole.normals);
            return whole;
        }

        /// <summary>Any direction along the surface will do, but it has to be a real one.</summary>
        static Vector4[] Tangents(Vector3[] normals)
        {
            var t = new Vector4[normals.Length];
            for (int i = 0; i < t.Length; i++)
            {
                Vector3 side = Vector3.Cross(normals[i], Mathf.Abs(normals[i].y) > 0.9f ? Vector3.right : Vector3.up).normalized;
                t[i] = new Vector4(side.x, side.y, side.z, 1f);
            }
            return t;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Corner { public Vector3 position; public uint normal, tangent, uv; }

        /// <summary>Same mesh in under half the memory, for crowds.</summary>
        public static Mesh Pack(Mesh mesh)
        {
            Vector3[] v = mesh.vertices, n = mesh.normals;
            Vector4[] t = Tangents(n);
            Vector2[] u = mesh.uv;
            uint Small(float x, float y, float z, float w)
            {
                uint One(float f) => (byte)(sbyte)Mathf.RoundToInt(Mathf.Clamp(f, -1f, 1f) * 127f);
                return One(x) | One(y) << 8 | One(z) << 16 | One(w) << 24;
            }
            var data = new Corner[v.Length];
            for (int i = 0; i < v.Length; i++)
                data[i] = new Corner { position = v[i], normal = Small(n[i].x, n[i].y, n[i].z, 0f), tangent = Small(t[i].x, t[i].y, t[i].z, 1f), uv = (uint)Mathf.FloatToHalf(u[i].x) | (uint)Mathf.FloatToHalf(u[i].y) << 16 };
            int[] triangles = mesh.triangles;
            var small = new Mesh { indexFormat = mesh.indexFormat };
            small.SetVertexBufferParams(v.Length,
                new VertexAttributeDescriptor(VertexAttribute.Position), new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
                new VertexAttributeDescriptor(VertexAttribute.Tangent, VertexAttributeFormat.SNorm8, 4), new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float16, 2));
            small.SetVertexBufferData(data, 0, 0, data.Length);
            small.SetTriangles(triangles, 0);
            return small;
        }
    }
}

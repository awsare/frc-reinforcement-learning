using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace FrcRl.EditorTools
{
    /// <summary>Stores meshes in under half the memory, for crowds.</summary>
    static class SmallMesh
    {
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

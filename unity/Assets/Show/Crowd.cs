using System;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace FrcRl.Show
{
    /// <summary>
    /// The audience. Everyone picks their own moment to clap or jump up, and everyone in the same pose is
    /// drawn together, so thousands of people cost about as much as a few robots.
    /// </summary>
    [ExecuteAlways]
    public class Crowd : MonoBehaviour
    {
        /// <summary>One person in one set of clothes, in every pose, for close up and far away.</summary>
        [Serializable]
        public class Look
        {
            [Tooltip("0 = cheers for anyone, 1 = blue fans, 2 = red fans")] public int side;
            public Mesh[] near, far;
        }

        const int Poses = 9, Clap = 2, Stand = 5; // two ways to sit, three steps of a clap, four on their feet
        const float NearDistance = 8.5f;

        [SerializeField] Look[] looks;
        [SerializeField] Material material;
        [Tooltip("Where everyone sits, and in w which way they face")]
        [SerializeField] Vector4[] spots;
        [SerializeField] int[] who;
        [SerializeField] int[] sides;
        [SerializeField] float[] sizes;

        readonly float[] excitement = new float[3];
        readonly Plane[] view = new Plane[6];
        Matrix4x4[] places;
        float[] mood, phase, pace;
        byte[] state;
        int[] group, count, start;
        NativeArray<Matrix4x4> drawn;
        RenderParams how;

        public void Configure(Look[] cast, Material paint, Vector4[] where, int[] person, int[] fans, float[] height)
        {
            looks = cast; material = paint; spots = where; who = person; sides = fans; sizes = height;
            OnDisable();
            OnEnable();
        }

        public int Count => spots?.Length ?? 0;

        /// <summary>Loudest part of the crowd right now, 0 to 1. The crowd sound follows this.</summary>
        public float Energy => Mathf.Max(excitement[0], Mathf.Max(excitement[1], excitement[2]));

        /// <summary>Gets fans going. Strength 1 has everyone on their feet.</summary>
        public void Cheer(Alliance? side, float strength)
        {
            for (int i = 0; i < 3; i++)
            {
                bool own = side == null || i == 0 || i == (side == Alliance.Blue ? 1 : 2);
                excitement[i] = Mathf.Min(1f, Mathf.Max(excitement[i], excitement[i] * 0.5f + (own ? strength : strength * 0.15f)));
            }
        }

        void OnEnable()
        {
            if (spots == null || spots.Length == 0 || looks == null || material == null) return;
            var r = new System.Random(5);
            int n = spots.Length, groups = looks.Length * Poses * 2;
            places = new Matrix4x4[n];
            mood = new float[n]; phase = new float[n]; pace = new float[n];
            state = new byte[n];
            group = new int[n];
            count = new int[groups];
            start = new int[groups];
            drawn = new NativeArray<Matrix4x4>(n, Allocator.Persistent);
            var area = new Bounds(transform.position, Vector3.zero);
            for (int i = 0; i < n; i++)
            {
                places[i] = transform.localToWorldMatrix * Matrix4x4.TRS(spots[i], Quaternion.Euler(0f, spots[i].w, 0f), Vector3.one * sizes[i]);
                area.Encapsulate(places[i].GetPosition());
                mood[i] = (float)r.NextDouble();
                phase[i] = (float)r.NextDouble();
                pace[i] = 0.8f + 0.45f * (float)r.NextDouble();
            }
            area.Expand(4f);
            how = new RenderParams(material) { worldBounds = area, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = true, layer = gameObject.layer, lightProbeUsage = LightProbeUsage.Off };
        }

        void OnDisable()
        {
            if (drawn.IsCreated) drawn.Dispose();
        }

        void Update()
        {
            for (int i = 0; i < 3; i++) excitement[i] = Mathf.MoveTowards(excitement[i], 0f, Time.deltaTime * 0.22f);
        }

        void LateUpdate()
        {
            if (!drawn.IsCreated) return;
            Camera eye = Camera.main;
            bool playing = Application.isPlaying && eye != null;
            Vector3 from = eye != null ? eye.transform.position : Vector3.zero;
            if (playing) GeometryUtility.CalculateFrustumPlanes(eye, view);
            Array.Clear(count, 0, count.Length);
            float now = Application.isPlaying ? Time.time : 0f;
            for (int i = 0; i < places.Length; i++)
            {
                Vector3 at = new Vector3(places[i].m03, places[i].m13 + 0.8f, places[i].m23);
                if (playing && !InView(at)) { group[i] = -1; continue; }
                int near = (at - from).sqrMagnitude < NearDistance * NearDistance ? 0 : 1;
                int g = (who[i] * Poses + PoseOf(i, now)) * 2 + near;
                group[i] = g;
                count[g]++;
            }
            int total = 0;
            for (int g = 0; g < count.Length; g++) { start[g] = total; total += count[g]; count[g] = 0; }
            for (int i = 0; i < places.Length; i++)
            {
                int g = group[i];
                if (g < 0) continue;
                Matrix4x4 m = places[i];
                if (state[i] == 2) m.m13 += Mathf.Abs(Mathf.Sin((now * 1.6f * pace[i] + phase[i]) * Mathf.PI * 2f)) * 0.10f * (0.35f + excitement[sides[i]]);
                drawn[start[g] + count[g]++] = m;
            }
            for (int g = 0; g < count.Length; g++)
            {
                if (count[g] == 0) continue;
                Look look = looks[g / 2 / Poses];
                Graphics.RenderMeshInstanced(how, (g % 2 == 0 ? look.near : look.far)[g / 2 % Poses], 0, drawn, count[g], start[g]);
            }
        }

        bool InView(Vector3 at)
        {
            for (int p = 0; p < 6; p++) if (view[p].GetDistanceToPoint(at) < -1.3f) return false;
            return true;
        }

        /// <summary>Sits, then claps, then stands up as the excitement passes this person's own limits.</summary>
        int PoseOf(int i, float now)
        {
            float e = excitement[sides[i]], slack = state[i] * 0.05f;
            // A few people always have something to clap about.
            bool restless = Mathf.Repeat(now * 0.045f * pace[i] + phase[i] * 7f, 1f) < 0.07f;
            state[i] = (byte)(e + slack > 0.24f + 0.70f * mood[i] ? 2 : e + slack > 0.05f + 0.40f * mood[i] || restless ? 1 : 0);
            if (state[i] == 0) return phase[i] < 0.5f ? 0 : 1;
            if (state[i] == 1) return Clap + (int)Mathf.PingPong(now * 13f * pace[i] + phase[i] * 4f, 2.999f);
            return Stand + (phase[i] < 0.5f ? 0 : 2) + ((int)(now * 3.4f * pace[i] + phase[i] * 2f) & 1);
        }
    }
}

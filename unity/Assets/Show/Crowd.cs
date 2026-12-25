using UnityEngine;

namespace FrcRl.Show
{
    /// <summary>
    /// Makes the audience move. People are merged into interleaved groups, so moving a few dozen
    /// objects looks like thousands of people each doing their own thing.
    /// </summary>
    public class Crowd : MonoBehaviour
    {
        [System.Serializable]
        public struct Group
        {
            public Transform body;
            public MeshFilter filter;
            public Mesh sitting, cheering;
            [Tooltip("0 = cheers for anyone, 1 = blue fans, 2 = red fans")] public int side;
        }

        [SerializeField] Group[] groups;

        readonly float[] excitement = new float[3];
        float[] mood, phase, pace;
        bool[] up;

        public void Configure(Group[] all) => groups = all;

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

        void Awake()
        {
            var r = new System.Random(5);
            mood = new float[groups.Length];
            phase = new float[groups.Length];
            pace = new float[groups.Length];
            up = new bool[groups.Length];
            for (int i = 0; i < groups.Length; i++)
            {
                mood[i] = 0.15f + 0.75f * (float)r.NextDouble();
                phase[i] = 6.28f * (float)r.NextDouble();
                pace[i] = 7f + 4f * (float)r.NextDouble();
            }
        }

        void Update()
        {
            for (int i = 0; i < 3; i++) excitement[i] = Mathf.MoveTowards(excitement[i], 0f, Time.deltaTime * 0.22f);
            for (int i = 0; i < groups.Length; i++)
            {
                float e = excitement[groups[i].side];
                bool cheer = e > mood[i] + (up[i] ? -0.12f : 0f);
                if (cheer != up[i])
                {
                    up[i] = cheer;
                    groups[i].filter.sharedMesh = cheer ? groups[i].cheering : groups[i].sitting;
                }
                float t = Time.time * (cheer ? pace[i] : 0.9f) + phase[i];
                float hop = cheer ? Mathf.Abs(Mathf.Sin(t)) * 0.13f * (0.4f + e) : 0f;
                groups[i].body.localPosition = new Vector3(Mathf.Sin(t * 0.5f) * (cheer ? 0.025f : 0.012f), hop, 0f);
            }
        }
    }
}

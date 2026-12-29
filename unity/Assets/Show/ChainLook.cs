using UnityEngine;

namespace FrcRl.Show
{
    /// <summary>
    /// One chain of a stage. It sags between two legs, and the hooks of a robot that hangs from it pull it straight. Only
    /// for looks: the climb itself knows nothing about it.
    /// </summary>
    public class ChainLook : MonoBehaviour
    {
        public const int Pieces = 22;
        public const float PieceLength = 0.126f;

        const float HalfSpan = 1.25f, Hook = 0.27f; // metres from the middle of the chain to a leg and to a hook
        const int Samples = 40;

        [SerializeField] Alliance side;
        [SerializeField] int lane;
        [SerializeField] Transform[] pieces;

        static readonly Vector2[] line = new Vector2[Samples + 1];

        Field field;
        float loaded = -1f, shown = -1f;

        public void Configure(Alliance alliance, int number, Transform[] parts)
        {
            side = alliance;
            lane = number;
            pieces = parts;
            Vector3 way = FieldSpec.Direction(lane == 0 ? 0f : lane == 1 ? 120f : -120f);
            way.x *= CrescendoSpec.Out(side);
            transform.SetLocalPositionAndRotation(CrescendoSpec.Point(side, CrescendoSpec.StageFromWall, 0f, 0f) + way * CrescendoSpec.ChainRadius, Quaternion.LookRotation(way));
            Draw(0f);
        }

        void Start() => field = GetComponentInParent<Field>();

        void LateUpdate()
        {
            float goal = 0f;
            foreach (Robot r in field.Robots)
            {
                Climber c = r.Climber;
                if (r.Alliance != side || !c.OffFloor || c.Lane != lane) continue;
                // The hooks arrive a little before the robot leaves the floor.
                goal = c.State == ClimbState.Hanging ? 1f : Mathf.InverseLerp(0.28f, 0.6f, c.Progress);
            }
            loaded = Mathf.MoveTowards(loaded, goal, Time.deltaTime * 4f);
            if (Mathf.Abs(loaded - shown) > 0.001f) Draw(loaded);
        }

        /// <summary>Height of the chain at a distance from its middle.</summary>
        static float Height(float x, float load)
        {
            const float ends = CrescendoSpec.ChainEnds, low = CrescendoSpec.ChainLow;
            x = Mathf.Abs(x);
            float free = Mathf.Lerp(low, ends, x * x / (HalfSpan * HalfSpan));
            float held = Mathf.Lerp(CrescendoSpec.ChainGrip, ends, Mathf.InverseLerp(Hook, HalfSpan, x));
            return Mathf.Lerp(free, held, load);
        }

        void Draw(float load)
        {
            shown = load;
            float length = 0f;
            for (int i = 0; i <= Samples; i++)
            {
                float x = Mathf.Lerp(-HalfSpan, HalfSpan, i / (float)Samples);
                line[i] = new Vector2(x, Height(x, load));
                if (i > 0) length += Vector2.Distance(line[i - 1], line[i]);
            }
            // Spread the pieces evenly along it.
            int at = 0;
            float before = 0f;
            for (int i = 0; i < pieces.Length; i++)
            {
                float wanted = (i + 0.5f) / pieces.Length * length, step;
                while (before + (step = Vector2.Distance(line[at], line[at + 1])) < wanted && at < Samples - 1)
                {
                    before += step;
                    at++;
                }
                Vector2 p = Vector2.Lerp(line[at], line[at + 1], (wanted - before) / step), way = line[at + 1] - line[at];
                pieces[i].localPosition = p;
                pieces[i].localRotation = Quaternion.LookRotation(way);
                pieces[i].localScale = new Vector3(1f, 1f, length / pieces.Length / PieceLength);
            }
        }
    }
}

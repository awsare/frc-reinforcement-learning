using UnityEngine;

namespace FrcRl.Show
{
    /// <summary>
    /// Watches the match and cues everything around it: lights, audience, sound, effects. It only
    /// listens. Nothing here can change what happens on the field.
    /// </summary>
    public class ShowDirector : MonoBehaviour
    {
        [SerializeField] Field field;
        [SerializeField] Crowd crowd;
        [SerializeField] LightShow lights;
        [SerializeField] SoundBooth booth;
        [SerializeField] Effects effects;
        [SerializeField] Renderer[] upperRings, lowerRings;

        static readonly int Emissive = Shader.PropertyToID("_EmissiveColor");
        static readonly Color BlueLight = new Color(0.02f, 0.14f, 1f), RedLight = new Color(1f, 0.02f, 0.03f), Resting = new Color(0.01f, 1f, 0.05f);

        readonly float[] flash = new float[2];
        readonly Color[] flashColor = new Color[2];
        readonly Rung[] rungs = new Rung[16];
        readonly bool[] amplified = new bool[2];
        MaterialPropertyBlock block;
        MatchPhase lastPhase;
        bool wasEndgame, loud = true;

        public SoundBooth Booth => booth;
        public Effects Effects => effects;
        /// <summary>False while the menu is up, so the demo match behind it stays quiet.</summary>
        public bool Loud
        {
            get => loud;
            set
            {
                loud = value;
                SoundBooth.FieldLevel = loud ? 1f : 0.08f;
            }
        }

        public void Configure(Field target, Crowd audience, LightShow show, SoundBooth sounds, Effects fx, Renderer[] upper, Renderer[] lower)
        {
            field = target; crowd = audience; lights = show; booth = sounds; effects = fx; upperRings = upper; lowerRings = lower;
        }

        void Start()
        {
            block = new MaterialPropertyBlock();
            field.CargoScored += Scored;
            field.WasReset += Restart;
            field.Match.FoulCalled += Foul;
            foreach (Robot r in field.GetComponentsInChildren<Robot>(true))
            {
                r.Shot += Shot;
                r.PickedUp += PickedUp;
                if (r.TryGetComponent(out RobotSound sound)) sound.Hit += Hit;
            }
            Restart();
        }

        void Scored(Cargo ball, Goal goal)
        {
            bool upper = goal == Goal.Upper;
            int ring = upper ? 0 : 1;
            flash[ring] = 1f;
            flashColor[ring] = ball.Alliance == Alliance.Blue ? BlueLight : RedLight;
            crowd.Cheer(ball.Alliance, upper ? 0.30f : 0.16f);
            lights.Burst(ball.Alliance, upper ? 0.45f : 0.2f);
            if (Loud) booth.Points(upper ? 1f : 0.6f);
        }

        void Shot(Robot robot, Cargo ball)
        {
            effects.Trail(ball);
            booth.Shoot(ball.transform.position);
        }

        void PickedUp(Robot robot, Cargo ball) => booth.Ball(robot.transform.position);

        void Hit(Robot robot, Robot other, Vector3 at, float strength)
        {
            booth.Hit(at, strength);
            effects.Sparks(at, strength);
        }

        void Foul(Alliance receiver, int points, string reason)
        {
            if (Loud) booth.Foul();
        }

        void Restart()
        {
            lights.Drama = 0f;
            lights.Celebrating = false;
            lastPhase = MatchPhase.Playing;
            wasEndgame = false;
            System.Array.Clear(rungs, 0, rungs.Length);
            effects.Clear();
        }

        void Update()
        {
            Match match = field.Match;
            if (match.IsEndgame && !wasEndgame)
            {
                wasEndgame = true;
                lights.Drama = 1f;
                crowd.Cheer(null, 0.6f);
                if (Loud) booth.Endgame();
            }
            for (int i = 0; i < field.Robots.Count && i < rungs.Length; i++)
            {
                Climber c = field.Robots[i].Climber;
                if (c.Rung == rungs[i]) continue;
                if (c.Rung > rungs[i])
                {
                    crowd.Cheer(field.Robots[i].Alliance, 0.25f + 0.15f * (c.Rung == Rung.Chain ? 2 : (int)c.Rung));
                    lights.Burst(field.Robots[i].Alliance, 0.35f);
                    booth.Latch(field.Robots[i].transform.position + Vector3.up);
                }
                rungs[i] = c.Rung;
            }
            if (field.Speakers) WatchAmps();
            if (match.Phase != lastPhase)
            {
                if (match.Phase == MatchPhase.Settling && Loud) booth.EndHorn();
                if (match.Phase == MatchPhase.Finished) Celebrate(match);
                lastPhase = match.Phase;
            }
            ShowRings(upperRings, 0);
            ShowRings(lowerRings, 1);
        }

        /// <summary>The hall turns up along with a speaker.</summary>
        void WatchAmps()
        {
            for (int i = 0; i < 2; i++)
            {
                bool now = field.Speakers.IsLoud((Alliance)i);
                if (now && !amplified[i])
                {
                    crowd.Cheer((Alliance)i, 0.55f);
                    lights.Burst((Alliance)i, 0.8f);
                    if (Loud) booth.Amplified();
                }
                amplified[i] = now;
            }
        }

        void Celebrate(Match match)
        {
            int blue = match.Total(Alliance.Blue), red = match.Total(Alliance.Red);
            Alliance? winner = blue == red ? null : blue > red ? Alliance.Blue : Alliance.Red;
            lights.Winner = winner;
            lights.Celebrating = true;
            crowd.Cheer(winner, 1f);
            effects.Confetti(winner);
        }

        void ShowRings(Renderer[] rings, int i)
        {
            flash[i] = Mathf.MoveTowards(flash[i], 0f, Time.deltaTime * 0.9f);
            float blink = flash[i] > 0f ? 0.5f + 0.5f * Mathf.Cos(flash[i] * 40f) : 0f;
            Color c = flash[i] > 0f ? flashColor[i] * (300f + 5200f * blink * flash[i]) : Resting * 450f;
            block.SetVector(Emissive, c);
            foreach (Renderer r in rings) r.SetPropertyBlock(block);
        }
    }
}

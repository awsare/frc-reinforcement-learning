using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace FrcRl.Show
{
    /// <summary>Drives the moving stage lights: slow sweeps during play, bursts for goals, chases for the endgame and the winner.</summary>
    public class LightShow : MonoBehaviour
    {
        [System.Serializable]
        public struct Beam
        {
            [Tooltip("Turns left and right")] public Transform yoke;
            [Tooltip("Tilts up and down")] public Transform head;
            public Light light;
            public Renderer lens;
        }

        [SerializeField] Beam[] beams;
        [SerializeField] float candela = 60000f;

        static readonly Color BlueLight = new Color(0.10f, 0.30f, 1f), RedLight = new Color(1f, 0.08f, 0.08f), WhiteLight = new Color(0.85f, 0.92f, 1f);
        static readonly int Emissive = Shader.PropertyToID("_EmissiveColor");

        Color[] now;
        MaterialPropertyBlock block;
        float burst, burstAge;
        Alliance? burstSide;

        /// <summary>0 in normal play, 1 for the endgame chase.</summary>
        public float Drama { get; set; }
        /// <summary>Set while celebrating. Null shows both colors.</summary>
        public Alliance? Winner { get; set; }
        public bool Celebrating { get; set; }

        public void Configure(Beam[] all, float brightness)
        {
            beams = all;
            candela = brightness;
        }

        /// <summary>Flashes the lights in an alliance's color.</summary>
        public void Burst(Alliance? side, float strength)
        {
            burst = Mathf.Max(burst, strength);
            burstSide = side;
            burstAge = 0f;
        }

        void Awake()
        {
            now = new Color[beams.Length];
            block = new MaterialPropertyBlock();
        }

        void Update()
        {
            float t = Time.time;
            burst = Mathf.MoveTowards(burst, 0f, Time.deltaTime * 1.3f);
            burstAge += Time.deltaTime;
            for (int i = 0; i < beams.Length; i++)
            {
                bool blueHalf = beams[i].yoke.position.x < 0f;
                float speed = Celebrating ? 1.5f : Mathf.Lerp(0.22f, 0.7f, Drama), k = i * 1.7f;
                float pan = Mathf.Sin(t * speed + k) * 70f + Mathf.Sin(t * speed * 0.37f + k * 2f) * 40f;
                float tilt = 38f + 20f * Mathf.Sin(t * speed * 0.8f + k * 1.3f) - burst * 12f;
                beams[i].yoke.localRotation = Quaternion.Euler(0f, pan, 0f);
                beams[i].head.localRotation = Quaternion.Euler(tilt, 0f, 0f);

                Color goal = blueHalf ? BlueLight : RedLight;
                float level = 0.55f;
                if (Celebrating)
                {
                    goal = Winner == null ? goal : Winner == Alliance.Blue ? BlueLight : RedLight;
                    if (i % 4 == (int)(t * 3f) % 4) goal = WhiteLight;
                    level = 1.3f;
                }
                else if (Drama > 0f)
                {
                    level = 0.55f + Drama * 0.6f * Mathf.Pow(0.5f + 0.5f * Mathf.Sin(t * 4f - i * 0.8f), 2f);
                }
                if (burst > 0f)
                {
                    Color flash = burstSide == null ? WhiteLight : burstSide == Alliance.Blue ? BlueLight : RedLight;
                    goal = Color.Lerp(goal, flash, burst * 1.5f);
                    level += burst * 1.6f;
                }
                now[i] = Color.Lerp(now[i], goal * level, 1f - Mathf.Exp(-9f * Time.deltaTime));
                float strength = Mathf.Max(now[i].r, Mathf.Max(now[i].g, now[i].b)) + 1e-4f;
                beams[i].light.color = now[i] / strength;
                beams[i].light.intensity = candela * strength;
                block.SetVector(Emissive, now[i].linear * 9000f);
                beams[i].lens.SetPropertyBlock(block);
            }
        }
    }
}

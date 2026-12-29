using UnityEngine;

namespace FrcRl.Show
{
    /// <summary>
    /// The lights on the speakers and amps. The strip on a speaker blinks when a note goes in and stays bright while it is
    /// amplified. The marks around the dial below it count down the seconds, and the amp has a lamp for each note in it.
    /// </summary>
    public class SpeakerLights : MonoBehaviour
    {
        [System.Serializable]
        class Side { public Renderer[] hood, marks, amp; }

        [SerializeField] Side blue = new Side(), red = new Side();

        static readonly int Emissive = Shader.PropertyToID("_EmissiveColor");
        static readonly Color BlueLight = new Color(0.02f, 0.14f, 1f), RedLight = new Color(1f, 0.02f, 0.03f);

        readonly float[] flash = new float[4];
        MaterialPropertyBlock block;
        CrescendoGoals goals;

        public void Set(Alliance side, Renderer[] hood, Renderer[] marks, Renderer[] amp)
        {
            Side s = side == Alliance.Blue ? blue : red;
            (s.hood, s.marks, s.amp) = (hood, marks, amp);
        }

        void Start()
        {
            block = new MaterialPropertyBlock();
            goals = GetComponent<CrescendoGoals>();
            GetComponentInParent<Field>().CargoScored += (note, goal) => flash[(int)note.Alliance + (goal == Goal.Upper ? 0 : 2)] = 1f;
        }

        void Update()
        {
            Show(Alliance.Blue, blue, BlueLight * 1.5f);
            Show(Alliance.Red, red, RedLight * 1.1f);
        }

        void Show(Alliance side, Side s, Color color)
        {
            int i = (int)side;
            CrescendoGoals.Amplifier amplifier = goals.AmplifierOf(side);
            bool loud = amplifier.timeLeft > 0f;
            float beat = 0.5f + 0.5f * Mathf.Sin(Time.time * 12f);
            Light(s.hood, color * (Blink(i) + (loud ? 700f + 2600f * beat : 260f)));
            for (int m = 0; m < s.marks.Length; m++)
                Light(s.marks[m], color * (loud && m < Mathf.CeilToInt(amplifier.timeLeft / CrescendoSpec.LoudTime * s.marks.Length) ? 2400f : 12f));
            for (int a = 0; a < s.amp.Length; a++)
                Light(s.amp[a], color * (Blink(i + 2) + (loud ? 500f + 2200f * beat : a < amplifier.banked ? 2400f : 12f)));
        }

        float Blink(int i)
        {
            flash[i] = Mathf.MoveTowards(flash[i], 0f, Time.deltaTime * 0.9f);
            return flash[i] > 0f ? 5200f * flash[i] * (0.5f + 0.5f * Mathf.Cos(flash[i] * 40f)) : 0f;
        }

        void Light(Renderer[] all, Color c)
        {
            foreach (Renderer r in all) Light(r, c);
        }

        void Light(Renderer r, Color c)
        {
            block.SetVector(Emissive, c); // SetColor would treat the brightness as a screen color
            r.SetPropertyBlock(block);
        }
    }
}

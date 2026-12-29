using UnityEngine;

namespace FrcRl.Show
{
    /// <summary>Plays everything you hear: the audience, horns, menu sounds and hits around the field.</summary>
    public class SoundBooth : MonoBehaviour
    {
        [SerializeField] Crowd crowd;
        [SerializeField] AudioClip murmur, applause, points, foul, menuMove, menuSelect, menuBack, shoot, ball, latch;
        [SerializeField] AudioClip[] bumps, clangs;

        AudioSource room, clapping, house;
        readonly AudioSource[] spots = new AudioSource[10];
        int nextSpot;
        AudioClip start, end, warning, tick, check, good, great, slip, amplified;

        /// <summary>0 to 1. Turns the audience down while the announcer talks.</summary>
        public float Duck { get; set; }
        /// <summary>0 to 1. How loud robots, shots and hits are. Low behind the menu.</summary>
        public static float FieldLevel { get; set; } = 1f;
        /// <summary>0 to 1. Set by the options menu.</summary>
        public static float Volume { get => AudioListener.volume; set => AudioListener.volume = Mathf.Clamp01(value); }

        public void Configure(Crowd audience, AudioClip[] beds, AudioClip[] menu, AudioClip[] field, AudioClip[] soft, AudioClip[] hard)
        {
            crowd = audience;
            murmur = beds[0]; applause = beds[1];
            menuMove = menu[0]; menuSelect = menu[1]; menuBack = menu[2]; points = menu[3]; foul = menu[4];
            shoot = field[0]; ball = field[1]; latch = field[2];
            bumps = soft; clangs = hard;
        }

        void Awake()
        {
            room = Source("Murmur", murmur, 0.16f);
            clapping = Source("Applause", applause, 0f);
            house = Source("House", null, 1f);
            house.ignoreListenerPause = true; // menu sounds while the game is paused
            for (int i = 0; i < spots.Length; i++)
            {
                spots[i] = Source($"Spot {i + 1}", null, 1f);
                spots[i].spatialBlend = 1f;
                spots[i].minDistance = 3f;
                spots[i].maxDistance = 45f;
            }
            start = Synth.Horn("Start horn", 0.9f, 392f, 494f, 587f);
            end = Synth.Horn("End horn", 1.9f, 147f, 185f, 220f);
            warning = Synth.Chime("Endgame chime", 0.16f, 784f, 988f, 784f, 988f, 1175f);
            tick = Synth.Chime("Count", 0.2f, 660f);
            check = Synth.Chime("Skill check", 0.09f, 988f, 1480f);
            good = Synth.Chime("Good check", 0.05f, 1175f);
            great = Synth.Chime("Great check", 0.07f, 1175f, 1568f, 2093f);
            amplified = Synth.Chime("Amplified", 0.11f, 523f, 659f, 784f, 1047f, 1319f);
            slip = Synth.Horn("Slip", 0.35f, 92f, 98f);
        }

        AudioSource Source(string name, AudioClip clip, float volume)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.volume = volume;
            s.clip = clip;
            s.loop = clip != null;
            if (clip) s.Play();
            return s;
        }

        void Update()
        {
            float energy = crowd ? crowd.Energy : 0f, follow = 1f - Mathf.Exp(-4f * Time.unscaledDeltaTime);
            clapping.volume = Mathf.Lerp(clapping.volume, Mathf.Pow(energy, 1.4f) * 0.75f * (1f - 0.45f * Duck), follow);
            room.volume = Mathf.Lerp(room.volume, (0.15f + 0.30f * energy) * (1f - 0.35f * Duck), follow);
            room.pitch = 1f + 0.05f * energy;
        }

        public void StartHorn() => house.PlayOneShot(start, 0.5f);
        public void EndHorn() => house.PlayOneShot(end, 0.6f);
        public void Endgame() => house.PlayOneShot(warning, 0.6f);
        public void Count() => house.PlayOneShot(tick, 0.5f);
        public void Check() => house.PlayOneShot(check, 0.55f);
        public void CheckDone(SkillCheck.Outcome how) => house.PlayOneShot(how == SkillCheck.Outcome.Great ? great : how == SkillCheck.Outcome.Good ? good : slip, 0.5f);
        /// <summary>A speaker was turned up.</summary>
        public void Amplified() => house.PlayOneShot(amplified, 0.6f);
        public void Points(float strength) => house.PlayOneShot(points, 0.25f * strength);
        public void Foul() => house.PlayOneShot(foul, 0.6f);
        public void MenuMove() => house.PlayOneShot(menuMove, 0.5f);
        public void MenuSelect() => house.PlayOneShot(menuSelect, 0.5f);
        public void MenuBack() => house.PlayOneShot(menuBack, 0.5f);
        public void Shoot(Vector3 at) => At(at, shoot, 0.6f, Random.Range(0.9f, 1.1f));
        public void Ball(Vector3 at) => At(at, ball, 0.5f, Random.Range(1.1f, 1.3f));
        public void Latch(Vector3 at) => At(at, latch, 0.9f, Random.Range(0.75f, 0.9f));

        /// <summary>Robot against robot or wall. Strength runs from 0 to 1.</summary>
        public void Hit(Vector3 at, float strength)
        {
            At(at, bumps[Random.Range(0, bumps.Length)], 0.35f + 0.65f * strength, Random.Range(0.6f, 0.8f));
            if (strength > 0.3f) At(at, clangs[Random.Range(0, clangs.Length)], 0.5f * strength, Random.Range(0.7f, 1f));
        }

        void At(Vector3 at, AudioClip clip, float volume, float pitch)
        {
            AudioSource s = spots[nextSpot = (nextSpot + 1) % spots.Length];
            s.transform.position = at;
            s.pitch = pitch;
            s.clip = clip;
            s.loop = false;
            s.volume = volume * FieldLevel;
            s.Play();
        }
    }
}

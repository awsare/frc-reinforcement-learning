using System;
using UnityEngine;

namespace FrcRl.Show
{
    /// <summary>Makes the motor and horn sounds from scratch.</summary>
    static class Synth
    {
        const int Rate = 44100;

        /// <summary>One second of drive motor that loops without a click. Every tone is a whole number of hertz.</summary>
        public static AudioClip Motor()
        {
            var r = new System.Random(3);
            float[] tones = { 110, 220, 331, 440, 663, 880, 1326, 1990 }, loud = { 0.30f, 0.22f, 0.16f, 0.14f, 0.12f, 0.07f, 0.06f, 0.035f };
            return Make("Motor", 1f, t =>
            {
                float s = 0f;
                for (int i = 0; i < tones.Length; i++) s += loud[i] * Mathf.Sin(2f * Mathf.PI * tones[i] * t + 0.6f * Mathf.Sin(2f * Mathf.PI * 9f * t + i));
                return 0.55f * s * (0.9f + 0.1f * Mathf.Sin(2f * Mathf.PI * 27f * t)) + 0.015f * (float)(r.NextDouble() - 0.5);
            });
        }

        /// <summary>Flywheel: a purer whine.</summary>
        public static AudioClip Whine() => Make("Whine", 1f, t =>
            0.30f * Mathf.Sin(2f * Mathf.PI * 600f * t) + 0.18f * Mathf.Sin(2f * Mathf.PI * 1200f * t + 0.4f * Mathf.Sin(2f * Mathf.PI * 13f * t)) + 0.08f * Mathf.Sin(2f * Mathf.PI * 1803f * t));

        /// <summary>Air horn made of slightly detuned reeds.</summary>
        public static AudioClip Horn(string name, float seconds, params float[] notes) => Make(name, seconds, t =>
        {
            float s = 0f;
            foreach (float f in notes)
                for (int h = 1; h <= 9; h++) s += Mathf.Sin(2f * Mathf.PI * f * h * t * (1f + 0.0015f * h) + h) / (h * 0.9f + 0.4f);
            float edge = Mathf.Clamp01(t / 0.03f) * Mathf.Clamp01((seconds - t) / 0.12f);
            return (float)Math.Tanh(s / notes.Length * 0.9f) * 0.55f * edge;
        });

        /// <summary>Short notes one after another, like a warning chime.</summary>
        public static AudioClip Chime(string name, float each, params float[] notes) => Make(name, each * notes.Length + 0.5f, t =>
        {
            float s = 0f;
            for (int i = 0; i < notes.Length; i++)
            {
                float a = t - i * each;
                if (a < 0f) continue;
                s += Mathf.Exp(-a * 5f) * Mathf.Clamp01(a / 0.004f) * (Mathf.Sin(2f * Mathf.PI * notes[i] * a) + 0.35f * Mathf.Sin(2f * Mathf.PI * notes[i] * 2f * a) + 0.12f * Mathf.Sin(2f * Mathf.PI * notes[i] * 3.01f * a));
            }
            return 0.42f * s * Mathf.Clamp01((each * notes.Length + 0.5f - t) / 0.1f);
        });

        static AudioClip Make(string name, float seconds, Func<float, float> wave)
        {
            var data = new float[Mathf.RoundToInt(seconds * Rate)];
            for (int i = 0; i < data.Length; i++) data[i] = Mathf.Clamp(wave((float)i / Rate), -1f, 1f);
            AudioClip clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}

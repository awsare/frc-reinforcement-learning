using UnityEngine;

namespace FrcRl
{
    /// <summary>
    /// Wall visuals the follow camera looks through while it is behind them, so they do not cover the robot. They fade to a
    /// faint see-through version, or disappear if they have none.
    /// </summary>
    public class CutawayWall : MonoBehaviour
    {
        /// <summary>How much of the wall is left when faded, and how long fading takes in seconds.</summary>
        public const float Faint = 0.35f, FadeTime = 0.35f;

        static readonly int baseColor = Shader.PropertyToID("_BaseColor");

        [Tooltip("A point on the face of the wall and the direction into the field, relative to the field")]
        [SerializeField] Vector3 face, inward;
        [SerializeField] Renderer[] parts;
        [SerializeField] Material[] solid, clear;

        MaterialPropertyBlock block;
        bool faded;

        public bool Hidden { get; private set; }
        /// <summary>1 when solid, down to Faint.</summary>
        public float Shown { get; private set; } = 1f;

        public void Configure(Vector3 point, Vector3 intoField)
        {
            face = point;
            inward = intoField;
        }

        /// <summary>The see-through material to use for each part while fading.</summary>
        public void FadeWith(Renderer[] renderers, Material[] seeThrough)
        {
            parts = renderers;
            clear = seeThrough;
            solid = System.Array.ConvertAll(renderers, r => r.sharedMaterial);
        }

        public bool IsInFrontOf(Vector3 camera) => Vector3.Dot(transform.parent.InverseTransformPoint(camera) - face, inward) < 0f;

        public void SetHidden(bool hidden)
        {
            if (hidden == Hidden) return;
            Hidden = hidden;
            if (parts == null || parts.Length == 0) foreach (Renderer r in GetComponentsInChildren<Renderer>()) r.enabled = !hidden;
        }

        void Update()
        {
            float goal = Hidden ? Faint : 1f;
            if (Shown == goal || parts == null || parts.Length == 0) return;
            Shown = Mathf.MoveTowards(Shown, goal, Time.deltaTime * (1f - Faint) / FadeTime);
            bool fade = Shown < 1f;
            if (block == null) block = new MaterialPropertyBlock();
            for (int i = 0; i < parts.Length; i++)
            {
                if (fade != faded) parts[i].sharedMaterial = fade ? clear[i] : solid[i];
                if (fade)
                {
                    Color c = clear[i].GetColor(baseColor);
                    c.a *= Shown;
                    block.SetColor(baseColor, c);
                }
                parts[i].SetPropertyBlock(fade ? block : null);
            }
            faded = fade;
        }
    }
}

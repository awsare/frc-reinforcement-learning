using UnityEngine;

namespace FrcRl
{
    /// <summary>
    /// Wall visuals the follow camera looks through while it is behind them, so they do not cover the robot. They fade to a
    /// faint see-through version, or disappear if they have none. With a reach, it is something that stands on the field
    /// instead, and it fades while it is between the camera and the robot.
    /// </summary>
    public class CutawayWall : MonoBehaviour
    {
        /// <summary>How much of the wall is left when faded, and how long fading takes in seconds.</summary>
        public const float Faint = 0.35f, FadeTime = 0.35f;

        static readonly int baseColor = Shader.PropertyToID("_BaseColor");

        [Tooltip("A point on the face of the wall and the direction into the field, relative to the field")]
        [SerializeField] Vector3 face, inward;
        [Tooltip("For something standing on the field: how far it reaches from that point, m")]
        [SerializeField] float reach;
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

        public void Configure(Vector3 middle, float radius)
        {
            face = middle;
            reach = radius;
        }

        /// <summary>The see-through material to use for each part while fading.</summary>
        public void FadeWith(Renderer[] renderers, Material[] seeThrough)
        {
            parts = renderers;
            clear = seeThrough;
            solid = System.Array.ConvertAll(renderers, r => r.sharedMaterial);
        }

        public bool IsInFrontOf(Vector3 camera) => Vector3.Dot(transform.parent.InverseTransformPoint(camera) - face, inward) < 0f;

        /// <summary>True if it covers what the camera looks at.</summary>
        public bool Covers(Vector3 camera, Vector3 target)
        {
            if (reach <= 0f) return IsInFrontOf(camera);
            Vector3 a = transform.parent.InverseTransformPoint(camera) - face, b = transform.parent.InverseTransformPoint(target) - face;
            Vector2 from = new Vector2(a.x, a.z), way = new Vector2(b.x, b.z) - from;
            float along = Mathf.Clamp01(-Vector2.Dot(from, way) / Mathf.Max(0.01f, way.sqrMagnitude));
            return (from + way * along).magnitude < reach;
        }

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

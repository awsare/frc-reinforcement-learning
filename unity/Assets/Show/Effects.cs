using System.Collections.Generic;
using UnityEngine;

namespace FrcRl.Show
{
    /// <summary>Sparks, ball trails and confetti.</summary>
    public class Effects : MonoBehaviour
    {
        [SerializeField] Material spark, blueTrail, redTrail, blueConfetti, redConfetti, whiteConfetti;

        const float TrailTime = 1.3f;

        ParticleSystem sparks;
        readonly ParticleSystem[] confetti = new ParticleSystem[3];
        readonly List<(TrailRenderer trail, Transform ball, float until)> flying = new List<(TrailRenderer, Transform, float)>();
        readonly Stack<TrailRenderer> spare = new Stack<TrailRenderer>();

        public void Configure(params Material[] m)
        {
            spark = m[0]; blueTrail = m[1]; redTrail = m[2]; blueConfetti = m[3]; redConfetti = m[4]; whiteConfetti = m[5];
        }

        void Awake()
        {
            sparks = System("Sparks", spark, 300);
            var main = sparks.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.15f, 0.45f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.006f, 0.014f);
            main.gravityModifier = 1f;
            var shape = sparks.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.04f;
            var look = sparks.GetComponent<ParticleSystemRenderer>();
            look.renderMode = ParticleSystemRenderMode.Stretch;
            look.velocityScale = 0.03f;
            look.lengthScale = 1.5f;

            Material[] colors = { blueConfetti, redConfetti, whiteConfetti };
            for (int i = 0; i < 3; i++)
            {
                ParticleSystem c = confetti[i] = System("Confetti", colors[i], 1600);
                c.transform.position = new Vector3(0f, 9.3f, 0f);
                main = c.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 9f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 1.2f);
                main.startSize3D = true;
                main.startSizeX = new ParticleSystem.MinMaxCurve(0.04f, 0.07f);
                main.startSizeY = new ParticleSystem.MinMaxCurve(0.02f, 0.035f);
                main.startSizeZ = 1f;
                main.startRotation3D = true;
                main.startRotationX = main.startRotationY = main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, 6.28f);
                main.gravityModifier = 0.35f;
                shape = c.shape;
                shape.shapeType = ParticleSystemShapeType.Box;
                shape.scale = new Vector3(19f, 0.5f, 11f);
                var drag = c.limitVelocityOverLifetime;
                drag.enabled = true;
                drag.limit = 1.3f;
                drag.dampen = 0.12f;
                var spin = c.rotationOverLifetime;
                spin.enabled = true;
                spin.separateAxes = true;
                spin.x = new ParticleSystem.MinMaxCurve(-7f, 7f);
                spin.y = new ParticleSystem.MinMaxCurve(-5f, 5f);
                spin.z = new ParticleSystem.MinMaxCurve(-3f, 3f);
                var flutter = c.noise;
                flutter.enabled = true;
                flutter.strength = 0.5f;
                flutter.frequency = 0.35f;
                look = c.GetComponent<ParticleSystemRenderer>();
                look.alignment = ParticleSystemRenderSpace.World;
            }
        }

        ParticleSystem System(string name, Material material, int most)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<ParticleSystem>();
            s.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = s.main;
            main.playOnAwake = false;
            main.loop = false;
            main.maxParticles = most;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = s.emission;
            emission.enabled = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return s;
        }

        public void Sparks(Vector3 at, float strength)
        {
            if (strength < 0.35f) return;
            sparks.transform.position = at;
            sparks.Emit(Mathf.RoundToInt(6f + 26f * strength));
        }

        /// <summary>Winner's color, or both for a tie.</summary>
        public void Confetti(Alliance? winner)
        {
            if (winner != Alliance.Red) confetti[0].Emit(winner == null ? 600 : 1100);
            if (winner != Alliance.Blue) confetti[1].Emit(winner == null ? 600 : 1100);
            confetti[2].Emit(450);
        }

        public void Trail(Cargo ball)
        {
            TrailRenderer t = spare.Count > 0 ? spare.Pop() : NewTrail();
            t.sharedMaterial = ball.Alliance == Alliance.Blue ? blueTrail : redTrail;
            t.transform.position = ball.transform.position;
            t.Clear();
            t.emitting = true;
            flying.Add((t, ball.transform, Time.time + TrailTime));
        }

        TrailRenderer NewTrail()
        {
            var go = new GameObject("Ball trail");
            go.transform.SetParent(transform, false);
            var t = go.AddComponent<TrailRenderer>();
            t.time = 0.28f;
            t.minVertexDistance = 0.05f;
            t.widthCurve = AnimationCurve.EaseInOut(0f, 0.17f, 1f, 0f);
            t.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            t.numCapVertices = 3;
            return t;
        }

        void LateUpdate()
        {
            for (int i = flying.Count - 1; i >= 0; i--)
            {
                var (trail, ball, until) = flying[i];
                if (Time.time < until && ball && Vector3.Distance(ball.position, trail.transform.position) < 2f)
                {
                    trail.transform.position = ball.position;
                    continue;
                }
                trail.emitting = false;
                if (Time.time < until + 0.3f) continue;
                flying.RemoveAt(i);
                spare.Push(trail);
            }
        }

        public void Clear()
        {
            foreach (ParticleSystem c in confetti) c.Clear();
            sparks.Clear();
        }
    }
}

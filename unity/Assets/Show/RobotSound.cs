using UnityEngine;

namespace FrcRl.Show
{
    /// <summary>Drive motors and flywheel, heard from where the robot is. Also notices hard hits.</summary>
    public class RobotSound : MonoBehaviour
    {
        static AudioClip motorClip, whineClip;

        Robot robot;
        RobotLook look;
        AudioSource motor, whine;
        float lastHit;

        /// <summary>Raised for collisions worth hearing: this robot, the other one if any, where, and how hard from 0 to 1.</summary>
        public event System.Action<Robot, Robot, Vector3, float> Hit;

        void Awake()
        {
            robot = GetComponent<Robot>();
            look = GetComponent<RobotLook>();
            if (motorClip == null) { motorClip = Synth.Motor(); whineClip = Synth.Whine(); }
            motor = Loop(motorClip);
            whine = Loop(whineClip);
        }

        AudioSource Loop(AudioClip clip)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.clip = clip;
            s.loop = true;
            s.volume = 0f;
            s.spatialBlend = 1f;
            s.dopplerLevel = 0.3f;
            s.minDistance = 1.6f;
            s.maxDistance = 35f;
            s.time = Random.value * 0.9f;
            return s;
        }

        void OnEnable()
        {
            motor.Play();
            whine.Play();
        }

        void Update()
        {
            if (robot.Field == null) return;
            float speed = robot.Climber.OffFloor ? (robot.Climber.State == ClimbState.Climbing ? 1.6f : 0f)
                : robot.Body.linearVelocity.magnitude + 0.3f * Mathf.Abs(robot.Body.angularVelocity.y);
            // Straining against another robot is loud even when nobody moves.
            float strain = robot.DriveRequest.magnitude > 1f ? Mathf.Clamp01(1f - speed / robot.DriveRequest.magnitude) * 0.5f : 0f;
            float follow = 1f - Mathf.Exp(-10f * Time.deltaTime), k = Mathf.Clamp01(speed / robot.Spec.maxSpeed);
            motor.pitch = Mathf.Lerp(motor.pitch, 0.45f + 1.35f * k + 0.25f * strain, follow);
            motor.volume = Mathf.Lerp(motor.volume, speed < 0.05f && strain < 0.05f ? 0f : (0.08f + 0.20f * k + 0.14f * strain) * SoundBooth.FieldLevel, follow);
            whine.pitch = 0.3f + 1.1f * look.Flywheel;
            whine.volume = 0.055f * look.Flywheel * SoundBooth.FieldLevel;
        }

        /// <summary>For a copy of a match: a hit from the real one. The copy replays moments, so its own hits do not count.</summary>
        public void Repeat(Robot other, Vector3 at, float strength) => Hit?.Invoke(robot, other, at, strength);

        void OnCollisionEnter(Collision c)
        {
            if (robot.Field != null && robot.Field.IsCopy) return;
            if (c.contactCount == 0 || Time.time - lastHit < 0.18f) return;
            if (c.rigidbody && c.rigidbody.TryGetComponent(out Cargo _)) return;
            ContactPoint p = c.GetContact(0);
            float speed = Mathf.Abs(Vector3.Dot(c.relativeVelocity, p.normal));
            if (speed < 0.7f) return;
            lastHit = Time.time;
            Hit?.Invoke(robot, c.rigidbody ? c.rigidbody.GetComponent<Robot>() : null, p.point, Mathf.Clamp01((speed - 0.5f) / 4.5f));
        }
    }
}

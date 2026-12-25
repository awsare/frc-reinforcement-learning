using UnityEngine;

namespace FrcRl.Show
{
    /// <summary>
    /// The game's camera. Chase sits behind a robot and looks past it at the middle of the field. There is
    /// also a driver station view, a broadcast view, and slow crane shots for the menu and introductions.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class PlayCamera : MonoBehaviour
    {
        [SerializeField] CutawayWall[] walls;
        [SerializeField] Showroom stage;

        Camera lens;
        Vector3 smoothed, velocity, look, lookVelocity;
        float shake, seed;
        bool cut = true;
        PlayView shown;
        Robot last;

        /// <summary>The robot to follow, or null for a crane shot.</summary>
        public Robot Target { get; set; }

        public void Configure(CutawayWall[] cutaways, Showroom showroom)
        {
            walls = cutaways;
            stage = showroom;
        }

        void Awake() => lens = GetComponent<Camera>();

        public void Shake(float strength) => shake = Mathf.Max(shake, strength);

        /// <summary>Jumps to the new view instead of gliding there.</summary>
        public void Cut() => cut = true;

        void LateUpdate()
        {
            if (Target != last || PlayOptions.View != shown) cut = true;
            last = Target;
            shown = PlayOptions.View;
            Vector3 position;
            Quaternion rotation;
            float field;
            if (Target == null && stage != null && stage.Open) stage.View(lens.aspect, out position, out rotation, out field);
            else if (Target == null) Crane(out position, out rotation, out field);
            else if (shown == PlayView.Chase) Chase(out position, out rotation, out field);
            else Fixed(shown == PlayView.DriverStation, out position, out rotation, out field);

            shake = Mathf.MoveTowards(shake, 0f, Time.deltaTime * 2.2f);
            seed += Time.deltaTime * 24f;
            float power = shake * shake * 1.6f;
            rotation *= Quaternion.Euler((Mathf.PerlinNoise(seed, 0.3f) - 0.5f) * power, (Mathf.PerlinNoise(0.7f, seed) - 0.5f) * power, 0f);
            transform.SetPositionAndRotation(position, rotation);
            lens.fieldOfView = cut ? field : Mathf.Lerp(lens.fieldOfView, field, 1f - Mathf.Exp(-5f * Time.deltaTime));
            cut = false;
            foreach (CutawayWall wall in walls) wall.SetHidden(wall.IsInFrontOf(position) && Target != null);
        }

        Vector3 Follow(Vector3 at, float time)
        {
            if (cut || Vector3.Distance(smoothed, at) > 3f) { smoothed = at; velocity = Vector3.zero; }
            else smoothed = Vector3.SmoothDamp(smoothed, at, ref velocity, time);
            return smoothed;
        }

        void Chase(out Vector3 position, out Quaternion rotation, out float field)
        {
            Vector3 robot = Follow(Target.transform.position, 0.10f);
            ViewCamera.FollowPose(robot, out position, out rotation);
            // With the hangar's beams in the way, look over them instead.
            float over = Mathf.SmoothStep(0f, 1f, 1f - FromHangar(position) / 0.9f) * Mathf.SmoothStep(0f, 1f, FromHangar(robot) / 0.7f);
            if (over > 0f)
            {
                Vector3 at = position + rotation * Vector3.forward * 4.5f;
                position.y += 1.5f * over;
                rotation = Quaternion.LookRotation(at - position);
            }
            float speed = Target.Climber.OffFloor ? 0f : Target.Body.linearVelocity.magnitude / Target.Spec.maxSpeed;
            field = ViewCamera.FollowFieldView + 5f * speed; // a hint of speed
        }

        /// <summary>Distance on the floor to the nearest hangar, 0 inside it.</summary>
        static float FromHangar(Vector3 p)
        {
            float side = p.x < 0f ? 1f : -1f; // red's is blue's turned 180 degrees
            float x = p.x * side + FieldSpec.HalfLength, z = FieldSpec.HalfWidth - p.z * side;
            float dx = Mathf.Max(x - FieldSpec.HangarDepth, 0f), dz = Mathf.Max(z - FieldSpec.HangarWidth, -z, 0f);
            return new Vector2(dx, dz).magnitude;
        }

        void Fixed(bool station, out Vector3 position, out Quaternion rotation, out float field)
        {
            Vector3 robot = Follow(Target.transform.position, 0.35f);
            float side = Target.Alliance == Alliance.Blue ? -1f : 1f;
            position = station ? new Vector3(side * 10.4f, 3.3f, 0f) : new Vector3(robot.x * 0.55f, 6.4f, -8.8f);
            Vector3 at = station ? Vector3.Lerp(new Vector3(side * 1.5f, 0.3f, 0f), robot, 0.35f) : Vector3.Lerp(new Vector3(0f, 0.4f, 0f), robot, 0.6f);
            look = cut ? at : Vector3.SmoothDamp(look, at, ref lookVelocity, 0.25f);
            rotation = Quaternion.LookRotation(look - position);
            field = station ? 62f : 50f;
        }

        void Crane(out Vector3 position, out Quaternion rotation, out float field)
        {
            float t = Time.unscaledTime * 0.055f;
            position = new Vector3(Mathf.Sin(t) * 12.2f, 4.6f + 1.5f * Mathf.Sin(t * 1.7f), -Mathf.Cos(t) * 9.2f);
            rotation = Quaternion.LookRotation(new Vector3(0f, 1.1f, 0f) - position);
            field = 52f;
        }
    }
}

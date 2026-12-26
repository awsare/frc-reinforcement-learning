using UnityEngine;

namespace FrcRl.Show
{
    /// <summary>
    /// The game's camera. Chase sits behind a robot and looks past it at the middle of the field, far enough
    /// back to show the floor behind the robot too. There is also a driver station view, a broadcast view,
    /// and slow crane shots for the menu and introductions. Steering while the robot hangs circles its hangar.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class PlayCamera : MonoBehaviour
    {
        const float FieldView = 60f, CircleSpeed = 130f, CircleRadius = 5.2f;

        [SerializeField] CutawayWall[] walls;
        [SerializeField] Showroom stage;

        Camera lens;
        Vector3 smoothed, velocity, look, lookVelocity;
        float shake, seed, retreat, retreatVelocity;
        float circle, circleVelocity, angle;
        bool cut = true, circling;
        PlayView shown;
        Robot last;

        /// <summary>The robot to follow, or null for a crane shot.</summary>
        public Robot Target { get; set; }

        /// <summary>-1 to 1: how fast to look around while the robot hangs.</summary>
        public float Orbit { get; set; }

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
            if (Target != last) { circling = false; circle = 0f; }
            last = Target;
            shown = PlayOptions.View;
            Vector3 position;
            Quaternion rotation;
            float field;
            if (Target == null && stage != null && stage.Open) stage.View(lens.aspect, out position, out rotation, out field);
            else if (Target == null) Crane(out position, out rotation, out field);
            else if (shown == PlayView.Chase) Chase(out position, out rotation, out field);
            else Fixed(shown == PlayView.DriverStation, out position, out rotation, out field);

            if (Target != null) Circle(ref position, ref rotation, ref field);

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
            Vector3 outward = new Vector3(robot.x, 0f, robot.z);
            outward = outward.sqrMagnitude > 0.01f ? outward.normalized : Vector3.back;
            // Driving toward the camera pulls it back, to show what is coming.
            float toward = Target.Climber.OffFloor ? 0f : Mathf.Clamp01(Vector3.Dot(Target.Body.linearVelocity, outward) / 2.5f);
            retreat = cut ? toward : Mathf.SmoothDamp(retreat, toward, ref retreatVelocity, 0.45f);
            float behind = Mathf.Max(0.9f, Mathf.Min(2f + 1.5f * retreat, RoomBehind(robot, outward) + 0.35f));
            float back = 3.5f + 0.72f * behind, up = 2.05f + 0.52f * behind;
            position = robot + outward * back;
            // With the hangar's beams in the way, look over them.
            up += 2f * Mathf.SmoothStep(0f, 1f, 1f - FromHangar(position) / 0.9f) * Mathf.SmoothStep(0f, 1f, FromHangar(robot) / 0.7f);
            position.y = robot.y + up;
            // Tilted so the farthest floor worth seeing is just above the bottom of the picture.
            float tilt = Mathf.Atan2(up, back - behind) - Mathf.Atan(0.80f * Mathf.Tan(FieldView * 0.5f * Mathf.Deg2Rad));
            rotation = Quaternion.LookRotation(-outward) * Quaternion.Euler(tilt * Mathf.Rad2Deg, 0f, 0f);
            float speed = Target.Climber.OffFloor ? 0f : Target.Body.linearVelocity.magnitude / Target.Spec.maxSpeed;
            field = FieldView + 4f * speed; // a hint of speed
        }

        /// <summary>
        /// Glides from the usual view to one that circles the hangar, once the player looks around while hanging. It stays
        /// where the player leaves it, until the robot is back on the floor.
        /// </summary>
        void Circle(ref Vector3 position, ref Quaternion rotation, ref float field)
        {
            if (!Target.Climber.OffFloor) circling = false;
            else if (Mathf.Abs(Orbit) > 0.02f)
            {
                if (!circling && circle < 0.05f) angle = 0f;
                circling = true;
                angle += Orbit * CircleSpeed * Time.deltaTime;
            }
            circle = Mathf.SmoothDamp(circle, circling ? 1f : 0f, ref circleVelocity, 0.25f);
            if (circle < 0.001f) return;
            float side = Target.Alliance == Alliance.Blue ? 1f : -1f;
            var middle = new Vector3(side * (FieldSpec.HangarDepth * 0.5f - FieldSpec.HalfLength), 0f, side * (FieldSpec.HalfWidth - FieldSpec.HangarWidth * 0.5f));
            Vector3 from = Quaternion.Euler(0f, angle, 0f) * new Vector3(smoothed.x, 0f, smoothed.z).normalized;
            Vector3 at = Vector3.Lerp(middle, smoothed, 0.6f);
            at.y = smoothed.y + 0.25f;
            Vector3 eye = middle + from * CircleRadius;
            eye.y = smoothed.y + 1.1f;
            position = Vector3.Lerp(position, eye, circle);
            rotation = Quaternion.Slerp(rotation, Quaternion.LookRotation(at - eye), circle);
            field = Mathf.Lerp(field, FieldView, circle);
        }

        /// <summary>Floor between a robot and the edge of the field, going away from the middle.</summary>
        static float RoomBehind(Vector3 robot, Vector3 outward)
        {
            float x = Mathf.Abs(outward.x) > 0.001f ? (FieldSpec.HalfLength - Mathf.Abs(robot.x)) / Mathf.Abs(outward.x) : 99f;
            float z = Mathf.Abs(outward.z) > 0.001f ? (FieldSpec.HalfWidth - Mathf.Abs(robot.z)) / Mathf.Abs(outward.z) : 99f;
            return Mathf.Max(0f, Mathf.Min(x, z));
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

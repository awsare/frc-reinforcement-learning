using UnityEngine;
using UnityEngine.InputSystem;

namespace FrcRl
{
    public enum ViewMode { Angled, Top, Follow }

    /// <summary>
    /// Press C to change view: angled, straight down, or following the driven robot. The follow view sits
    /// on the far side of the robot from the field's centre and always looks toward the centre.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class ViewCamera : MonoBehaviour
    {
        public static readonly Vector3 AngledPosition = new Vector3(0f, 10.5f, -10.5f);
        public static readonly Quaternion AngledRotation = Quaternion.Euler(47f, 0f, 0f);
        public static readonly Vector3 TopPosition = new Vector3(0f, 14f, 0f);
        public static readonly Quaternion TopRotation = Quaternion.Euler(90f, 0f, 0f);
        public const float FieldView = 47f;
        public const float FollowFieldView = 62f;

        const float FollowDistance = 3.2f, FollowHeight = 1.9f;

        [SerializeField] KeyboardDriver driver;
        [SerializeField] CutawayWall[] walls;
        [Tooltip("Seconds the follow view takes to catch up")]
        [SerializeField] float smoothing = 0.12f;

        Camera view;
        Robot followed;
        Vector3 smoothed, velocity;

        public ViewMode Mode { get; private set; }

        public void Configure(KeyboardDriver keyboard, CutawayWall[] cutaways)
        {
            driver = keyboard;
            walls = cutaways;
        }

        void Awake() => view = GetComponent<Camera>();

        void Update()
        {
            if (Keyboard.current == null || !Keyboard.current.cKey.wasPressedThisFrame) return;
            Show((ViewMode)(((int)Mode + 1) % 3));
        }

        public void Show(ViewMode mode)
        {
            Mode = mode;
            followed = null;
            view.fieldOfView = mode == ViewMode.Follow ? FollowFieldView : FieldView;
            if (mode == ViewMode.Angled) transform.SetPositionAndRotation(AngledPosition, AngledRotation);
            if (mode == ViewMode.Top) transform.SetPositionAndRotation(TopPosition, TopRotation);
            if (mode == ViewMode.Follow) LateUpdate();
            else foreach (CutawayWall wall in walls) wall.SetHidden(false);
        }

        void LateUpdate()
        {
            if (Mode != ViewMode.Follow || driver == null || driver.Robot == null) return;
            Vector3 robot = driver.Robot.transform.position;
            bool cut = followed != driver.Robot || Vector3.Distance(smoothed, robot) > 3f; // new robot, or the field was reset
            followed = driver.Robot;
            if (cut) velocity = Vector3.zero;
            smoothed = cut ? robot : Vector3.SmoothDamp(smoothed, robot, ref velocity, smoothing);
            FollowPose(smoothed, out Vector3 position, out Quaternion rotation);
            transform.SetPositionAndRotation(position, rotation);
            foreach (CutawayWall wall in walls) wall.SetHidden(wall.Covers(position, smoothed));
        }

        /// <summary>Camera placement behind a robot, looking past it at the centre of the field.</summary>
        public static void FollowPose(Vector3 robot, out Vector3 position, out Quaternion rotation)
        {
            Vector3 outward = new Vector3(robot.x, 0f, robot.z);
            outward = outward.sqrMagnitude > 0.01f ? outward.normalized : Vector3.back;
            position = robot + outward * FollowDistance + Vector3.up * FollowHeight;

            // Outside the field, rise a little to see over the guardrail.
            float beyond = Mathf.Max(0f, Mathf.Abs(position.x) - FieldSpec.HalfLength, Mathf.Abs(position.z) - FieldSpec.HalfWidth);
            position.y += 0.15f * beyond;
            rotation = Quaternion.LookRotation(new Vector3(0f, 0.4f, 0f) - position);
        }
    }
}

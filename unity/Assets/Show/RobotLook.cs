using UnityEngine;

namespace FrcRl.Show
{
    /// <summary>
    /// Everything about a robot that moves only for show: steering and rolling wheels, spinning rollers,
    /// a chassis that leans when it speeds up, and status lights. It reads the robot and never changes it.
    /// </summary>
    public class RobotLook : MonoBehaviour
    {
        [SerializeField] Robot robot;
        [Tooltip("Holds all visuals that lean with the chassis")]
        [SerializeField] Transform chassis;
        [Tooltip("Turn left and right. Each has the rolling wheel as its first child")]
        [SerializeField] Transform[] modules;
        [Tooltip("Spin about their own X axis while the intake runs")]
        [SerializeField] Transform[] intakeRollers;
        [Tooltip("Spin about their own X axis while balls move through the robot")]
        [SerializeField] Transform[] belts;
        [SerializeField] Transform flywheel;
        [Tooltip("The arm the robot moves, and the visible copy that swings smoothly to match")]
        [SerializeField] Transform intakePivot, intakeLook;
        [SerializeField] Renderer[] lights;
        [SerializeField] Renderer[] numbers;

        const float WheelRadius = 0.05f, ReadyAngle = 4f;
        static readonly int Emissive = Shader.PropertyToID("_EmissiveColor");
        static readonly Color BlueLight = new Color(0.02f, 0.14f, 1f), RedLight = new Color(1f, 0.02f, 0.03f), ReadyLight = new Color(0.03f, 1f, 0.12f), HangLight = new Color(1f, 0.32f, 0.02f);

        readonly float[] steer = new float[4], roll = new float[4];
        Vector3 lastVelocity, lean, leanSpeed;
        float flySpeed, beltTime, kick;
        MaterialPropertyBlock block;
        Color shown;

        /// <summary>Flywheel speed from 0 to 1, for the sound.</summary>
        public float Flywheel => flySpeed;
        /// <summary>True when a shot right now would be on target.</summary>
        public bool OnTarget { get; private set; }

        public void Configure(Robot owner, Transform body, Transform[] swerve, Transform[] rollers, Transform[] conveyor, Transform fly, Transform pivot, Transform pivotLook, Renderer[] leds, Renderer[] plates)
        {
            robot = owner; chassis = body; modules = swerve; intakeRollers = rollers; belts = conveyor; flywheel = fly;
            intakePivot = pivot; intakeLook = pivotLook; lights = leds; numbers = plates;
        }

        [SerializeField] string nickname = "Robot";
        /// <summary>What the announcer and the displays call this robot.</summary>
        public string Nickname => nickname;

        [SerializeField] string number = "";
        /// <summary>The team number on the bumpers.</summary>
        public string Number => number;

        public void SetName(string name, string team)
        {
            nickname = name;
            number = team;
        }

        public void SetNumber(Material number)
        {
            foreach (Renderer r in numbers) r.sharedMaterial = number;
        }

        void OnEnable()
        {
            block ??= new MaterialPropertyBlock();
            robot.PickedUp += MoveBalls;
            robot.Shot += Fire;
            robot.Ejected += MoveBalls;
        }

        void OnDisable()
        {
            robot.PickedUp -= MoveBalls;
            robot.Shot -= Fire;
            robot.Ejected -= MoveBalls;
        }

        void MoveBalls(Robot _, Cargo __) => beltTime = 0.45f;

        void Fire(Robot _, Cargo __)
        {
            beltTime = 0.45f;
            flySpeed *= 0.72f; // each ball takes some speed out of the wheel
            kick = 1f;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || robot.Field == null) return;
            Rigidbody body = robot.Body;
            bool hanging = robot.Climber.OffFloor;
            Vector3 velocity = hanging ? Vector3.zero : body.linearVelocity;
            Quaternion toLocal = Quaternion.Inverse(transform.rotation);
            DriveWheels(toLocal * velocity, hanging ? 0f : body.angularVelocity.y, dt);
            Lean(toLocal, velocity, dt);

            bool intake = robot.Command.intake && !hanging && robot.Field.Match.RobotsEnabled;
            intakeLook.localRotation = Quaternion.Slerp(intakeLook.localRotation, intakePivot.localRotation, 1f - Mathf.Exp(-14f * dt));
            if (intake) foreach (Transform r in intakeRollers) r.Rotate(1500f * dt, 0f, 0f, Space.Self);
            beltTime -= dt;
            if (beltTime > 0f || (intake && robot.Held.Count < robot.Spec.capacity))
                foreach (Transform b in belts) b.Rotate(900f * dt, 0f, 0f, Space.Self);
            flySpeed = Mathf.MoveTowards(flySpeed, robot.Held.Count > 0 && !hanging ? 1f : 0f, dt * (robot.Held.Count > 0 ? 1.6f : 0.35f));
            flywheel.Rotate(flySpeed * 2600f * dt, 0f, 0f, Space.Self);
            ShowStatus(hanging);
        }

        void DriveWheels(Vector3 velocity, float spin, float dt)
        {
            for (int i = 0; i < modules.Length; i++)
            {
                Vector3 at = modules[i].localPosition;
                Vector3 v = velocity + Vector3.Cross(Vector3.up * spin, new Vector3(at.x, 0f, at.z));
                float speed = new Vector2(v.x, v.z).magnitude;
                if (speed > 0.06f)
                {
                    // Turn whichever way is shorter, rolling backwards if that saves half a turn.
                    float error = Mathf.DeltaAngle(steer[i], Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg);
                    if (Mathf.Abs(error) > 90f) error -= Mathf.Sign(error) * 180f;
                    steer[i] += Mathf.Clamp(error, -1100f * dt, 1100f * dt);
                }
                float along = Vector3.Dot(v, Quaternion.Euler(0f, steer[i], 0f) * Vector3.forward);
                roll[i] = Mathf.Repeat(roll[i] + along / WheelRadius * Mathf.Rad2Deg * dt, 360f);
                modules[i].localRotation = Quaternion.Euler(0f, steer[i], 0f);
                modules[i].GetChild(0).localRotation = Quaternion.Euler(roll[i], 0f, 0f);
            }
        }

        void Lean(Quaternion toLocal, Vector3 velocity, float dt)
        {
            Vector3 push = toLocal * (velocity - lastVelocity) / dt;
            lastVelocity = velocity;
            if (push.magnitude > 60f) push = Vector3.zero; // moved by a reset
            kick = Mathf.MoveTowards(kick, 0f, dt * 6f);
            Vector3 goal = new Vector3(Mathf.Clamp(-push.z * 0.16f, -1.7f, 1.7f) - kick * 0.8f, 0f, Mathf.Clamp(push.x * 0.16f, -1.7f, 1.7f));
            lean = Vector3.SmoothDamp(lean, goal, ref leanSpeed, 0.09f, Mathf.Infinity, dt);
            chassis.localRotation = Quaternion.Euler(lean);
        }

        void ShowStatus(bool hanging)
        {
            Vector3 aim = robot.AimDirection(Goal.Upper), facing = transform.forward;
            OnTarget = robot.Held.Count > 0 && !hanging && Vector3.Angle(new Vector3(facing.x, 0f, facing.z), aim) < ReadyAngle;
            Color goal = robot.Alliance == Alliance.Blue ? BlueLight * 2300f : RedLight * 1500f;
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 9f);
            if (hanging) goal = Color.Lerp(goal, HangLight * 1500f, pulse);
            else if (OnTarget) goal = ReadyLight * 1100f;
            else if (robot.Held.Count == robot.Spec.capacity) goal *= 0.35f + 1.1f * pulse;
            else goal *= 0.8f;
            shown = Color.Lerp(shown, goal, 1f - Mathf.Exp(-16f * Time.deltaTime));
            block.SetVector(Emissive, shown); // SetColor would treat the brightness as a screen color
            foreach (Renderer r in lights) r.SetPropertyBlock(block);
        }
    }
}

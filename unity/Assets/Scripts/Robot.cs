using System.Collections.Generic;
using UnityEngine;

namespace FrcRl
{
    public enum ShooterAction { Hold, ShootUpper, ShootLower, Eject }

    /// <summary>Everything a driver, scripted bot or trained policy can ask a robot to do.</summary>
    public struct RobotCommand
    {
        public Vector2 velocity;   // field-relative (x, z), m/s
        public float yawRate;      // rad/s, positive is clockwise seen from above
        public bool intake;
        public ShooterAction shooter;
    }

    /// <summary>
    /// A swerve robot: one rigidbody held upright, driven by grip-limited force at four wheels.
    /// The origin is on the floor under the robot's centre and +Z is the front (intake and shooter).
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class Robot : MonoBehaviour
    {
        [SerializeField] Alliance alliance;
        [SerializeField] RobotSpec spec;
        [Tooltip("Where held balls sit, next to be shot first")]
        [SerializeField] Transform[] slots;
        [SerializeField] Transform intakeArm;

        const float IntakeMaxBallHeight = 0.35f;
        const float RegrabDelay = 0.6f;

        readonly List<Cargo> held = new List<Cargo>();
        Rigidbody body;
        Field field;
        Vector3 startPosition;
        Quaternion startRotation;
        float nextIntake, nextShot;

        // Outside push on the robot, estimated from how it moved compared with what the wheels asked for.
        Vector3 lastVelocity, lastForce, push;
        float lastSpin, lastTorque, twist;

        public Alliance Alliance => alliance;
        public RobotSpec Spec => spec;
        public Rigidbody Body => body;
        public IReadOnlyList<Cargo> Held => held;
        public bool ShooterReady => Time.fixedTime >= nextShot;
        public RobotCommand Command { get; set; }

        public void Configure(Alliance side, RobotSpec robotSpec, Transform[] storage, Transform arm)
        {
            alliance = side;
            spec = robotSpec;
            slots = storage;
            intakeArm = arm;
        }

        void Awake()
        {
            body = GetComponent<Rigidbody>();
            body.mass = spec.mass;
            body.centerOfMass = new Vector3(0f, 0.2f, 0f);
            float side = 2f * spec.HalfWidthWithBumpers;
            float yawInertia = spec.mass * side * side / 6f;
            body.inertiaTensor = new Vector3(yawInertia, yawInertia, yawInertia);
            body.inertiaTensorRotation = Quaternion.identity;
            body.maxAngularVelocity = 20f;
            body.maxDepenetrationVelocity = 2f;
        }

        public void JoinField(Field owner)
        {
            field = owner;
            startPosition = owner.transform.InverseTransformPoint(transform.position);
            startRotation = transform.localRotation;
        }

        public void ResetRobot()
        {
            held.Clear();
            Command = default;
            nextIntake = nextShot = 0f;
            Teleport(field.transform.TransformPoint(startPosition), startRotation);
        }

        public void Teleport(Vector3 position, Quaternion rotation)
        {
            transform.SetPositionAndRotation(position, rotation);
            body.position = position;
            body.rotation = rotation;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            lastVelocity = lastForce = push = Vector3.zero;
            lastSpin = lastTorque = twist = 0f;
        }

        /// <summary>Called by the field once per physics step.</summary>
        public void Step(float dt)
        {
            Drive(dt);
            if (Command.intake) TryIntake();
            if (Command.shooter != ShooterAction.Hold) TryRelease(Command.shooter);
            if (intakeArm) intakeArm.localRotation = Quaternion.Euler(Command.intake ? 0f : -75f, 0f, 0f);
        }

        // ---- Drive ----

        void Drive(float dt)
        {
            Vector2 wanted = Vector2.ClampMagnitude(Command.velocity, spec.maxSpeed);
            Vector3 targetVelocity = new Vector3(wanted.x, 0f, wanted.y);
            Vector3 targetSpin = Vector3.up * Mathf.Clamp(Command.yawRate, -spec.maxYawRate, spec.maxYawRate);
            Vector3 velocity = body.linearVelocity;
            velocity.y = 0f;
            Vector3 spin = Vector3.up * body.angularVelocity.y;

            float wheelGrip = spec.grip * spec.mass * -Physics.gravity.y * 0.25f;
            float stopGain = spec.mass * 0.25f * 0.75f / dt; // below 1/dt so turning cannot overshoot

            // Lean against whatever is pushing, so a robot with grip to spare holds its position.
            push = Vector3.Lerp(push, body.mass * (velocity - lastVelocity) / dt - lastForce, 0.5f);
            twist = Mathf.Lerp(twist, body.inertiaTensor.y * (spin.y - lastSpin) / dt - lastTorque, 0.5f);
            Vector3 twistPerWheel = Vector3.up * twist / (8f * spec.wheelOffset * spec.wheelOffset);

            Vector3 force = Vector3.zero, torque = Vector3.zero;
            for (int i = 0; i < 4; i++)
            {
                Vector3 offset = body.rotation * new Vector3(
                    (i & 1) == 0 ? spec.wheelOffset : -spec.wheelOffset, 0f,
                    (i & 2) == 0 ? spec.wheelOffset : -spec.wheelOffset);
                Vector3 wheelVelocity = velocity + Vector3.Cross(spin, offset);
                Vector3 wheelTarget = targetVelocity + Vector3.Cross(targetSpin, offset);
                Vector3 request = (wheelTarget - wheelVelocity) * stopGain - push * 0.25f - Vector3.Cross(twistPerWheel, offset);
                Vector3 f = LimitWheelForce(request, wheelVelocity, wheelGrip);
                force += f;
                torque += Vector3.Cross(offset, f);
            }
            body.AddForce(force);
            body.AddTorque(torque);
            lastVelocity = velocity;
            lastSpin = spin.y;
            lastForce = force;
            lastTorque = torque.y;
        }

        Vector3 LimitWheelForce(Vector3 f, Vector3 wheelVelocity, float gripLimit)
        {
            // Grip first. Doing the motor limit first would leave mostly sideways force at low speed.
            f = Vector3.ClampMagnitude(f, gripLimit);

            // Motors are current-limited and lose force as they speed up. Braking is limited by grip only.
            float speed = wheelVelocity.magnitude;
            if (speed < 0.01f) return f;
            Vector3 heading = wheelVelocity / speed;
            float drive = Vector3.Dot(f, heading);
            float available = gripLimit * Mathf.Clamp(spec.stallForceRatio * (1f - speed / spec.freeSpeed), 0f, spec.pushGripShare);
            return drive > available ? f + heading * (available - drive) : f;
        }

        // ---- Intake ----

        void TryIntake()
        {
            if (held.Count >= spec.capacity || Time.fixedTime < nextIntake) return;
            Quaternion toLocal = Quaternion.Inverse(body.rotation);
            float front = spec.HalfWidthWithBumpers;
            foreach (Cargo c in field.Cargo)
            {
                if (c.State != CargoState.Free) continue;
                if (c.ReleasedBy == this && Time.fixedTime - c.ReleasedAt < RegrabDelay) continue;
                Vector3 p = toLocal * (c.Body.position - body.position);
                if (p.y > IntakeMaxBallHeight || Mathf.Abs(p.x) > spec.intakeWidth * 0.5f) continue;
                if (p.z < front - 0.05f || p.z > front + spec.intakeReach) continue;
                Load(c);
                nextIntake = Time.fixedTime + spec.intakeInterval;
                return;
            }
        }

        /// <summary>Puts a ball straight into storage, for example as a preload.</summary>
        public bool Load(Cargo ball)
        {
            if (held.Count >= spec.capacity) return false;
            ball.Store(slots[held.Count]);
            held.Add(ball);
            return true;
        }

        // ---- Shooter ----

        void TryRelease(ShooterAction action)
        {
            if (held.Count == 0 || !ShooterReady) return;
            Vector3 position, velocity;
            if (action == ShooterAction.Eject)
            {
                position = body.position + body.rotation * new Vector3(0f, 0.16f, spec.HalfWidthWithBumpers + FieldSpec.CargoRadius + 0.02f);
                if (Physics.CheckSphere(position, FieldSpec.CargoRadius * 0.9f)) return; // no room in front
                velocity = body.linearVelocity + body.rotation * Vector3.forward * spec.ejectSpeed;
            }
            else
            {
                position = body.position + Vector3.up * spec.muzzleHeight;
                velocity = LaunchVelocity(position, action == ShooterAction.ShootUpper ? Goal.Upper : Goal.Lower);
            }

            Cargo ball = held[0];
            held.RemoveAt(0);
            for (int i = 0; i < held.Count; i++) held[i].Store(slots[i]);
            ball.Release(position, velocity, this);
            nextShot = Time.fixedTime + spec.shotInterval;
        }

        /// <summary>
        /// Picks the launch speed and hood angle that would drop the ball into the goal if the robot is
        /// aimed at it. It allows for driving toward or away from the hub, but not sideways: the
        /// driver or policy has to lead the shot by turning.
        /// </summary>
        Vector3 LaunchVelocity(Vector3 muzzle, Goal goal)
        {
            Vector3 toHub = field.Hub.transform.position - muzzle;
            float distance = new Vector2(toHub.x, toHub.z).magnitude;
            float rim = goal == Goal.Upper ? FieldSpec.UpperRimHeight : FieldSpec.LowerRimHeight;
            float rise = goal == Goal.Upper ? 0.35f + 0.12f * distance : 0.25f + 0.03f * distance;
            float start = muzzle.y - field.transform.position.y;
            float apex = Mathf.Max(rim, start) + rise;
            float g = -Physics.gravity.y;
            float up = Mathf.Sqrt(2f * g * (apex - start));
            float time = up / g + Mathf.Sqrt(2f * (apex - rim) / g);

            Vector3 forward = body.rotation * Vector3.forward;
            Vector3 robotVelocity = body.linearVelocity;
            float outward = distance / time - Vector3.Dot(robotVelocity, forward);
            Vector3 shot = Vector3.ClampMagnitude(forward * outward + Vector3.up * up, spec.maxLaunchSpeed);

            float robotSpeed = robotVelocity.magnitude;
            float yaw = field.Gaussian() * (spec.yawError + spec.yawErrorPerSpeed * robotSpeed);
            float scale = 1f + field.Gaussian() * (spec.speedError + spec.speedErrorPerSpeed * robotSpeed);
            return robotVelocity + Quaternion.AngleAxis(yaw, Vector3.up) * shot * scale;
        }
    }
}

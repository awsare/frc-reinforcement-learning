using System;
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
        public ClimbCommand climb; // endgame only, in the robot's own hangar
        public bool press;         // answers a skill check while climbing
    }

    /// <summary>
    /// A swerve robot: one rigidbody held upright, driven by grip-limited force at four wheels.
    /// The origin is on the floor under the robot's centre and +Z is the front (intake and shooter).
    /// </summary>
    [RequireComponent(typeof(Rigidbody), typeof(Climber))]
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
        readonly List<Robot> touching = new List<Robot>();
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
        public Climber Climber { get; private set; }
        public Field Field => field;
        /// <summary>The script that can drive this robot, if it has one.</summary>
        public ScriptedDriver Driver { get; private set; }
        /// <summary>True while a trained policy, not the script, plays this robot when nobody is driving it.</summary>
        public bool PlayedByPolicy { get; set; }
        /// <summary>True for a robot whose job is defense. Its partners then get first pick of the loose cargo.</summary>
        public bool Defends { get; set; }
        /// <summary>Raised when the intake takes in a ball.</summary>
        public event Action<Robot, Cargo> PickedUp;
        /// <summary>Raised when the robot shoots, but not when it ejects.</summary>
        public event Action<Robot, Cargo> Shot;
        /// <summary>Raised when the robot drops a ball back onto the floor.</summary>
        public event Action<Robot, Cargo> Ejected;
        /// <summary>Points this robot has scored with cargo for its alliance.</summary>
        public int CargoPoints { get; set; }
        /// <summary>Points its fouls have given the opponents. They do not count against it on the leaderboard.</summary>
        public int FoulsGiven { get; set; }
        /// <summary>Position in the field's robot list.</summary>
        public int Index { get; private set; }

        // Contacts from the latest physics step, for the referee.
        public List<Robot> Touching => touching;
        /// <summary>Points away from any wall or field element the robot is against. Zero if none.</summary>
        public Vector3 FieldContactNormal { get; private set; }
        public bool OnOwnLaunchPad { get; private set; }
        /// <summary>Velocity the robot is trying to drive at, including while lining up to climb.</summary>
        public Vector3 DriveRequest { get; private set; }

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

        public void JoinField(Field owner, int index)
        {
            field = owner;
            Index = index;
            Climber = GetComponent<Climber>();
            Climber.JoinField(this, owner);
            Driver = GetComponent<ScriptedDriver>();
            startPosition = owner.transform.InverseTransformPoint(transform.position);
            startRotation = transform.localRotation;
        }

        public void ResetRobot()
        {
            Climber.ResetClimber();
            held.Clear();
            CargoPoints = FoulsGiven = 0;
            Command = default;
            ForgetContacts();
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

        // ---- Copies ----

        /// <summary>For a copy of a match: puts the robot exactly where it is in the real one.</summary>
        public void Place(Vector3 position, Quaternion rotation, Vector3 velocity, float spin)
        {
            transform.SetPositionAndRotation(position, rotation);
            body.position = position;
            body.rotation = rotation;
            if (body.isKinematic) return;
            body.linearVelocity = velocity;
            body.angularVelocity = Vector3.up * spin;
        }

        /// <summary>What the drive code has worked out about being pushed. Set it after the speed.</summary>
        public (Vector3 push, float twist) Leaning
        {
            get
            {
                Vector3 velocity = body.linearVelocity;
                velocity.y = 0f;
                float dt = Time.fixedDeltaTime;
                return (Vector3.Lerp(push, body.mass * (velocity - lastVelocity) / dt - lastForce, 0.5f),
                    Mathf.Lerp(twist, body.inertiaTensor.y * (body.angularVelocity.y - lastSpin) / dt - lastTorque, 0.5f));
            }
            set
            {
                // Set up so that the next step works out exactly these numbers.
                Vector3 velocity = body.linearVelocity;
                velocity.y = 0f;
                (lastVelocity, lastForce, push) = (velocity, -value.push, value.push);
                (lastSpin, lastTorque, twist) = (body.angularVelocity.y, -value.twist, value.twist);
            }
        }

        /// <summary>For a copy of a match: gives the robot the balls it holds in the real one.</summary>
        public void SetHeld(Cargo first, Cargo second)
        {
            if (held.Count == (first ? 1 : 0) + (second ? 1 : 0) && (!first || held[0] == first) && (!second || held[1] == second)) return;
            held.Clear();
            if (first) Load(first);
            if (second) Load(second);
        }

        public enum Moment { PickedUp, Shot, Ejected }

        /// <summary>For a copy of a match: tells the lights, sounds and announcer about something the robot did in the real one.</summary>
        public void Repeat(Moment moment, Cargo ball) =>
            (moment == Moment.PickedUp ? PickedUp : moment == Moment.Shot ? Shot : Ejected)?.Invoke(this, ball);

        /// <summary>For when robots are removed and the list closes up.</summary>
        public void SetIndex(int index) => Index = index;

        /// <summary>Called by the field once per physics step.</summary>
        public void Step(float dt)
        {
            ForgetContacts();
            RobotCommand command = field.Match.RobotsEnabled ? Command : default;
            bool offFloor = Climber.Step(ref command, dt);
            Vector2 drive = offFloor ? Vector2.zero : Vector2.ClampMagnitude(command.velocity, spec.maxSpeed);
            DriveRequest = new Vector3(drive.x, 0f, drive.y);
            if (intakeArm) intakeArm.localRotation = Quaternion.Euler(command.intake && !offFloor ? 0f : -75f, 0f, 0f);
            if (offFloor) return;

            Drive(command.yawRate, dt);
            if (field.IsCopy) return; // the real match says who has which ball
            if (command.intake) TryIntake();
            if (command.shooter != ShooterAction.Hold) TryRelease(command.shooter);
        }

        /// <summary>True if a point is inside the robot's outline or within a distance of it, seen from above.</summary>
        public bool IsWithin(Vector3 point, float distance)
        {
            Vector3 p = Quaternion.Inverse(body.rotation) * (point - body.position);
            if (p.y > 1f + distance || p.y < -distance) return false;
            float half = spec.HalfWidthWithBumpers;
            float dx = Mathf.Max(0f, Mathf.Abs(p.x) - half), dz = Mathf.Max(0f, Mathf.Abs(p.z) - half);
            return dx * dx + dz * dz < distance * distance;
        }

        // ---- Contacts ----

        void OnCollisionEnter(Collision collision) => NoteContact(collision);

        void OnCollisionStay(Collision collision) => NoteContact(collision);

        void NoteContact(Collision collision)
        {
            if (collision.rigidbody != null)
            {
                if (collision.rigidbody.TryGetComponent(out Robot other) && !touching.Contains(other)) touching.Add(other);
                return;
            }
            if (collision.contactCount == 0) return;
            Vector3 normal = collision.GetContact(0).normal;
            FieldContactNormal += new Vector3(normal.x, 0f, normal.z);
            if (collision.collider.TryGetComponent(out LaunchPad pad) && pad.alliance == alliance) OnOwnLaunchPad = true;
        }

        void ForgetContacts()
        {
            touching.Clear();
            FieldContactNormal = Vector3.zero;
            OnOwnLaunchPad = false;
        }

        // ---- Drive ----

        void Drive(float yawRate, float dt)
        {
            Vector3 targetVelocity = DriveRequest;
            Vector3 targetSpin = Vector3.up * Mathf.Clamp(yawRate, -spec.maxYawRate, spec.maxYawRate);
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
                if (c.State != CargoState.Free || !c.MayTake(alliance)) continue;
                if (c.ReleasedBy == this && Time.fixedTime - c.ReleasedAt < RegrabDelay) continue;
                Vector3 p = toLocal * (c.Body.position - body.position);
                if (p.y > IntakeMaxBallHeight || Mathf.Abs(p.x) > spec.intakeWidth * 0.5f) continue;
                if (p.z < front - spec.intakeDepth || p.z > front + spec.intakeReach) continue;
                Load(c);
                nextIntake = Time.fixedTime + spec.intakeInterval;
                PickedUp?.Invoke(this, c);
                return;
            }
        }

        /// <summary>Puts a ball straight into storage, for example as a preload.</summary>
        public bool Load(Cargo ball)
        {
            if (held.Count >= spec.capacity) return false;
            if (ball.IsAnyones) ball.SetAlliance(alliance);
            ball.Store(slots[held.Count]);
            held.Add(ball);
            return true;
        }

        /// <summary>Takes a ball that was handed to the robot, as if it had picked it up.</summary>
        public void Receive(Cargo ball)
        {
            if (!Load(ball)) return;
            nextIntake = Time.fixedTime + spec.intakeInterval;
            PickedUp?.Invoke(this, ball);
        }

        // ---- Shooter ----

        void TryRelease(ShooterAction action)
        {
            if (held.Count == 0 || !ShooterReady) return;
            float radius = held[0].Radius;
            Vector3 position, velocity;
            if (action == ShooterAction.Eject)
            {
                position = body.position + body.rotation * new Vector3(0f, held[0] is Note ? radius : 0.16f, spec.HalfWidthWithBumpers + radius + 0.02f);
                if (Physics.CheckSphere(position, radius * 0.9f)) return; // no room in front
                velocity = body.linearVelocity + body.rotation * Vector3.forward * spec.ejectSpeed;
            }
            else
            {
                Goal goal = action == ShooterAction.ShootUpper ? Goal.Upper : Goal.Lower;
                position = Muzzle(goal);
                velocity = LaunchVelocity(position, goal);
            }

            Cargo ball = held[0];
            held.RemoveAt(0);
            for (int i = 0; i < held.Count; i++) held[i].Store(slots[i]);
            ball.Release(position, velocity, this);
            nextShot = Time.fixedTime + spec.shotInterval;
            (action == ShooterAction.Eject ? Ejected : Shot)?.Invoke(this, ball);
        }

        /// <summary>Where a shot leaves the robot.</summary>
        Vector3 Muzzle(Goal goal)
        {
            if (goal == Goal.Lower && field.Game == Game.Crescendo) return body.position + Vector3.up * spec.tossHeight + body.rotation * Vector3.forward * spec.muzzleForward;
            return body.position + Vector3.up * spec.muzzleHeight + body.rotation * Vector3.forward * spec.muzzleForward;
        }

        /// <summary>
        /// Picks the launch speed and hood angle that would drop the ball into the goal if the robot is
        /// aimed at it. It allows for driving toward or away from the hub, but not sideways: the
        /// driver or policy has to lead the shot by turning.
        /// </summary>
        Vector3 LaunchVelocity(Vector3 muzzle, Goal goal)
        {
            float time = FlightTime(muzzle, goal, out float distance, out float up);
            Vector3 forward = body.rotation * Vector3.forward;
            Vector3 robotVelocity = body.linearVelocity;
            float outward = distance / time - Vector3.Dot(robotVelocity, forward);
            Vector3 shot = Vector3.ClampMagnitude(forward * outward + Vector3.up * up, spec.maxLaunchSpeed);

            float robotSpeed = robotVelocity.magnitude;
            float yaw = field.Gaussian() * (spec.yawError + spec.yawErrorPerSpeed * robotSpeed);
            float scale = 1f + field.Gaussian() * (spec.speedError + spec.speedErrorPerSpeed * robotSpeed);
            if (spec.pitchError > 0f) shot = Quaternion.AngleAxis(field.Gaussian() * spec.pitchError, body.rotation * Vector3.right) * shot;
            return robotVelocity + Quaternion.AngleAxis(yaw, Vector3.up) * shot * scale;
        }

        /// <summary>Seconds in the air for a shot at a goal, with the horizontal distance and upward launch speed.</summary>
        float FlightTime(Vector3 muzzle, Goal goal, out float distance, out float up) =>
            field.Goals.Flight(muzzle, goal, alliance, spec, out distance, out up);

        /// <summary>How far from the middle of a goal a shot would come down right now, in metres, if it left the shooter perfectly.</summary>
        public float ExpectedMiss(Goal goal)
        {
            Vector3 muzzle = Muzzle(goal), velocity = body.linearVelocity, forward = body.rotation * Vector3.forward;
            float time = FlightTime(muzzle, goal, out float distance, out _);
            velocity += forward * (distance / time - Vector3.Dot(velocity, forward));
            Vector3 miss = muzzle + velocity * time - field.Goals.Target(goal, alliance);
            return new Vector2(miss.x, miss.z).magnitude;
        }

        /// <summary>Which way to face to hit a goal from here, leading the shot if the robot is moving.</summary>
        public Vector3 AimDirection(Goal goal)
        {
            Vector3 toGoal = field.Goals.AimPoint(goal, alliance) - body.position;
            toGoal.y = 0f;
            float time = FlightTime(Muzzle(goal), goal, out _, out _);
            Vector3 shot = toGoal / time - body.linearVelocity;
            shot.y = 0f;
            return shot;
        }
    }
}

using UnityEngine;

namespace FrcRl
{
    public enum ClimbCommand { None, Low, Up }
    public enum ClimbState { Idle, Aligning, Climbing, Hanging }

    /// <summary>
    /// Automated hang. During the endgame, a robot in its own hangar that asks to climb lines itself up
    /// and goes to a rung. "Low" is quick. "Up" goes to the mid rung and, for as long as it is held, on to
    /// high and traversal. Lining up can be called off, but once off the floor the robot is there to stay.
    /// In Crescendo it is the same with the chains of the stage, but there is only one height to go to.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class Climber : MonoBehaviour
    {
        /// <summary>Height of the hooks above the robot's underside while it hangs in the hangar.</summary>
        public const float HookHeight = 1.02f;

        Robot robot;
        Rigidbody body;
        Field field;
        ClimbSite site;
        RigidbodyConstraints floorConstraints;
        Vector3 fromPosition, toPosition;
        Quaternion fromRotation, toRotation;
        SkillCheck check;

        public ClimbState State { get; private set; }
        /// <summary>Highest rung fully reached.</summary>
        public Rung Rung { get; private set; }
        /// <summary>Rung being lined up with or climbed to.</summary>
        public Rung Goal { get; private set; }
        public int Lane { get; private set; }
        /// <summary>0 to 1 through the current climb.</summary>
        public float Progress { get; private set; }
        /// <summary>Set when an opponent broke hangar protection. Worth a traversal hang whatever happens next.</summary>
        public bool Awarded { get; private set; }
        /// <summary>True for a robot a person drives. Its climbs come with skill checks.</summary>
        public bool SkillChecks { get; set; }
        public SkillCheck Check => check;

        public bool OffFloor => State == ClimbState.Climbing || State == ClimbState.Hanging;
        public int Points => FieldSpec.Points(Awarded ? Rung.Traversal : Rung);
        /// <summary>Where this robot climbs.</summary>
        public ClimbSite Site => site;

        public void JoinField(Robot owner, Field on)
        {
            robot = owner;
            field = on;
            body = GetComponent<Rigidbody>();
            floorConstraints = body.constraints;
            site = on.SiteFor(robot.Alliance);
        }

        public void ResetClimber()
        {
            if (body.isKinematic)
            {
                body.isKinematic = false;
                body.constraints = floorConstraints;
            }
            State = ClimbState.Idle;
            Rung = Goal = Rung.None;
            Progress = 0f;
            Awarded = false;
            check = default;
        }

        /// <summary>Everything the climber remembers, for copying it to another computer. Positions are on the field.</summary>
        public struct Memory
        {
            public ClimbState state;
            public Rung rung, goal;
            public int lane;
            public float progress, fromYaw;
            public bool awarded, checks;
            public Vector3 from;
            public SkillCheck check;
        }

        public Memory Save() => new Memory
        {
            state = State, rung = Rung, goal = Goal, lane = Lane, progress = Progress, awarded = Awarded,
            from = field.transform.InverseTransformPoint(fromPosition), fromYaw = fromRotation.eulerAngles.y,
            checks = SkillChecks, check = check,
        };

        /// <summary>Takes over a saved state and its places in the hangar, which must have been cleared.</summary>
        public void Restore(Memory m)
        {
            State = m.state;
            (Rung, Goal, Lane, Progress, Awarded) = (m.rung, m.goal, m.lane, m.progress, m.awarded);
            (SkillChecks, check) = (m.checks, m.check);
            if (OffFloor != body.isKinematic)
            {
                body.isKinematic = OffFloor;
                body.constraints = OffFloor ? RigidbodyConstraints.None : floorConstraints;
            }
            if (Rung != Rung.None) site.Claim(Lane, Rung, robot);
            if (State != ClimbState.Aligning && State != ClimbState.Climbing) return;
            site.Claim(Lane, Goal, robot);
            if (State == ClimbState.Climbing) SetPath(field.transform.TransformPoint(m.from), Quaternion.Euler(0f, m.fromYaw, 0f));
        }

        public void Award() => Awarded = true;

        /// <summary>True if asking to climb would do something now. Meant for the driver display and for masking policy actions.</summary>
        public bool CanClimb(ClimbCommand command)
        {
            if (command == ClimbCommand.None || !field.Match.IsEndgame) return false;
            if (State == ClimbState.Climbing) return false;
            if (State == ClimbState.Hanging)
                return command == ClimbCommand.Up && Rung >= Rung.Mid && Rung < Rung.Traversal && site.IsFree(Lane, Rung + 1, robot);
            if (!site.Contains(FieldPosition, State == ClimbState.Aligning ? 0.5f : 0f)) return false;
            return PickLane(site.First(command)) >= 0;
        }

        /// <summary>Called by the robot each step. Takes over driving while lining up. Returns true once off the floor.</summary>
        public bool Step(ref RobotCommand command, float dt)
        {
            if (State == ClimbState.Climbing)
            {
                if (field.Match.RobotsEnabled) Climb(dt, command.press);
                return true;
            }
            if (State == ClimbState.Hanging)
            {
                if (CanClimb(command.climb)) StartClimb(Rung + 1);
                return true;
            }

            if (!CanClimb(command.climb))
            {
                StopAligning();
                return false;
            }
            Rung first = site.First(command.climb);
            if (State != ClimbState.Aligning || Goal != first)
            {
                StopAligning();
                Lane = PickLane(first);
                Goal = first;
                site.Claim(Lane, Goal, robot);
                State = ClimbState.Aligning;
            }
            if (site.Steer(FieldPosition, body.rotation.eulerAngles.y, body.linearVelocity.magnitude, Lane, Goal, ref command)) return false;
            body.isKinematic = true;
            body.constraints = RigidbodyConstraints.None;
            StartClimb(Goal);
            return true;
        }

        Vector3 FieldPosition => field.transform.InverseTransformPoint(body.position);

        void StopAligning()
        {
            if (State != ClimbState.Aligning) return;
            site.Release(Lane, Goal);
            Goal = Rung.None;
            State = ClimbState.Idle;
        }

        int PickLane(Rung rung)
        {
            Vector3 here = FieldPosition;
            float best = float.MaxValue;
            int pick = -1;
            for (int lane = 0; lane < site.Lanes; lane++)
            {
                float distance = site.ToLane(here, lane);
                if (distance >= best || !site.IsFree(lane, rung, robot)) continue;
                best = distance;
                pick = lane;
            }
            return pick;
        }

        void StartClimb(Rung next)
        {
            Goal = next;
            site.Claim(Lane, next, robot);
            SetPath(body.position, body.rotation);
            Progress = 0f;
            State = ClimbState.Climbing;
            if (SkillChecks) check.Begin(robot.Spec.ClimbTime(next), Luck());
        }

        /// <summary>
        /// A number from 0 to 1 that nobody can see coming. It is worked out from the clock, not drawn at random, so that
        /// every computer in an online match gets the same one.
        /// </summary>
        float Luck()
        {
            uint n = (uint)(Mathf.RoundToInt(field.Match.TimeLeft / Time.fixedDeltaTime) * 8 + robot.Index + 1) * 2654435761u;
            n ^= n >> 15;
            n *= 2246822519u;
            n ^= n >> 13;
            return n / 4294967296f;
        }

        /// <summary>From a place to hanging on the goal.</summary>
        void SetPath(Vector3 position, Quaternion rotation)
        {
            fromPosition = position;
            fromRotation = rotation;
            toPosition = field.transform.TransformPoint(site.Grip(Lane, Goal) - Vector3.up * site.HookHeight);
            toRotation = Quaternion.Euler(0f, site.Facing(Lane, fromRotation.eulerAngles.y), 0f);
        }

        void Climb(float dt, bool press)
        {
            float seconds = robot.Spec.ClimbTime(Goal);
            if (SkillChecks) dt = check.Step(dt, press, (1f - Progress) * seconds, Luck());
            Progress = Mathf.Clamp01(Progress + dt / seconds);

            // Reach for the rung, swing across to it, then pull up. Swinging first clears the rung being left.
            float across = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.7f, Progress));
            float up = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.6f, 1f, Progress));
            Vector3 p = Vector3.Lerp(fromPosition, toPosition, across);
            p.y = Mathf.Lerp(fromPosition.y, toPosition.y, up);
            body.MovePosition(p);
            body.MoveRotation(Quaternion.Slerp(fromRotation, toRotation, across));

            if (Progress < 1f) return;
            if (Rung != Rung.None) site.Release(Lane, Rung);
            Rung = Goal;
            State = ClimbState.Hanging;
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace FrcRl
{
    public enum BotRole { Scorer, Defender }

    /// <summary>
    /// A hand-written opponent and yardstick for trained policies. It decides as often as they will and
    /// uses the same commands. Scorers collect, shoot and hang as late as they can. Defenders get
    /// between an opponent and the hub and push, backing off before it counts as pinning.
    /// </summary>
    [DefaultExecutionOrder(-5)]
    [RequireComponent(typeof(Robot))]
    public class ScriptedDriver : MonoBehaviour
    {
        [SerializeField] BotRole role;

        const float DecisionTime = 0.1f;
        protected const float CruiseSpeed = 3.2f;    // average including turns, for time estimates
        const float RangeNear = 1.2f, RangeFar = 3.1f, RangeGoal = 2.5f;
        const float RangePlanted = 4.2f;             // once stopped to shoot, being shoved this far is still fine
        const float LineUpTime = 1.6f, HangMargin = 1.5f;
        const float PinCaution = 2f;                 // back off this long before a pin would be called
        const float ClearGap = 2.0f;                 // a little more than the 6 ft that ends a pin

        protected Robot robot;
        protected Field field;
        protected Climber climber;
        float wait;

        // Scoring
        protected Cargo target;
        float targetSince;
        readonly Dictionary<Cargo, float> ignoreCargo = new Dictionary<Cargo, float>();
        protected bool planted;
        float lastAim;
        protected bool hanging;
        ClimbCommand hangPlan;

        // Defending
        protected Robot mark;
        Robot pinned;
        Vector3 backOffTo;
        float backOffUntil;
        readonly Dictionary<Robot, float> ignoreRobot = new Dictionary<Robot, float>();

        // Noticing when it is stuck
        Vector3 progressFrom, sidestep;
        float progressSince, sidestepUntil;

        public BotRole Role { get => role; set => role = value; }
        public Cargo Target => target;
        /// <summary>What the robot is doing, for the display.</summary>
        public string Activity { get; protected set; } = "";

        protected float Now => Time.fixedTime;
        protected Vector3 Here => Local(robot);
        protected float TimeLeft => field.Match.TimeLeft;
        /// <summary>From just before the endgame, any contact in the opponents' hangar gives them 15 points.</summary>
        bool IsHangarProtected => TimeLeft < field.Match.EndgameLength + 3f;
        protected virtual NavGrid Map => IsHangarProtected ? field.MapAvoiding(Opponent) : field.Map;
        protected Vector3 Local(Robot r) => field.transform.InverseTransformPoint(r.Body.position);

        void Start() => Prepare();

        void Prepare()
        {
            if (field) return;
            robot = GetComponent<Robot>();
            climber = robot.Climber;
            field = robot.Field;
            field.WasReset += Forget;
            Forget();
        }

        void OnDestroy()
        {
            if (field) field.WasReset -= Forget;
        }

        protected virtual void Forget()
        {
            target = null;
            mark = pinned = null;
            planted = hanging = false;
            hangPlan = ClimbCommand.None;
            wait = backOffUntil = sidestepUntil = 0f;
            progressSince = Now;
            progressFrom = Here;
            ignoreCargo.Clear();
            ignoreRobot.Clear();
        }

        void FixedUpdate()
        {
            wait -= Time.fixedDeltaTime;
            if (wait > 0f) return;
            wait += DecisionTime;
            robot.Command = Decide();
        }

        /// <summary>
        /// For a robot that something else drives: the command that takes it to hang, from the moment it has to leave to
        /// make it. False before that, when it is too late, and for a robot that is climbing already.
        /// </summary>
        public bool HangInTime(out RobotCommand command)
        {
            Prepare();
            command = default;
            if (!field.Match.RobotsEnabled || (!hanging && (climber.State != ClimbState.Idle || !ShouldHang(0f, Here)))) return false;
            hanging = true;
            command = Decide();
            return true;
        }

        /// <summary>
        /// For a robot that something else drives: the command that keeps a loaded opponent within reach from scoring.
        /// False while there is none, and the robot is free to score. Shows a defense robot how it is done.
        /// </summary>
        public bool DefendWithin(float reach, out RobotCommand command)
        {
            Prepare();
            command = default;
            if (!field.Match.RobotsEnabled || climber.State != ClimbState.Idle) return false;
            bool leaving = IsHangarProtected && field.HangarFor(Opponent).Contains(Here, 1.2f);
            if (!leaving && Now >= backOffUntil)
            {
                PickMark();
                bool loaded = false;
                if (mark) foreach (Cargo c in mark.Held) if (c.Alliance == mark.Alliance) loaded = true;
                float limit = holdingBack ? reach + 1.5f : reach;
                holdingBack = loaded && Vector3.ProjectOnPlane(Local(mark) - Here, Vector3.up).magnitude < limit;
                if (!holdingBack) return false;
            }
            BotRole usual = role;
            role = BotRole.Defender;
            command = leaving || IsPinning() ? Decide() : AvoidGettingStuck(Defend());
            role = usual;
            return true;
        }

        /// <summary>
        /// For a robot that something else drives: the command that backs it away from an opponent it is about to be called
        /// for pinning. False while there is no such danger.
        /// </summary>
        public bool LetGo(out RobotCommand command)
        {
            Prepare();
            command = default;
            if (!field.Match.RobotsEnabled || climber.State != ClimbState.Idle || !IsPinning()) return false;
            command = BackOff();
            return true;
        }

        bool holdingBack;

        protected virtual RobotCommand Decide()
        {
            if (!field.Match.RobotsEnabled) return default;
            if (climber.OffFloor)
            {
                Activity = "hanging";
                return new RobotCommand { climb = hangPlan };
            }
            Hangar theirs = field.HangarFor(Opponent);
            if (IsHangarProtected && theirs.Contains(Here, 1.2f))
            {
                Activity = "leaving their hangar";
                return AvoidGettingStuck(Drive(theirs.Point(FieldSpec.HalfLength - 3f, 5.5f), Vector3.zero, 3f));
            }
            if (IsPinning()) return BackOff();
            RobotCommand command = role == BotRole.Defender && !ShouldHang(0f, Here) ? Defend() : Score();
            if (Activity != "shooting") planted = false;
            return AvoidGettingStuck(command);
        }

        // ---- Scoring ----

        RobotCommand Score()
        {
            if (hanging) return Hang();
            if (robot.Held.Count > 0 && robot.Held[0].Alliance != robot.Alliance) return Eject();

            int ours = 0;
            foreach (Cargo c in robot.Held) if (c.Alliance == robot.Alliance) ours++;
            Cargo next = robot.Held.Count < robot.Spec.capacity ? PickCargo() : null; // an opposing ball takes up room too

            // Is there time for this and still to hang afterwards?
            Vector3 range = ShootingSpot(Here);
            bool canShoot = ours > 0 && !ShouldHang(DriveTime(Here, range) + ShootTime(ours), range);
            bool canChase = false;
            if (next)
            {
                Vector3 ball = field.transform.InverseTransformPoint(next.Body.position);
                Vector3 after = ShootingSpot(ball);
                canChase = !ShouldHang(DriveTime(Here, ball) + 0.5f + DriveTime(ball, after) + ShootTime(ours + 1), after);
                // With one ball aboard, only collect another if it is close by.
                if (canChase && ours > 0 && Map.Distance(Here, ball) > 3.5f) canChase = !canShoot;
            }

            if (canChase) return Chase(next);
            SetTarget(null);
            if (canShoot) return Shoot();
            if (ShouldHang(2f, Here))
            {
                hanging = true;
                return Hang();
            }
            Activity = "waiting for cargo";
            return Drive(range, Vector3.zero);
        }

        protected float DriveTime(Vector3 from, Vector3 to) => Map.Distance(from, to) / CruiseSpeed;

        float ShootTime(int balls) => 0.7f + balls * robot.Spec.shotInterval;

        /// <summary>Nearest good place to shoot from.</summary>
        static Vector3 ShootingSpot(Vector3 from)
        {
            from.y = 0f;
            float distance = from.magnitude;
            return distance >= RangeNear && distance <= RangeFar ? from : from.normalized * RangeGoal;
        }

        Cargo PickCargo()
        {
            Cargo best = null;
            float bestCost = float.MaxValue;
            foreach (Cargo c in field.Cargo)
            {
                if (c.State != CargoState.Free || c.Alliance != robot.Alliance) continue;
                if (Ignores(c)) continue;
                Vector3 p = field.transform.InverseTransformPoint(c.Body.position);
                if (p.y > 1.5f || (IsHangarProtected && field.HangarFor(Opponent).Contains(p, 1.4f))) continue;
                float cost = Map.Distance(Here, p) - (c == target ? 0.6f : 0f);
                if (cost < bestCost && !PartnerIsCloser(c, p, cost))
                {
                    bestCost = cost;
                    best = c;
                }
            }
            SetTarget(best);
            return best;
        }

        protected Alliance Opponent => robot.Alliance == Alliance.Blue ? Alliance.Red : Alliance.Blue;

        protected bool PartnerIsCloser(Cargo c, Vector3 at, float mine)
        {
            foreach (Robot r in field.Robots)
                if (r != robot && r.Alliance == robot.Alliance && r.Driver && r.Driver.enabled && r.Driver.target == c
                    && Map.Distance(Local(r), at) < mine) return true;
            return false;
        }

        protected bool Ignores(Cargo c) => ignoreCargo.TryGetValue(c, out float until) && Now < until;

        protected void SetTarget(Cargo c)
        {
            if (c == target)
            {
                // Some balls cannot be reached, for example behind a truss leg. Try something else for a while.
                if (c && Now - targetSince > 7f)
                {
                    ignoreCargo[c] = Now + 6f;
                    targetSince = Now;
                }
                return;
            }
            target = c;
            targetSince = Now;
        }

        protected RobotCommand Chase(Cargo c)
        {
            Activity = "collecting";
            Vector3 ball = field.transform.InverseTransformPoint(c.Body.position + c.Body.linearVelocity * 0.25f);
            ball.y = 0f;
            Vector3 toBall = ball - Here;
            float distance = toBall.magnitude, reach = robot.Spec.HalfWidthWithBumpers + 0.08f;
            Vector3 heading = toBall.normalized;
            bool close = distance < 1.4f;

            // Close in straight at the ball. Farther out, follow the path around obstacles.
            RobotCommand command = close
                ? new RobotCommand { velocity = Flat(heading * Mathf.Clamp((distance - reach) * 5f, 0.6f, 3f)), yawRate = TurnTo(heading) }
                : Drive(ball, distance < 3f ? heading : Vector3.zero, 2f);
            float off = Vector3.Angle(robot.Body.rotation * Vector3.forward, heading);
            if (close && off > 20f) command.velocity = distance < 0.85f ? Flat(-heading) : Vector2.zero; // turn first
            command.intake = distance < 1.8f && off < 45f;
            return command;
        }

        RobotCommand Eject()
        {
            Activity = "ejecting";
            // Keep turning in case something is in the way.
            return new RobotCommand { shooter = ShooterAction.Eject, yawRate = 2f };
        }

        RobotCommand Shoot()
        {
            Activity = "shooting";
            Vector3 toHub = -Here;
            toHub.y = 0f;
            float distance = toHub.magnitude;
            planted = distance > RangeNear && distance < (planted ? RangePlanted : RangeFar);
            if (!planted) return Drive(ShootingSpot(Here), distance < 5f ? toHub : Vector3.zero);

            return TakeAim(2.5f);
        }

        /// <summary>Turns to the upper goal on the spot, and shoots once it is on target within some degrees.</summary>
        protected RobotCommand TakeAim(float within)
        {
            Vector3 aim = robot.AimDirection(Goal.Upper);
            float off = Vector3.Angle(robot.Body.rotation * Vector3.forward, aim);
            // Stand still and keep turning with the target, in case a defender is moving the robot.
            float aimYaw = Quaternion.LookRotation(aim).eulerAngles.y, drift = Mathf.DeltaAngle(lastAim, aimYaw) * Mathf.Deg2Rad / DecisionTime;
            lastAim = aimYaw;
            RobotCommand command = new RobotCommand { yawRate = TurnTo(aim) + (Mathf.Abs(drift) < 2f ? drift : 0f) };
            if (off < within && robot.Body.linearVelocity.magnitude < 2f && Mathf.Abs(robot.Body.angularVelocity.y) < 1.5f)
                command.shooter = ShooterAction.ShootUpper;
            return command;
        }

        // ---- Hanging ----

        /// <summary>
        /// True once there would be no time left to hang after spending some more time and ending up at a
        /// given place. False again if it is too late to hang at all, so the robot keeps scoring.
        /// </summary>
        bool ShouldHang(float busyFor, Vector3 from)
        {
            if (hanging) return true;
            RobotSpec spec = robot.Spec;
            Hangar hangar = field.HangarFor(robot.Alliance);
            float arrive = Map.Distance(from, hangar.Point(3f, MiddleOfHangar)) / CruiseSpeed + LineUpTime;
            float now = Map.Distance(Here, hangar.Point(3f, MiddleOfHangar)) / CruiseSpeed + LineUpTime;

            // Two robots fit on the upper rungs, scorers first. The third takes the quick low rung.
            int order = HangOrder();
            bool goHigh = order < Hangar.LaneCount;
            float margin = HangMargin + (order == 1 ? 1.5f : 0f); // the second may have to wait for the first to line up
            float climb = goHigh ? spec.midTime + spec.highTime + spec.traversalTime : spec.lowTime;
            if (TimeLeft - busyFor > arrive + climb + margin) return false;
            hangPlan = goHigh && TimeLeft > now + spec.midTime + 0.3f ? ClimbCommand.Up
                : TimeLeft > now + spec.lowTime + 0.3f ? ClimbCommand.Low : ClimbCommand.None;
            return hangPlan != ClimbCommand.None;
        }

        const float MiddleOfHangar = FieldSpec.HangarWidth * 0.5f;

        int HangOrder()
        {
            int order = 0;
            BotRole own = enabled ? role : BotRole.Scorer;
            foreach (Robot r in field.Robots)
            {
                if (r == robot || r.Alliance != robot.Alliance) continue;
                BotRole other = r.Driver && r.Driver.enabled ? r.Driver.role : BotRole.Scorer;
                if (other < own || (other == own && r.Index < robot.Index)) order++;
            }
            return order;
        }

        RobotCommand Hang()
        {
            Activity = "going to hang";
            if (climber.State == ClimbState.Aligning) return new RobotCommand { climb = hangPlan };

            Hangar hangar = field.HangarFor(robot.Alliance);
            Vector3 inward = hangar.Point(0f, 0f) - hangar.Point(1f, 0f);
            Vector2 at = hangar.Measure(Here);
            Vector3 waitingSpot = hangar.Point(4.5f, 3.1f); // beside the way in, not in it
            float firstClimb = hangPlan == ClimbCommand.Low ? robot.Spec.lowTime : robot.Spec.midTime;
            bool canWait = TimeLeft > firstClimb + LineUpTime + 1.5f;
            foreach (Robot r in field.Robots)
            {
                if (r == robot || r.Alliance != robot.Alliance) continue;
                bool climbsNext = !r.Climber.OffFloor && r.Driver && r.Driver.hanging && r.Driver.HangOrder() < HangOrder();
                if (climbsNext && hangPlan == ClimbCommand.Low && canWait) return Drive(waitingSpot, inward); // a robot on low narrows the way in
                if (!hangar.Contains(Local(r), 0.3f)) continue;
                // The hangar is open on one side, but a partner in there would be in the way. Go around to the front.
                if (at.y > 2.1f && at.x < 3.7f) return Drive(hangar.Point(4.4f, 3.4f), inward);
                // One at a time through the front legs.
                if (canWait && (climbsNext || r.Climber.State == ClimbState.Aligning)) return Drive(waitingSpot, inward);
            }

            if (climber.CanClimb(hangPlan)) return new RobotCommand { climb = hangPlan };
            if (hangar.Contains(Here) && field.Match.IsEndgame)
            {
                if (climber.CanClimb(ClimbCommand.Low)) hangPlan = ClimbCommand.Low;
                else if (climber.CanClimb(ClimbCommand.Up)) hangPlan = ClimbCommand.Up;
                else Activity = "no room to hang";
                return new RobotCommand { climb = hangPlan };
            }
            return Drive(hangar.Point(3f, MiddleOfHangar), inward, 1f);
        }

        // ---- Defending ----

        RobotCommand Defend()
        {
            PickMark();
            if (!mark)
            {
                Activity = "guarding";
                return Drive(field.HangarFor(Opponent).Point(FieldSpec.HalfLength - 2.8f, FieldSpec.HalfWidth), Vector3.zero);
            }

            Activity = "defending";
            Vector3 at = Local(mark) + mark.Body.linearVelocity * 0.2f, toHub = -at;
            at.y = toHub.y = 0f;
            toHub.Normalize();
            Vector3 toMark = at - Here;
            toMark.y = 0f;
            bool between = Vector3.Dot(-toMark.normalized, toHub) > 0.3f;
            if (toMark.magnitude < 1.7f && between)
                return new RobotCommand { velocity = Flat(toMark.normalized * robot.Spec.maxSpeed), yawRate = TurnTo(toMark) };
            return Drive(at + toHub * 1.1f, toMark, 2f, mark);
        }

        /// <summary>Opponents it is a foul to touch, or soon would be. Launch pads are on the hangar's front legs.</summary>
        protected virtual bool IsProtected(Robot other) => other.Climber.OffFloor || other.OnOwnLaunchPad
            || field.HangarFor(other.Alliance).Contains(Local(other), IsHangarProtected ? 2.2f : 0.9f);

        protected void PickMark()
        {
            Robot best = null;
            float bestCost = float.MaxValue;
            foreach (Robot r in field.Robots)
            {
                if (r.Alliance == robot.Alliance || IsProtected(r)) continue;
                if (ignoreRobot.TryGetValue(r, out float until) && Now < until) continue;
                float cost = Map.Distance(Here, Local(r)) - (r == mark ? 1.5f : 0f);
                foreach (Cargo c in r.Held) if (c.Alliance == r.Alliance) cost -= 2.5f; // loaded robots matter most
                if (cost >= bestCost) continue;
                bestCost = cost;
                best = r;
            }
            mark = best;
        }

        /// <summary>True while backing away from an opponent this robot has been holding in place.</summary>
        protected bool IsPinning()
        {
            if (Now >= backOffUntil)
                foreach (Robot r in field.Robots)
                {
                    if (r.Alliance == robot.Alliance || field.Referee.TimeToPinCall(robot, r) > PinCaution) continue;
                    pinned = r;
                    backOffTo = WayOut(Local(r));
                    backOffUntil = Now + 2f;
                    ignoreRobot[r] = Now + 4f; // returning within 3 s would resume the count
                }
            return Now < backOffUntil && AwayFromPinned.magnitude < ClearGap + 2f * robot.Spec.HalfWidthWithBumpers;
        }

        Vector3 AwayFromPinned => Vector3.ProjectOnPlane(Here - Local(pinned), Vector3.up);

        protected RobotCommand BackOff()
        {
            Activity = "backing off";
            return AvoidGettingStuck(Drive(backOffTo, -AwayFromPinned, 4f, pinned));
        }

        /// <summary>The quickest place to reach that is far enough from a pinned robot to end the pin.</summary>
        Vector3 WayOut(Vector3 from)
        {
            Vector3 best = Here;
            float bestCost = float.MaxValue;
            for (int angle = 0; angle < 360; angle += 20)
            {
                Vector3 spot = from + FieldSpec.Direction(angle) * (ClearGap + 2f * robot.Spec.HalfWidthWithBumpers + 0.4f);
                if (Mathf.Abs(spot.x) > FieldSpec.HalfLength || Mathf.Abs(spot.z) > FieldSpec.HalfWidth || !Map.IsFree(spot)) continue;
                float cost = Map.Distance(Here, spot);
                if (cost >= bestCost) continue;
                bestCost = cost;
                best = spot;
            }
            return best;
        }

        // ---- Driving ----

        /// <summary>Drives around obstacles toward a point. Faces the way it is going unless told otherwise.</summary>
        protected RobotCommand Drive(Vector3 goal, Vector3 face, float arriveSpeed = 0f, Robot ignore = null)
        {
            Vector3 here = Here;
            here.y = goal.y = 0f;
            Vector3 way = Map.Next(here, goal) - here;
            if (way.magnitude < 0.05f) return new RobotCommand { yawRate = TurnTo(face) };
            float speed = Mathf.Min(robot.Spec.maxSpeed, arriveSpeed + 3f * Map.Distance(here, goal));
            Vector3 direction = AroundRobots(way.normalized, ignore);
            return new RobotCommand
            {
                velocity = Flat(direction * speed),
                yawRate = TurnTo(face != Vector3.zero ? face : direction),
            };
        }

        /// <summary>True for a robot to steer around. Robots on the rungs hang high enough to ignore.</summary>
        protected virtual bool IsInTheWay(Robot other) => !other.Climber.OffFloor;

        /// <summary>Leans the driving direction sideways past robots that are in the way.</summary>
        Vector3 AroundRobots(Vector3 direction, Robot ignore)
        {
            const float LookAhead = 2f, Width = 1.1f;
            Vector3 right = Vector3.Cross(Vector3.up, direction), lean = Vector3.zero;
            foreach (Robot r in field.Robots)
            {
                if (r == robot || r == ignore || !IsInTheWay(r)) continue;
                Vector3 to = Local(r) - Here;
                float ahead = Vector3.Dot(to, direction), side = Vector3.Dot(to, right);
                if (ahead < 0f || ahead > LookAhead || Mathf.Abs(side) > Width) continue;
                float weight = (1f - Mathf.Abs(side) / Width) * (1.3f - ahead / LookAhead);
                lean += right * (side >= 0f ? -weight : weight) * 1.6f; // dead ahead: everyone keeps left, so two robots do not mirror each other
            }
            return (direction + lean).normalized;
        }

        protected float TurnTo(Vector3 face)
        {
            if (face.sqrMagnitude < 1e-4f) return 0f;
            float error = Vector3.SignedAngle(robot.Body.rotation * Vector3.forward, face, Vector3.up) * Mathf.Deg2Rad;
            return Mathf.Clamp(error * 7f, -robot.Spec.maxYawRate, robot.Spec.maxYawRate);
        }

        protected RobotCommand AvoidGettingStuck(RobotCommand command)
        {
            if (Now < sidestepUntil)
            {
                command.velocity = Flat(sidestep);
                return command;
            }
            bool trying = command.velocity.magnitude > 1f && command.climb == ClimbCommand.None;
            bool pushing = role == BotRole.Defender && mark && robot.Touching.Contains(mark);
            if (!trying || pushing || Vector3.Distance(Here, progressFrom) > 0.25f)
            {
                progressFrom = Here;
                progressSince = Now;
            }
            else if (Now - progressSince > 0.8f)
            {
                Vector3 going = new Vector3(command.velocity.x, 0f, command.velocity.y).normalized;
                sidestep = Quaternion.Euler(0f, (field.Random01() < 0.5f ? -1f : 1f) * Mathf.Lerp(70f, 150f, field.Random01()), 0f) * going * 2.5f;
                sidestepUntil = Now + 0.5f;
                progressSince = Now;
                targetSince -= 2.5f; // give up on this ball sooner
            }
            return command;
        }

        protected static Vector2 Flat(Vector3 v) => new Vector2(v.x, v.z);
    }
}

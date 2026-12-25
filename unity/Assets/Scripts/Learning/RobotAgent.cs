using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Sensors;
using UnityEngine;

namespace FrcRl
{
    /// <summary>
    /// Lets a policy drive a robot. Off by default: a TrainingMatch switches it on in place of the script.
    /// </summary>
    [RequireComponent(typeof(Robot))]
    public class RobotAgent : Agent
    {
        public const string Behavior = "Robot";
        const int IntakeBranch = 0, ShooterBranch = 1, ClimbBranch = 2;

        [SerializeField] BufferSensorComponent others, cargo;

        readonly float[] self = new float[RobotView.SelfSize];
        readonly float[] other = new float[RobotView.OtherSize];
        readonly float[] ball = new float[RobotView.CargoSize];
        Robot robot;

        /// <summary>Sideways, forward and turning, then intake, shooter and climb choices.</summary>
        public static ActionSpec Actions => new ActionSpec(3, new[] { 2, 4, 3 });

        /// <summary>Early in training the shooter only works within this many degrees of facing the hub. 180 for no limit.</summary>
        public float AimLimit { get; set; } = 180f;

        /// <summary>
        /// Holds a shot of the robot's own color that would come down more than this many metres from the middle of the goal.
        /// 0 for no check. Throwing away opponents' cargo is always allowed.
        /// </summary>
        public float ShotCheck { get; set; }

        /// <summary>
        /// Early in training a robot that starts lining up to climb cannot call it off. Lining up takes about ten
        /// decisions in a row, so a beginner would hardly ever find out what a hang is worth.
        /// </summary>
        public bool FinishClimbs { get; set; }

        /// <summary>
        /// Hides loose balls of the robot's own color that a partner is closer to, so an alliance spreads out. Partners
        /// driven by a person or a script count too. Off in training, so a policy has not seen it before.
        /// </summary>
        public bool ShareCargo { get; set; }

        /// <summary>
        /// Hands the robot to the scripted climb when it has to leave right then to finish in time. Only for finding
        /// out what more hanging is worth, because the decision is no longer the robot's own.
        /// </summary>
        public bool HangInTime { get; set; }

        public Robot Robot => robot ? robot : robot = GetComponent<Robot>();

        public void Configure(BufferSensorComponent otherRobots, BufferSensorComponent looseCargo)
        {
            others = otherRobots;
            cargo = looseCargo;
        }

        public override void CollectObservations(VectorSensor sensor)
        {
            RobotView.Self(Robot, self);
            sensor.AddObservation(self);
            foreach (Robot r in robot.Field.Robots)
            {
                if (r == robot) continue;
                RobotView.Other(robot, r, other);
                others.AppendObservation(other);
            }
            CargoClaims claims = ShareCargo ? robot.Field.ClaimsFor(robot.Alliance) : null;
            foreach (Cargo c in robot.Field.Cargo)
            {
                if (c.State != CargoState.Free) continue;
                if (claims != null && claims.Owner(c) is Robot owner && owner != robot) continue;
                RobotView.Ball(robot, c, ball);
                cargo.AppendObservation(ball);
            }
        }

        /// <summary>Rules out choices that would do nothing.</summary>
        public override void WriteDiscreteActionMask(IDiscreteActionMask mask)
        {
            bool onFloor = !Robot.Climber.OffFloor;
            mask.SetActionEnabled(IntakeBranch, 1, onFloor && robot.Held.Count < robot.Spec.capacity);
            bool canRelease = onFloor && robot.Held.Count > 0, facingHub = AimLimit >= 180f || OffAim() <= AimLimit;
            mask.SetActionEnabled(ShooterBranch, (int)ShooterAction.ShootUpper, canRelease && facingHub && WouldLand(Goal.Upper));
            mask.SetActionEnabled(ShooterBranch, (int)ShooterAction.ShootLower, canRelease && facingHub && WouldLand(Goal.Lower));
            mask.SetActionEnabled(ShooterBranch, (int)ShooterAction.Eject, canRelease);
            bool low = robot.Climber.CanClimb(ClimbCommand.Low), up = robot.Climber.CanClimb(ClimbCommand.Up);
            bool goingLow = robot.Climber.Goal == Rung.Low;
            bool committed = FinishClimbs && robot.Climber.State == ClimbState.Aligning && (goingLow ? low : up);
            mask.SetActionEnabled(ClimbBranch, (int)ClimbCommand.None, !committed);
            mask.SetActionEnabled(ClimbBranch, (int)ClimbCommand.Low, low && (goingLow || !committed));
            mask.SetActionEnabled(ClimbBranch, (int)ClimbCommand.Up, up && !(goingLow && committed));
        }

        bool WouldLand(Goal goal) => ShotCheck <= 0f || robot.Held.Count == 0 || robot.Held[0].Alliance != robot.Alliance || robot.ExpectedMiss(goal) <= ShotCheck;

        float OffAim()
        {
            Vector3 toHub = robot.Field.Hub.transform.position - robot.Body.position;
            toHub.y = 0f;
            return Vector3.Angle(robot.Body.rotation * Vector3.forward, toHub);
        }

        public override void OnActionReceived(ActionBuffers actions)
        {
            if (HangInTime && Robot.Driver.HangInTime(out RobotCommand hang))
            {
                robot.Command = hang;
                return;
            }
            ActionSegment<float> move = actions.ContinuousActions;
            ActionSegment<int> choice = actions.DiscreteActions;
            Vector2 drive = Vector2.ClampMagnitude(new Vector2(move[0], move[1]), 1f) * Robot.Spec.maxSpeed;
            Vector3 velocity = Quaternion.Euler(0f, robot.Body.rotation.eulerAngles.y, 0f) * new Vector3(drive.x, 0f, drive.y);
            robot.Command = new RobotCommand
            {
                velocity = new Vector2(velocity.x, velocity.z),
                yawRate = Mathf.Clamp(move[2], -1f, 1f) * robot.Spec.maxYawRate,
                intake = choice[IntakeBranch] == 1,
                shooter = (ShooterAction)choice[ShooterBranch],
                climb = (ClimbCommand)choice[ClimbBranch],
            };
        }

        /// <summary>With no trainer and no trained model, the robot stands still.</summary>
        public override void Heuristic(in ActionBuffers actionsOut) => actionsOut.Clear();
    }
}

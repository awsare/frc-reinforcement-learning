using UnityEngine;

namespace FrcRl
{
    /// <summary>Tunable robot numbers, shared by every robot. Edit Assets/Config/RobotSpec.asset.</summary>
    [CreateAssetMenu(menuName = "FRC/Robot Spec")]
    public class RobotSpec : ScriptableObject
    {
        [Header("Chassis")]
        [Tooltip("Robot with battery and bumpers, kg")] public float mass = 65f;
        [Tooltip("Frame side length, m")] public float frameSize = 0.762f;
        [Tooltip("Bumper thickness, m")] public float bumperThickness = 0.082f;
        [Tooltip("Wheel distance from centre along each axis, m")] public float wheelOffset = 0.3f;
        [Tooltip("Height it needs to drive under something, m")] public float headroom = 0.97f;

        [Header("Drive")]
        [Tooltip("Fastest commanded speed, m/s")] public float maxSpeed = 4.5f;
        [Tooltip("Speed where the motors run out of force, m/s")] public float freeSpeed = 4.8f;
        [Tooltip("Fastest commanded turn rate, rad/s")] public float maxYawRate = 7f;
        [Tooltip("Tire grip on carpet")] public float grip = 1.1f;
        [Tooltip("Motor stall force as a multiple of tire grip")] public float stallForceRatio = 1.3f;
        [Tooltip("Share of tire grip the motors may use to push, set by current limits. Holding and braking use all of it.")]
        public float pushGripShare = 0.9f;

        [Header("Intake")]
        public int capacity = 2;
        [Tooltip("How far the intake reaches past the bumper, m")] public float intakeReach = 0.24f;
        [Tooltip("How far behind the front of the bumper it still picks up, m")] public float intakeDepth = 0.05f;
        public float intakeWidth = 0.66f;
        [Tooltip("Seconds between pickups")] public float intakeInterval = 0.25f;

        [Header("Shooter")]
        [Tooltip("Ball centre height when it leaves the shooter, m")] public float muzzleHeight = 1.1f;
        [Tooltip("How far in front of the robot's middle that is, m")] public float muzzleForward = 0f;
        [Tooltip("Seconds between shots")] public float shotInterval = 0.5f;
        public float maxLaunchSpeed = 12f;
        public float ejectSpeed = 2f;
        [Tooltip("Aim error, standard deviation in degrees")] public float yawError = 1.5f;
        [Tooltip("Launch speed error, standard deviation as a fraction")] public float speedError = 0.022f;
        [Tooltip("Extra aim error per m/s of robot speed, degrees")] public float yawErrorPerSpeed = 0.5f;
        [Tooltip("Extra launch speed error per m/s of robot speed")] public float speedErrorPerSpeed = 0.005f;

        [Header("Shooter, Crescendo only")]
        [Tooltip("Speed of a shot at the speaker, m/s")] public float launchSpeed = 13f;
        [Tooltip("Error up and down, standard deviation in degrees")] public float pitchError = 0f;
        [Tooltip("Height of a note as the amp arm lets go, m")] public float tossHeight = 0.95f;
        [Tooltip("Farthest a note can be tossed into the amp, m")] public float tossReach = 0.9f;

        [Header("Climber")]
        [Tooltip("Seconds from the floor to the low rung")] public float lowTime = 2.5f;
        [Tooltip("Seconds from the floor to the mid rung")] public float midTime = 4f;
        [Tooltip("Seconds from the mid rung to the high rung")] public float highTime = 4f;
        [Tooltip("Seconds from the high rung to the traversal rung")] public float traversalTime = 5f;
        [Tooltip("Seconds from the floor to hanging on a chain")] public float chainTime = 3.5f;

        public float ClimbTime(Rung rung) =>
            rung == Rung.Low ? lowTime : rung == Rung.Mid ? midTime : rung == Rung.High ? highTime : rung == Rung.Chain ? chainTime : traversalTime;

        public float HalfWidthWithBumpers => frameSize * 0.5f + bumperThickness;
    }
}

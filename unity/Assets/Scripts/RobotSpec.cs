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
        public float intakeWidth = 0.66f;
        [Tooltip("Seconds between pickups")] public float intakeInterval = 0.25f;

        [Header("Shooter")]
        [Tooltip("Ball centre height when it leaves the shooter, m")] public float muzzleHeight = 1.1f;
        [Tooltip("Seconds between shots")] public float shotInterval = 0.5f;
        public float maxLaunchSpeed = 12f;
        public float ejectSpeed = 2f;
        [Tooltip("Aim error, standard deviation in degrees")] public float yawError = 1.5f;
        [Tooltip("Launch speed error, standard deviation as a fraction")] public float speedError = 0.022f;
        [Tooltip("Extra aim error per m/s of robot speed, degrees")] public float yawErrorPerSpeed = 0.5f;
        [Tooltip("Extra launch speed error per m/s of robot speed")] public float speedErrorPerSpeed = 0.005f;

        [Header("Climber")]
        [Tooltip("Seconds from the floor to the low rung")] public float lowTime = 2.5f;
        [Tooltip("Seconds from the floor to the mid rung")] public float midTime = 4f;
        [Tooltip("Seconds from the mid rung to the high rung")] public float highTime = 4f;
        [Tooltip("Seconds from the high rung to the traversal rung")] public float traversalTime = 5f;

        public float ClimbTime(Rung rung) =>
            rung == Rung.Low ? lowTime : rung == Rung.Mid ? midTime : rung == Rung.High ? highTime : traversalTime;

        public float HalfWidthWithBumpers => frameSize * 0.5f + bumperThickness;
    }
}

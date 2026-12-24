using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FrcRl
{
    /// <summary>Drives one robot from the keyboard. Directions are relative to the current camera view.</summary>
    [DefaultExecutionOrder(-10)]
    public class KeyboardDriver : MonoBehaviour
    {
        [SerializeField] Robot robot;
        [SerializeField] Field field;
        [Tooltip("Turn rate for Q and E, rad/s")]
        [SerializeField] float turnRate = 3.5f;

        public Robot Robot => robot;

        public void Configure(Robot target, Field owner)
        {
            robot = target;
            field = owner;
        }

        void Update()
        {
            Keyboard keys = Keyboard.current;
            if (keys == null || robot == null) return;
            if (keys.rKey.wasPressedThisFrame) field.ResetField();
            if (keys.tKey.wasPressedThisFrame) field.Match.SkipTo(field.Match.EndgameLength);
            if (keys.tabKey.wasPressedThisFrame) SwitchRobot();

            Camera view = Camera.main;
            Vector3 right = view ? view.transform.right : Vector3.right;
            Vector3 forward = Vector3.Cross(right, Vector3.up);
            Vector3 move = right * Axis(keys.dKey.isPressed, keys.aKey.isPressed) + forward * Axis(keys.wKey.isPressed, keys.sKey.isPressed);

            RobotCommand command = new RobotCommand
            {
                velocity = Vector2.ClampMagnitude(new Vector2(move.x, move.z), 1f) * robot.Spec.maxSpeed,
                yawRate = Axis(keys.eKey.isPressed, keys.qKey.isPressed) * turnRate,
                intake = keys.leftShiftKey.isPressed,
            };
            if (keys.hKey.isPressed) command.yawRate = TurnTowardHub();
            if (keys.spaceKey.isPressed) command.shooter = ShooterAction.ShootUpper;
            else if (keys.fKey.isPressed) command.shooter = ShooterAction.ShootLower;
            else if (keys.xKey.isPressed) command.shooter = ShooterAction.Eject;
            if (keys.gKey.isPressed) command.climb = ClimbCommand.Up;
            else if (keys.bKey.isPressed) command.climb = ClimbCommand.Low;
            robot.Command = command;
        }

        void SwitchRobot()
        {
            robot.Command = default;
            var robots = field.Robots.ToList();
            robot = robots[(robots.IndexOf(robot) + 1) % robots.Count];
        }

        static float Axis(bool positive, bool negative) => (positive ? 1f : 0f) - (negative ? 1f : 0f);

        float TurnTowardHub()
        {
            Vector3 toHub = field.Hub.transform.position - robot.Body.position;
            float error = Vector3.SignedAngle(robot.Body.rotation * Vector3.forward, new Vector3(toHub.x, 0f, toHub.z), Vector3.up);
            return Mathf.Clamp(error * Mathf.Deg2Rad * 8f, -robot.Spec.maxYawRate, robot.Spec.maxYawRate);
        }
    }
}

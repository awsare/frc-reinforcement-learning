using UnityEngine;
using UnityEngine.InputSystem;

namespace FrcRl
{
    /// <summary>Drives one robot from the keyboard. Directions match the default camera view.</summary>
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

            Vector2 move = new Vector2(Axis(keys.dKey.isPressed, keys.aKey.isPressed), Axis(keys.wKey.isPressed, keys.sKey.isPressed));
            RobotCommand command = new RobotCommand
            {
                velocity = Vector2.ClampMagnitude(move, 1f) * robot.Spec.maxSpeed,
                yawRate = Axis(keys.eKey.isPressed, keys.qKey.isPressed) * turnRate,
                intake = keys.leftShiftKey.isPressed,
            };
            if (keys.hKey.isPressed) command.yawRate = TurnTowardHub();
            if (keys.spaceKey.isPressed) command.shooter = ShooterAction.ShootUpper;
            else if (keys.fKey.isPressed) command.shooter = ShooterAction.ShootLower;
            else if (keys.xKey.isPressed) command.shooter = ShooterAction.Eject;
            robot.Command = command;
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

using UnityEngine;

namespace FrcRl.Show
{
    /// <summary>Turns the controls into the same commands the trained robots give. A person gets no extra abilities.</summary>
    public class PlayerDriver : MonoBehaviour
    {
        const float TurnSpeed = 5.5f;

        // A press lasts this long, so that a step of the match always sees it however fast the screen is.
        const float PressTime = 0.045f;

        (float low, float high) rumble;
        float pressedUntil;

        /// <summary>The robot being driven, or null while only watching.</summary>
        public Robot Robot { get; private set; }
        /// <summary>True while the player holds aim and the robot is lined up.</summary>
        public bool LinedUp { get; private set; }
        public bool Active { get; set; }
        /// <summary>For trials without a person: something else gives the robot its commands.</summary>
        public bool Autopilot { get; set; }

        public void Take(Robot robot)
        {
            Robot = robot;
            Active = false;
            pressedUntil = 0f;
        }

        public void Drive(Controls c)
        {
            if (Robot == null) return;
            if (Autopilot) return;
            if (!Active) { Robot.Command = default; return; }
            Camera view = Camera.main;
            Vector3 right = view ? view.transform.right : Vector3.right;
            right.y = 0f;
            right = right.sqrMagnitude > 0.001f ? right.normalized : Vector3.right;
            Vector3 forward = Vector3.Cross(right, Vector3.up);
            Vector3 move = right * c.Move.x + forward * c.Move.y;

            float error = Vector3.SignedAngle(Robot.Body.rotation * Vector3.forward, Robot.AimDirection(c.Lower || AimsAtAmp(c) ? Goal.Lower : Goal.Upper), Vector3.up);
            LinedUp = Mathf.Abs(error) < 3f;
            var command = new RobotCommand
            {
                velocity = Vector2.ClampMagnitude(new Vector2(move.x, move.z), 1f) * Robot.Spec.maxSpeed,
                yawRate = c.Turn * TurnSpeed,
                intake = c.Intake,
            };
            if (c.Aim)
            {
                command.yawRate = Mathf.Clamp(error * Mathf.Deg2Rad * 8f, -Robot.Spec.maxYawRate, Robot.Spec.maxYawRate);
                // While aiming, holding the trigger early waits for the robot to line up.
                if (c.Upper && LinedUp) command.shooter = ShooterAction.ShootUpper;
                else if (c.Lower && LinedUp) command.shooter = ShooterAction.ShootLower;
            }
            else if (c.Upper) command.shooter = ShooterAction.ShootUpper;
            else if (c.Lower) command.shooter = ShooterAction.ShootLower;
            if (c.Eject) command.shooter = ShooterAction.Eject;
            if (c.ClimbUp) command.climb = ClimbCommand.Up;
            else if (c.ClimbLow) command.climb = ClimbCommand.Low;
            if (c.Press) pressedUntil = Time.time + PressTime;
            command.press = Time.time < pressedUntil;
            Robot.Command = command;
        }

        /// <summary>Holding aim next to the amp in Crescendo means the amp, unless a note there would be wasted.</summary>
        bool AimsAtAmp(Controls c) => !c.Upper && Robot.Field.Speakers is CrescendoGoals goals && goals.IsAtAmp(Robot) && !goals.IsLoud(Robot.Alliance);

        /// <summary>Takes the hands off the controls, for a menu during a match that goes on.</summary>
        public void LetGo()
        {
            if (Robot != null && !Autopilot) Robot.Command = default;
        }

        /// <summary>Shakes the controller. Fades out by itself.</summary>
        public void Shake(float low, float high)
        {
            rumble.low = Mathf.Max(rumble.low, low);
            rumble.high = Mathf.Max(rumble.high, high);
        }

        public void UpdateShake(Controls c)
        {
            rumble.low = Mathf.MoveTowards(rumble.low, 0f, Time.unscaledDeltaTime * 3f);
            rumble.high = Mathf.MoveTowards(rumble.high, 0f, Time.unscaledDeltaTime * 4f);
            bool on = PlayOptions.Rumble && c.OnGamepad && Time.timeScale > 0f;
            c.Pad?.SetMotorSpeeds(on ? rumble.low : 0f, on ? rumble.high : 0f);
        }

        void OnDisable() => UnityEngine.InputSystem.Gamepad.current?.SetMotorSpeeds(0f, 0f);
    }
}

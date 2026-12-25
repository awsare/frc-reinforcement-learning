using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.DualShock;

namespace FrcRl.Show
{
    /// <summary>Reads the controller or the keyboard and mouse, whichever was used last.</summary>
    public class Controls
    {
        public Vector2 Move { get; private set; }
        public float Turn { get; private set; }
        public bool Aim { get; private set; }
        public bool Upper { get; private set; }
        public bool Lower { get; private set; }
        public bool Intake { get; private set; }
        public bool Eject { get; private set; }
        public bool ClimbUp { get; private set; }
        public bool ClimbLow { get; private set; }
        public bool View { get; private set; }
        public bool Pause { get; private set; }
        public bool Skip { get; private set; }
        public int Navigate { get; private set; }   // -1 up, 1 down
        public int Change { get; private set; }     // -1 left, 1 right
        public bool Select { get; private set; }
        public bool Back { get; private set; }
        public bool OnGamepad { get; private set; }
        public Gamepad Pad { get; private set; }

        float repeatAt;
        Vector2Int held;

        public void Read()
        {
            Pad = Gamepad.current;
            Keyboard k = Keyboard.current;
            Mouse mouse = Mouse.current;
            Move = Vector2.zero;
            Turn = 0f;
            Aim = Upper = Lower = Intake = Eject = ClimbUp = ClimbLow = View = Pause = Skip = Select = Back = false;
            Vector2 way = Vector2.zero;
            if (Pad != null)
            {
                Vector2 left = Pad.leftStick.ReadValue(), right = Pad.rightStick.ReadValue();
                Move = left.normalized * Mathf.Pow(Mathf.Clamp01(left.magnitude), 1.6f); // gentle near the middle, full speed at the edge
                Turn = Mathf.Sign(right.x) * Mathf.Pow(Mathf.Abs(right.x), 1.8f);
                Aim = Pad.leftTrigger.ReadValue() > 0.25f;
                Upper = Pad.rightTrigger.ReadValue() > 0.35f;
                Lower = Pad.rightShoulder.isPressed;
                Intake = Pad.leftShoulder.isPressed;
                Eject = Pad.buttonEast.isPressed;
                ClimbUp = Pad.buttonSouth.isPressed;
                ClimbLow = Pad.buttonWest.isPressed;
                View = Pad.buttonNorth.wasPressedThisFrame;
                Pause = Pad.startButton.wasPressedThisFrame;
                Skip = Select = Pad.buttonSouth.wasPressedThisFrame;
                Back = Pad.buttonEast.wasPressedThisFrame;
                way = Pad.dpad.ReadValue() + left;
                if (left.magnitude > 0.2f || right.magnitude > 0.2f || Aim || Upper || Lower || Intake || Eject || ClimbUp || ClimbLow || View || Pause || Pad.dpad.IsPressed()) OnGamepad = true;
            }
            if (k != null)
            {
                Vector2 keys = new Vector2(Axis(k.dKey.isPressed, k.aKey.isPressed), Axis(k.wKey.isPressed, k.sKey.isPressed));
                if (keys != Vector2.zero) Move = keys.normalized;
                float turn = Axis(k.eKey.isPressed, k.qKey.isPressed);
                if (turn != 0f) Turn = 0.6f * turn;
                bool click = mouse != null && mouse.leftButton.isPressed, aimClick = mouse != null && mouse.rightButton.isPressed;
                Aim |= k.hKey.isPressed || aimClick;
                Upper |= k.spaceKey.isPressed || click;
                Lower |= k.fKey.isPressed;
                Intake |= k.leftShiftKey.isPressed;
                Eject |= k.xKey.isPressed;
                ClimbUp |= k.gKey.isPressed;
                ClimbLow |= k.bKey.isPressed;
                View |= k.cKey.wasPressedThisFrame;
                Pause |= k.escapeKey.wasPressedThisFrame || k.pKey.wasPressedThisFrame;
                bool enter = k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame;
                Skip |= enter;
                Select |= enter;
                Back |= k.escapeKey.wasPressedThisFrame || k.backspaceKey.wasPressedThisFrame;
                way += keys + new Vector2(Axis(k.rightArrowKey.isPressed, k.leftArrowKey.isPressed), Axis(k.upArrowKey.isPressed, k.downArrowKey.isPressed));
                if (k.anyKey.wasPressedThisFrame || click || aimClick) OnGamepad = false;
            }
            ReadMenu(way);
        }

        /// <summary>Turns a held stick or key into steps: one at once, then repeating.</summary>
        void ReadMenu(Vector2 way)
        {
            Navigate = Change = 0;
            var now = new Vector2Int(Mathf.Abs(way.x) > 0.55f && Mathf.Abs(way.x) > Mathf.Abs(way.y) ? (int)Mathf.Sign(way.x) : 0, Mathf.Abs(way.y) > 0.55f && Mathf.Abs(way.y) >= Mathf.Abs(way.x) ? (int)Mathf.Sign(way.y) : 0);
            if (now == Vector2Int.zero) { held = now; return; }
            if (now == held && Time.unscaledTime < repeatAt) return;
            repeatAt = Time.unscaledTime + (now == held ? 0.12f : 0.4f);
            held = now;
            Navigate = -now.y;
            Change = now.x;
        }

        static float Axis(bool positive, bool negative) => (positive ? 1f : 0f) - (negative ? 1f : 0f);

        bool Sony => Pad is DualShockGamepad;

        // What to call each control on screen.
        public string AimName => OnGamepad ? Sony ? "L2" : "LT" : "Right mouse";
        public string UpperName => OnGamepad ? Sony ? "R2" : "RT" : "Left mouse";
        public string LowerName => OnGamepad ? Sony ? "R1" : "RB" : "F";
        public string IntakeName => OnGamepad ? Sony ? "L1" : "LB" : "Left Shift";
        public string EjectName => OnGamepad ? Sony ? "Circle" : "B" : "X";
        public string ClimbName => OnGamepad ? Sony ? "Cross" : "A" : "G";
        public string LowClimbName => OnGamepad ? Sony ? "Square" : "X" : "B";
        public string ViewName => OnGamepad ? Sony ? "Triangle" : "Y" : "C";
        public string PauseName => OnGamepad ? Sony ? "Options" : "Menu" : "Esc";
        public string SelectName => OnGamepad ? Sony ? "Cross" : "A" : "Enter";
        public string BackName => OnGamepad ? Sony ? "Circle" : "B" : "Esc";
        public string DriveName => OnGamepad ? "Left stick" : "W A S D";
        public string TurnName => OnGamepad ? "Right stick" : "Q / E";
    }
}

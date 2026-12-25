using UnityEngine;

namespace FrcRl
{
    /// <summary>Clock, score, robot status and key list, drawn over the game view.</summary>
    public class Hud : MonoBehaviour
    {
        static readonly Color BlueColor = new Color(0.10f, 0.30f, 0.80f), RedColor = new Color(0.80f, 0.12f, 0.12f);
        const float MessageTime = 5f;

        [SerializeField] Field field;
        [SerializeField] KeyboardDriver driver;
        [SerializeField] GenerationPicker generations;
        GUIStyle big, small, text;
        string message = "";
        Color messageColor;
        float messageUntil;

        public void Configure(Field target, KeyboardDriver keyboard, GenerationPicker picker)
        {
            field = target;
            driver = keyboard;
            generations = picker;
        }

        void Start() => field.Match.FoulCalled += (receiver, points, reason) =>
        {
            message = $"+{points} {receiver.ToString().ToLower()}: {reason}";
            messageColor = receiver == Alliance.Blue ? BlueColor : RedColor;
            messageUntil = Time.time + MessageTime;
        };

        void OnGUI()
        {
            if (big == null)
            {
                big = new GUIStyle(GUI.skin.label) { fontSize = 34, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                small = new GUIStyle(GUI.skin.label) { fontSize = 13, alignment = TextAnchor.MiddleCenter };
                text = new GUIStyle(GUI.skin.label) { fontSize = 15 };
            }

            Match match = field.Match;
            float middle = Screen.width * 0.5f;
            int seconds = Mathf.CeilToInt(match.TimeLeft);
            Fill(new Rect(middle - 60f, 12f, 120f, 50f), match.IsEndgame ? new Color(0.75f, 0.45f, 0f) : new Color(0f, 0f, 0f, 0.7f));
            GUI.Label(new Rect(middle - 60f, 12f, 120f, 50f), $"{seconds / 60}:{seconds % 60:00}", big);
            ScorePanel(new Rect(middle - 264f, 12f, 200f, 50f), Alliance.Blue, BlueColor);
            ScorePanel(new Rect(middle + 64f, 12f, 200f, 50f), Alliance.Red, RedColor);

            if (match.Phase == MatchPhase.Finished)
            {
                int blue = match.Total(Alliance.Blue), red = match.Total(Alliance.Red);
                Banner(116f, blue == red ? "Tie" : blue > red ? "Blue wins" : "Red wins", blue == red ? Color.gray : blue > red ? BlueColor : RedColor);
            }
            else if (Time.time < messageUntil) Banner(116f, message, messageColor);

            Robot robot = driver.Robot;
            string held = robot.Held.Count == 0 ? "none" : "";
            foreach (Cargo c in robot.Held) held += (held.Length > 0 ? ", " : "") + c.Alliance.ToString().ToLower();
            string words =
                $"{(driver.Manual ? "Driving" : "Watching")} {robot.name}   {robot.Body.linearVelocity.magnitude:0.0} m/s\n{WhoDrives(robot)}\n" +
                $"Holding  {held}\nHang  {HangStatus(robot)}\n\n" +
                (driver.Manual ? "WASD  drive, relative to the view\nQ / E  turn        H  face the hub\nLeft Shift  hold to intake\n" +
                "Space  shoot upper    F  shoot lower\nX  eject\n" +
                "G  hold to hang, keep holding to go higher\nB  hold for the low rung\n\n" : "The robots are playing by themselves.\nPress M to drive this one yourself.\n\n") +
                "M  take over or hand back    Tab  next robot\nC  change view    R  restart\nT  skip to endgame" +
                (generations.Count > 0 ? "\n1  change who plays blue    2  red\nShift+1 / Shift+2  go back" : "");
            const float Width = 330f;
            float height = text.CalcHeight(new GUIContent(words), Width - 24f);
            Fill(new Rect(12f, 12f, Width, height + 16f), new Color(0f, 0f, 0f, 0.6f));
            GUI.Label(new Rect(24f, 20f, Width - 24f, height), words, text);
        }

        string WhoDrives(Robot robot)
        {
            if (driver.Manual) return "You have control";
            if (robot.PlayedByPolicy) return $"Trained, {generations.Describe(robot.Alliance)}";
            return $"Scripted {robot.Driver.Role.ToString().ToLower()}: {robot.Driver.Activity}";
        }

        string HangStatus(Robot robot)
        {
            Climber c = robot.Climber;
            if (c.State == ClimbState.Climbing) return $"climbing to {Name(c.Goal)}  {c.Progress * 100f:0}%";
            if (c.State == ClimbState.Hanging) return $"on {Name(c.Rung)}, {FieldSpec.Points(c.Rung)} points";
            if (c.State == ClimbState.Aligning) return $"lining up for {Name(c.Goal)}";
            if (!field.Match.IsEndgame) return "opens in the last 30 seconds";
            return c.CanClimb(ClimbCommand.Up) || c.CanClimb(ClimbCommand.Low) ? "ready" : "go to your hangar";
        }

        static string Name(Rung rung) => rung.ToString().ToLower();

        void ScorePanel(Rect area, Alliance alliance, Color color)
        {
            Match m = field.Match;
            Fill(area, color);
            GUI.Label(area, m.Total(alliance).ToString(), big);
            Rect detail = new Rect(area.x, area.yMax, area.width, 22f);
            Fill(detail, new Color(0f, 0f, 0f, 0.6f));
            GUI.Label(detail, $"cargo {m.CargoPoints(alliance)}  hang {m.HangPoints(alliance)}  fouls {m.FoulPoints(alliance)}", small);
            if (generations.Count == 0) return;
            Rect who = new Rect(area.x, detail.yMax, area.width, 22f);
            Fill(who, new Color(0f, 0f, 0f, 0.6f));
            GUI.Label(who, generations.Describe(alliance), small);
        }

        void Banner(float top, string words, Color color)
        {
            Rect area = new Rect(Screen.width * 0.5f - 320f, top, 640f, 34f);
            Fill(area, color);
            GUI.Label(area, words, new GUIStyle(small) { fontSize = 17, fontStyle = FontStyle.Bold });
        }

        static void Fill(Rect area, Color color)
        {
            Color old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(area, Texture2D.whiteTexture);
            GUI.color = old;
        }
    }
}

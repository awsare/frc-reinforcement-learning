using UnityEngine;

namespace FrcRl
{
    /// <summary>Score, robot status and key list, drawn over the game view.</summary>
    public class Hud : MonoBehaviour
    {
        [SerializeField] Field field;
        [SerializeField] KeyboardDriver driver;
        GUIStyle score, text;

        public void Configure(Field target, KeyboardDriver keyboard)
        {
            field = target;
            driver = keyboard;
        }

        void OnGUI()
        {
            if (score == null)
            {
                score = new GUIStyle(GUI.skin.label) { fontSize = 34, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                text = new GUIStyle(GUI.skin.label) { fontSize = 15 };
            }

            float middle = Screen.width * 0.5f;
            ScoreBox(new Rect(middle - 104f, 12f, 100f, 50f), new Color(0.10f, 0.30f, 0.80f), field.Score(Alliance.Blue));
            ScoreBox(new Rect(middle + 4f, 12f, 100f, 50f), new Color(0.80f, 0.12f, 0.12f), field.Score(Alliance.Red));

            Robot robot = driver.Robot;
            string held = robot.Held.Count == 0 ? "none" : "";
            foreach (Cargo c in robot.Held) held += (held.Length > 0 ? ", " : "") + c.Alliance.ToString().ToLower();
            Panel(new Rect(12f, 12f, 330f, 212f),
                $"Speed  {robot.Body.linearVelocity.magnitude:0.0} m/s\nHolding  {held}\n\n" +
                "WASD  drive\nQ / E  turn        H  face the hub\nLeft Shift  hold to intake\n" +
                "Space  shoot upper    F  shoot lower\nX  eject\nC  change view    R  reset field");
        }

        void ScoreBox(Rect area, Color color, int value)
        {
            Fill(area, color);
            GUI.Label(area, value.ToString(), score);
        }

        void Panel(Rect area, string message)
        {
            Fill(area, new Color(0f, 0f, 0f, 0.6f));
            GUI.Label(new Rect(area.x + 12f, area.y + 8f, area.width - 20f, area.height - 12f), message, text);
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

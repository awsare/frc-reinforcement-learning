using UnityEngine;
using UnityEngine.UIElements;

namespace FrcRl.Show
{
    /// <summary>The live scoreboard on the arena's big screens, drawn once and shown on all four.</summary>
    [RequireComponent(typeof(UIDocument))]
    public class BigScreen : MonoBehaviour
    {
        public const int Width = 1536, Height = 576;
        const float NewsTime = 4f;

        [SerializeField] Field field;

        class Side { public VisualElement panel; public Label score, cargo, hang, foul; public int shown = -1; public float pop; }

        readonly Side[] sides = new Side[2];
        VisualElement middle, news;
        Label clock, phase, newsText;
        GameWords words;
        float newsUntil;

        public void Configure(Field target) => field = target;

        void OnEnable()
        {
            words = GameWords.Of(field.Game);
            VisualElement root = GetComponent<UIDocument>().rootVisualElement;
            root.Clear();
            Ui.Prepare(root);
            VisualElement all = Ui.Box(root).Place(0f, 0f, Width, Height).Fill(new Color(0.01f, 0.015f, 0.03f));
            sides[0] = MakeSide(all, "BLUE", Ui.Blue, 0f);
            sides[1] = MakeSide(all, "RED", Ui.Red, Width - 520f);

            middle = Ui.Box(all).Place(520f, 0f, Width - 1040f, 456f);
            middle.style.alignItems = Align.Center;
            middle.style.justifyContent = Justify.Center;
            Ui.Text(middle, words.name.ToUpperInvariant(), 40f, Ui.Dim, true);
            clock = Ui.Text(middle, "2:15", 190f, null, true);
            phase = Ui.Text(middle, "FINALS", 44f, Ui.Amber, true);

            news = Ui.Box(all).Place(0f, 456f, Width, 120f).Fill(new Color(0.05f, 0.07f, 0.12f));
            news.style.alignItems = Align.Center;
            news.style.justifyContent = Justify.Center;
            newsText = Ui.Text(news, "", 58f, null, true, TextAnchor.MiddleCenter);
        }

        Side MakeSide(VisualElement parent, string name, Color color, float left)
        {
            var s = new Side { panel = Ui.Box(parent).Place(left, 0f, 520f, 456f).Fill(color) };
            s.panel.style.alignItems = Align.Center;
            Ui.Text(s.panel, name, 50f, new Color(1f, 1f, 1f, 0.85f), true).style.marginTop = 14f;
            s.score = Ui.Text(s.panel, "0", 236f, Color.white, true, TextAnchor.MiddleCenter);
            s.score.style.height = 262f;
            VisualElement row = Ui.Box(s.panel, true).Place(0f, 352f, 520f, 104f).Fill(new Color(0f, 0f, 0f, 0.38f));
            Label Part(string label)
            {
                VisualElement cell = Ui.Box(row);
                cell.style.flexGrow = 1f;
                cell.style.flexBasis = 0f;
                cell.style.alignItems = Align.Center;
                cell.style.justifyContent = Justify.Center;
                Label value = Ui.Text(cell, "0", 50f, Color.white, true);
                Ui.Text(cell, label, 26f, new Color(1f, 1f, 1f, 0.75f));
                return value;
            }
            s.cargo = Part(words.pieces);
            s.hang = Part("HANG");
            if (field.Game == Game.RapidReact) s.foul = Part("FOULS");
            return s;
        }

        void Start()
        {
            field.CargoScored += (ball, goal) => sides[(int)ball.Alliance].pop = 1f;
            field.Match.FoulCalled += (receiver, points, reason) => News($"FOUL   +{points} {receiver.ToString().ToUpper()}", Ui.Of(receiver));
            field.WasReset += () => newsUntil = 0f;
        }

        public void News(string words, Color color)
        {
            newsText.text = words;
            news.style.backgroundColor = Color.Lerp(color, Color.black, 0.25f);
            newsUntil = Time.time + NewsTime;
        }

        void Update()
        {
            Match m = field.Match;
            foreach (Alliance a in new[] { Alliance.Blue, Alliance.Red })
            {
                Side s = sides[(int)a];
                int total = m.Total(a);
                if (total != s.shown)
                {
                    s.score.text = total.ToString();
                    s.shown = total;
                    s.pop = 1f;
                }
                s.cargo.text = m.CargoPoints(a).ToString();
                s.hang.text = m.HangPoints(a).ToString();
                if (s.foul != null) s.foul.text = m.FoulPoints(a).ToString();
                s.pop = Mathf.MoveTowards(s.pop, 0f, Time.deltaTime * 2.5f);
                s.score.style.scale = new Scale(Vector3.one * (1f + 0.12f * s.pop));
                s.panel.style.backgroundColor = Color.Lerp(Ui.Of(a), Color.white, 0.45f * s.pop * s.pop);
            }
            clock.text = Ui.Clock(m.TimeLeft);
            clock.style.color = m.IsEndgame && (m.TimeLeft > 10f || Mathf.Repeat(Time.time, 0.5f) < 0.3f) ? Ui.Amber : Ui.Ink;
            phase.text = m.Phase != MatchPhase.Playing ? "MATCH OVER" : m.IsEndgame ? "ENDGAME" : "FINALS";

            if (m.Phase == MatchPhase.Finished)
            {
                int blue = m.Total(Alliance.Blue), red = m.Total(Alliance.Red);
                newsText.text = blue == red ? "TIE" : blue > red ? "BLUE ALLIANCE WINS" : "RED ALLIANCE WINS";
                news.style.backgroundColor = blue == red ? Color.gray : Ui.Of(blue > red ? Alliance.Blue : Alliance.Red);
            }
            else if (Time.time > newsUntil)
            {
                newsText.text = m.IsEndgame ? words.screenEndgame : words.screen;
                news.style.backgroundColor = new Color(0.05f, 0.07f, 0.12f);
            }
        }
    }
}

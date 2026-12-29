using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace FrcRl.Show
{
    /// <summary>
    /// The scoreboard hanging from the top of the screen: a pod per alliance, the clock between them, and
    /// under each score a tag per robot with the balls it holds or the points it is hanging for.
    /// </summary>
    class ScoreBar : VisualElement
    {
        class Pod { public Plate plate; public Label score, people; public VisualElement tags; public Plate amp; public BallSlot[] banked; public Label loud; public int shown = -1; public float pop; public readonly List<Tag> robots = new List<Tag>(); }
        class Tag { public Robot robot; public Plate plate; public BallSlot[] slots; public Label points; }

        const float Width = 860f, Middle = 236f, Side = 238f, High = 124f, Low = 100f, Hidden = 22f;

        readonly Field field;
        readonly Pod[] pods = new Pod[2];
        readonly Plate center, bar;
        readonly Label clock, phase;
        float leaning;

        public ScoreBar(Field target)
        {
            field = target;
            pickingMode = PickingMode.Ignore;
            style.width = Width;
            style.height = 170f;
            pods[0] = MakePod((Width - Middle) * 0.5f - Side + 26f, true);
            pods[1] = MakePod((Width + Middle) * 0.5f - 26f, false);
            center = new Plate { Corner = 18f }.Lean(-26f, 26f);
            Add(center.Place((Width - Middle) * 0.5f - 13f, -Hidden, Middle + 26f, High + Hidden));
            clock = Ui.Text(center, "2:15", 74f, Color.white, false, TextAnchor.MiddleCenter).Use(Ui.Face.BoldItalic).Place(0f, Hidden - 4f, right: 0f, height: 88f);
            phase = Ui.Text(center, "TELEOP", 21f, Ui.Sky, true, TextAnchor.MiddleCenter).Place(0f, Hidden + 76f, right: 0f, height: 26f);
            phase.style.letterSpacing = 6f;
            var track = new Plate { Corner = 2f }.Paint(new Color(1f, 1f, 1f, 0.14f), new Color(1f, 1f, 1f, 0.14f));
            center.Add(track.Place(46f, Hidden + 108f, right: 46f, height: 5f));
            bar = new Plate { Corner = 2f };
            track.Add(bar.Place(0f, 0f, height: 5f));
        }

        Pod MakePod(float left, bool blue)
        {
            var p = new Pod { plate = new Plate { Corner = 16f }.Lean(blue ? -30f : 0f, blue ? 0f : 30f) };
            Add(p.plate.Place(left, -Hidden, Side, Low + Hidden));
            p.score = Ui.Text(p.plate, "0", 82f, Color.white, false, TextAnchor.MiddleCenter).Use(Ui.Face.BlackItalic).Shadow(8f).Place(blue ? 14f : 20f, Hidden - 4f, Side - 34f, Low);
            p.tags = Ui.Box(this, true).Place(left + (blue ? 24f : 18f), Low + 10f, Side - 42f, 30f);
            p.tags.style.justifyContent = Justify.Center;
            p.people = Ui.Text(this, "", 21f, Color.white, true, TextAnchor.MiddleCenter).Shadow(6f).Place(left - 60f, Low + 40f, Side + 120f, 28f);
            p.people.enableRichText = false;
            return p;
        }

        /// <summary>Lists the people on each side under its robots.</summary>
        public void NameRobots(Dictionary<Robot, string> names)
        {
            for (int i = 0; i < 2; i++) pods[i].people.text = string.Join("   ", names.Where(n => n.Key.Alliance == (Alliance)i).OrderBy(n => n.Key.Index).Select(n => n.Value));
        }

        public void Update(Robot player)
        {
            Match m = field.Match;
            float dt = Time.deltaTime;
            leaning = Mathf.MoveTowards(leaning, Mathf.Clamp(m.Total(Alliance.Blue) - m.Total(Alliance.Red), -1, 1), dt * 4f);
            for (int i = 0; i < 2; i++)
            {
                Pod p = pods[i];
                var side = (Alliance)i;
                int total = m.Total(side);
                if (total != p.shown)
                {
                    if (p.shown >= 0) p.pop = 1f;
                    p.shown = total;
                    p.score.text = total.ToString();
                }
                p.pop = Mathf.MoveTowards(p.pop, 0f, dt * 2.6f);
                p.score.style.scale = new Scale(Vector3.one * (1f + 0.22f * p.pop * p.pop));
                float ahead = Mathf.Clamp01(i == 0 ? leaning : -leaning), flash = p.pop * p.pop * 0.55f;
                Color c = Ui.Of(side), bright = Color.Lerp(c, Color.white, 0.18f + flash), dark = Color.Lerp(Color.Lerp(c, Color.black, 0.45f), Color.white, flash * 0.6f);
                p.plate.Paint(bright, dark, Color.Lerp(c, Color.white, 0.45f + 0.35f * ahead), new Color(c.r, c.g, c.b, 0.35f + 0.65f * Mathf.Max(ahead, p.pop)));
                ShowTags(p, side, player);
            }
            bool end = m.IsEndgame, last = end && m.TimeLeft <= 10f, on = !last || Mathf.Repeat(Time.time, 0.5f) < 0.3f;
            Color rim = end ? Ui.Amber : new Color(0.55f, 0.78f, 1f);
            center.Paint(end && on ? new Color(0.42f, 0.20f, 0.01f, 0.97f) : new Color(0.10f, 0.15f, 0.30f, 0.97f), new Color(0.02f, 0.03f, 0.08f, 0.97f), new Color(rim.r, rim.g, rim.b, 0.85f), new Color(rim.r, rim.g, rim.b, end ? 0.8f : 0.4f));
            clock.text = Ui.Clock(m.TimeLeft);
            clock.style.color = end && on ? new Color(1f, 0.86f, 0.55f) : Color.white;
            phase.text = m.Phase != MatchPhase.Playing ? "MATCH OVER" : end ? "ENDGAME" : "TELEOP";
            phase.style.color = end ? Ui.Amber : Ui.Sky;
            bar.style.width = Length.Percent(Mathf.Clamp(100f * m.TimeLeft / m.Length, 0f, 100f));
            bar.Paint(rim, rim);
        }

        /// <summary>In Crescendo a tag beside the robots shows the notes in the amp, or how long the speaker stays loud.</summary>
        void AddAmp(Pod pod)
        {
            pod.amp = new Plate { Corner = 7f };
            pod.amp.style.flexDirection = FlexDirection.Row;
            pod.amp.style.alignItems = Align.Center;
            pod.amp.style.justifyContent = Justify.Center;
            pod.amp.style.width = 92f;
            pod.amp.style.height = 27f;
            pod.amp.style.marginLeft = 6f;
            pod.tags.Add(pod.amp);
            pod.loud = Ui.Text(pod.amp, "AMP", 18f, Ui.Dim, true, TextAnchor.MiddleCenter);
            pod.banked = new BallSlot[CrescendoSpec.NotesToAmplify];
            for (int i = 0; i < pod.banked.Length; i++)
            {
                pod.amp.Add(pod.banked[i] = new BallSlot(13f, field.Game));
                pod.banked[i].style.marginLeft = 4f;
            }
        }

        void ShowAmp(Pod pod, Alliance side)
        {
            CrescendoGoals.Amplifier amp = field.Speakers.AmplifierOf(side);
            bool loud = amp.timeLeft > 0f;
            for (int i = 0; i < pod.banked.Length; i++)
            {
                Ui.Show(pod.banked[i], !loud);
                pod.banked[i].Set(i < amp.banked ? side : (Alliance?)null);
            }
            pod.loud.text = loud ? $"x{amp.notesLeft}  {Mathf.CeilToInt(amp.timeLeft)}s" : "AMP";
            pod.loud.style.color = loud ? new Color(0.12f, 0.06f, 0f) : Ui.Dim;
            if (loud) pod.amp.Paint(new Color(1f, 0.80f, 0.30f), new Color(0.95f, 0.55f, 0.05f), Color.white, new Color(1f, 0.6f, 0.1f, 0.8f));
            else pod.amp.Paint(Ui.PanelTop, Ui.Panel, new Color(1f, 1f, 1f, 0.22f));
        }

        void ShowTags(Pod pod, Alliance side, Robot player)
        {
            int count = field.Robots.Count(r => r != null && r.Alliance == side);
            if (count != pod.robots.Count)
            {
                pod.tags.Clear();
                pod.robots.Clear();
                int capacity = field.Robots[0].Spec.capacity;
                foreach (Robot r in field.Robots.Where(r => r.Alliance == side))
                {
                    var t = new Tag { robot = r, plate = new Plate { Corner = 7f, Slant = side == Alliance.Blue ? -7f : 7f }, slots = new BallSlot[capacity] };
                    pod.tags.Add(t.plate);
                    t.plate.style.flexDirection = FlexDirection.Row;
                    t.plate.style.alignItems = Align.Center;
                    t.plate.style.justifyContent = Justify.Center;
                    t.plate.style.width = capacity > 1 ? 58f : 44f;
                    t.plate.style.height = 27f;
                    t.plate.style.marginLeft = t.plate.style.marginRight = 2f;
                    for (int i = 0; i < capacity; i++)
                    {
                        t.plate.Add(t.slots[i] = new BallSlot(capacity > 1 ? 14f : 18f, field.Game));
                        if (i > 0) t.slots[i].style.marginLeft = 6f;
                    }
                    t.points = Ui.Text(t.plate, "", 21f, new Color(0.12f, 0.06f, 0f), false, TextAnchor.MiddleCenter).Use(Ui.Face.BlackItalic);
                    pod.robots.Add(t);
                }
                if (field.Speakers) AddAmp(pod);
            }
            if (field.Speakers) ShowAmp(pod, side);
            foreach (Tag t in pod.robots)
            {
                Climber climb = t.robot.Climber;
                bool up = climb.OffFloor;
                Color rim = t.robot == player ? Color.white : new Color(1f, 1f, 1f, 0.22f);
                if (up) t.plate.Paint(new Color(1f, 0.80f, 0.30f), new Color(0.95f, 0.55f, 0.05f), rim, new Color(1f, 0.6f, 0.1f, 0.5f));
                else t.plate.Paint(Ui.PanelTop, Ui.Panel, rim);
                for (int i = 0; i < t.slots.Length; i++)
                {
                    Ui.Show(t.slots[i], !up);
                    t.slots[i].Set(i < t.robot.Held.Count ? t.robot.Held[i].Alliance : (Alliance?)null);
                }
                Ui.Show(t.points, up);
                if (up) t.points.text = FieldSpec.Points(climb.Rung) > 0 ? "+" + FieldSpec.Points(climb.Rung) : "UP";
            }
        }
    }
}

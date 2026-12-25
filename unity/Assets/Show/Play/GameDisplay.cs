using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace FrcRl.Show
{
    /// <summary>What the player sees over the game: score, clock, robot status, map, captions and hints.</summary>
    public class GameDisplay
    {
        readonly Field field;
        readonly VisualElement root, message, card, climbBar, climbFill, captionBox, fade, hints;
        readonly VisualElement[] slots = new VisualElement[2];
        readonly Label[] scores = new Label[2];
        readonly Label clock, phase, messageText, nickname, status, climbText, caption, count, countNote;
        readonly VisualElement clockBox;
        readonly List<(Label label, float born, float x)> pops = new List<(Label, float, float)>();
        readonly FieldMap map;
        float messageUntil, countUntil;

        public VisualElement Root => root;

        public GameDisplay(VisualElement parent, Field target)
        {
            field = target;
            root = Ui.Box(parent).Place(0f, 0f, right: 0f, bottom: 0f);

            // Score and clock.
            VisualElement top = Ui.Box(root, true).Place(0f, 26f, right: 0f);
            top.style.justifyContent = Justify.Center;
            scores[0] = Score(top, Ui.Blue);
            clockBox = Ui.Box(top).Fill(Ui.Panel);
            clockBox.style.width = 210f;
            clockBox.style.alignItems = Align.Center;
            clockBox.style.justifyContent = Justify.Center;
            clock = Ui.Text(clockBox, "2:15", 58f, null, true);
            phase = Ui.Text(clockBox, "TELEOP", 18f, Ui.Dim, true);
            scores[1] = Score(top, Ui.Red);

            message = Ui.Box(root, true).Place(0f, 148f, right: 0f);
            message.style.justifyContent = Justify.Center;
            messageText = Ui.Text(message, "", 28f, Color.white, true, TextAnchor.MiddleCenter).Pad(28f, 9f);

            // Robot card.
            card = Ui.Box(root).Place(36f, bottom: 36f, width: 380f).Fill(Ui.Panel, 10f).Pad(22f, 16f);
            VisualElement line = Ui.Box(card, true);
            line.style.justifyContent = Justify.SpaceBetween;
            line.style.alignItems = Align.Center;
            nickname = Ui.Text(line, "", 34f, null, true);
            VisualElement held = Ui.Box(line, true);
            for (int i = 0; i < 2; i++)
            {
                slots[i] = Ui.Box(held).Fill(Color.clear, 17f).Border(Ui.Line, 3f);
                slots[i].style.width = slots[i].style.height = 34f;
                slots[i].style.marginLeft = 10f;
            }
            status = Ui.Text(card, "", 22f, Ui.Dim);
            status.style.marginTop = 6f;
            climbBar = Ui.Box(card).Fill(new Color(1f, 1f, 1f, 0.14f), 5f);
            climbBar.style.height = 10f;
            climbBar.style.marginTop = 10f;
            climbFill = Ui.Box(climbBar).Fill(Ui.Amber, 5f);
            climbFill.style.height = 10f;
            climbText = Ui.Text(card, "", 18f, Ui.Amber);
            climbText.style.marginTop = 4f;

            map = new FieldMap(field);
            root.Add(map.Place(right: 36f, bottom: 36f, width: 372f, height: 196f));
            map.Fill(Ui.Panel, 10f);

            captionBox = Ui.Box(root, true).Place(0f, bottom: 92f, right: 0f);
            captionBox.style.justifyContent = Justify.Center;
            caption = Ui.Text(captionBox, "", 27f, null, false, TextAnchor.MiddleCenter).Fill(new Color(0f, 0f, 0f, 0.62f), 6f).Pad(18f, 7f);
            hints = Ui.Box(root, true).Place(0f, bottom: 34f, right: 0f);
            hints.style.justifyContent = Justify.Center;

            VisualElement middle = Ui.Box(root).Place(0f, 0f, right: 0f, bottom: 0f);
            middle.style.alignItems = Align.Center;
            middle.style.justifyContent = Justify.Center;
            count = Ui.Text(middle, "", 260f, null, true, TextAnchor.MiddleCenter);
            count.style.textShadow = new TextShadow { offset = new Vector2(0f, 6f), blurRadius = 24f, color = new Color(0f, 0f, 0f, 0.8f) };
            countNote = Ui.Text(middle, "", 40f, Ui.Ink, true, TextAnchor.MiddleCenter);
            countNote.style.textShadow = count.style.textShadow;

            fade = Ui.Box(parent).Place(0f, 0f, right: 0f, bottom: 0f).Fill(Color.black);
            fade.style.opacity = 0f;
        }

        static Label Score(VisualElement parent, Color color)
        {
            Label t = Ui.Text(parent, "0", 62f, Color.white, true, TextAnchor.MiddleCenter).Fill(color);
            t.style.width = 190f;
            t.style.height = 96f;
            return t;
        }

        public void Fade(float amount) => fade.style.opacity = amount;

        public void Message(string words, Color color, float seconds = 3.2f)
        {
            messageText.text = words;
            messageText.Fill(Color.Lerp(color, Color.black, 0.15f), 6f);
            messageUntil = Time.time + seconds;
        }

        public void Count(string words, string note = "", float seconds = 1f)
        {
            count.text = words;
            countNote.text = note;
            countUntil = Time.unscaledTime + seconds;
        }

        /// <summary>Floating points for something the player did.</summary>
        public void Pop(string words, Color color)
        {
            Label l = Ui.Text(root, words, 56f, color, true, TextAnchor.MiddleCenter);
            l.style.textShadow = new TextShadow { offset = new Vector2(0f, 3f), blurRadius = 10f, color = new Color(0f, 0f, 0f, 0.8f) };
            pops.Add((l, Time.time, 960f + Random.Range(-60f, 60f)));
        }

        /// <summary>Short list of what the controls do right now, as (control, action) pairs.</summary>
        public void Hints(params string[] pairs)
        {
            string key = string.Join("|", pairs);
            if ((string)hints.userData == key) return;
            hints.userData = key;
            hints.Clear();
            for (int i = 0; i + 1 < pairs.Length; i += 2)
            {
                Label b = Ui.Text(hints, pairs[i], 19f, Color.black, true, TextAnchor.MiddleCenter).Fill(new Color(0.94f, 0.95f, 1f, 0.92f), 6f).Pad(10f, 3f);
                b.style.marginLeft = 22f;
                Ui.Text(hints, pairs[i + 1], 20f, Ui.Ink).style.marginLeft = 8f;
            }
        }

        public void Update(Robot player, bool driving, Controls c, Announcer announcer)
        {
            Match m = field.Match;
            scores[0].text = m.Total(Alliance.Blue).ToString();
            scores[1].text = m.Total(Alliance.Red).ToString();
            clock.text = Ui.Clock(m.TimeLeft);
            bool end = m.IsEndgame;
            clockBox.style.backgroundColor = end && (m.TimeLeft > 10f || Mathf.Repeat(Time.time, 0.5f) < 0.3f) ? new Color(0.75f, 0.40f, 0.02f, 0.95f) : Ui.Panel;
            phase.text = m.Phase != MatchPhase.Playing ? "MATCH OVER" : end ? "ENDGAME" : "TELEOP";
            Ui.Show(message, Time.time < messageUntil);
            if (Time.unscaledTime > countUntil) count.text = countNote.text = "";
            Ui.Show(captionBox, PlayOptions.Captions && announcer.Speaking && announcer.Caption.Length > 0);
            caption.text = announcer.Caption;
            Ui.Show(map, PlayOptions.Map);
            map.Player = player;
            map.MarkDirtyRepaint();

            Ui.Show(card, player != null);
            if (player != null) ShowRobot(player, driving, c);
            for (int i = pops.Count - 1; i >= 0; i--)
            {
                var (label, born, x) = pops[i];
                float age = (Time.time - born) / 1.3f;
                if (age >= 1f) { label.RemoveFromHierarchy(); pops.RemoveAt(i); continue; }
                label.Place(x - 100f, 610f - 130f * Mathf.Sqrt(age), 200f);
                label.style.opacity = 1f - age * age;
            }
        }

        void ShowRobot(Robot r, bool driving, Controls c)
        {
            nickname.text = r.GetComponent<RobotLook>().Nickname;
            nickname.style.color = Color.Lerp(Ui.Of(r.Alliance), Color.white, 0.45f);
            for (int i = 0; i < 2; i++)
            {
                bool full = i < r.Held.Count;
                slots[i].style.backgroundColor = full ? Ui.Of(r.Held[i].Alliance) : Color.clear;
                slots[i].Border(full ? Color.white : Ui.Line, 3f);
            }
            Climber climb = r.Climber;
            bool climbing = climb.State != ClimbState.Idle;
            Ui.Show(climbBar, climbing);
            Ui.Show(climbText, climbing);
            if (climbing)
            {
                climbFill.style.width = Length.Percent(100f * (climb.State == ClimbState.Climbing ? climb.Progress : climb.State == ClimbState.Hanging ? 1f : 0f));
                climbText.text = climb.State == ClimbState.Aligning ? $"Lining up for {climb.Goal.ToString().ToLower()}" : climb.State == ClimbState.Climbing ? $"Climbing to {climb.Goal.ToString().ToLower()}" : $"On {climb.Rung.ToString().ToLower()}, {FieldSpec.Points(climb.Rung)} points";
            }

            Vector3 hub = r.transform.position - field.Hub.transform.position;
            float distance = new Vector2(hub.x, hub.z).magnitude;
            bool ready = r.GetComponent<RobotLook>().OnTarget;
            bool canHang = climb.CanClimb(ClimbCommand.Up) || climb.CanClimb(ClimbCommand.Low);
            status.text = climb.OffFloor ? "Off the floor" : !field.Match.RobotsEnabled ? "Disabled" : canHang ? "In the hangar, ready to climb" : r.Held.Count == 0 ? "Collect cargo" : ready ? $"On target from {distance:0.0} m" : $"{distance:0.0} m from the hub";
            status.style.color = ready && r.Held.Count > 0 && !climb.OffFloor ? Ui.Green : canHang ? Ui.Amber : Ui.Dim;
            if (!driving) return;
            if (climb.State == ClimbState.Hanging) { if (climb.CanClimb(ClimbCommand.Up)) Hints(c.ClimbName, "keep climbing"); else Hints(); }
            else if (climb.State == ClimbState.Climbing) Hints(c.ClimbName, "hold to go higher");
            else if (canHang) Hints(c.ClimbName, "hold to climb", c.LowClimbName, "hold for the low rung");
            else if (r.Held.Count == 0) Hints(c.IntakeName, "hold to collect");
            else if (r.Held.Count < r.Spec.capacity) Hints(c.AimName, "hold to aim", c.UpperName, "shoot", c.IntakeName, "collect");
            else Hints(c.AimName, "hold to aim", c.UpperName, "shoot");
        }

        /// <summary>Small overhead map with blue on the left.</summary>
        class FieldMap : VisualElement
        {
            readonly Field field;
            public Robot Player;

            public FieldMap(Field target)
            {
                field = target;
                pickingMode = PickingMode.Ignore;
                generateVisualContent += Draw;
            }

            void Draw(MeshGenerationContext context)
            {
                Painter2D p = context.painter2D;
                Rect area = contentRect;
                float scale = Mathf.Min((area.width - 20f) / (2f * FieldSpec.HalfLength), (area.height - 20f) / (2f * FieldSpec.HalfWidth));
                Vector2 At(Vector3 world)
                {
                    Vector3 l = field.transform.InverseTransformPoint(world);
                    return area.center + new Vector2(l.x, -l.z) * scale;
                }
                void Dot(Vector2 at, float radius, Color fill)
                {
                    p.fillColor = fill;
                    p.BeginPath();
                    p.Arc(at, radius, 0f, 360f);
                    p.Fill();
                }
                Vector2 half = new Vector2(FieldSpec.HalfLength, FieldSpec.HalfWidth) * scale;
                p.lineWidth = 2f;
                p.strokeColor = new Color(1f, 1f, 1f, 0.35f);
                p.BeginPath();
                p.MoveTo(area.center - half);
                p.LineTo(area.center + new Vector2(half.x, -half.y));
                p.LineTo(area.center + half);
                p.LineTo(area.center + new Vector2(-half.x, half.y));
                p.ClosePath();
                p.Stroke();
                Dot(area.center, FieldSpec.UpperRimRadius * scale * 1.3f, new Color(1f, 1f, 1f, 0.30f));

                foreach (Cargo c in field.Cargo)
                    if (c.State == CargoState.Free) Dot(At(c.transform.position), 3.6f, Color.Lerp(Ui.Of(c.Alliance), Color.white, 0.25f));
                foreach (Robot r in field.Robots)
                {
                    Vector2 at = At(r.transform.position);
                    Vector3 f = r.transform.forward;
                    Vector2 ahead = new Vector2(f.x, -f.z).normalized * 9f, side = new Vector2(-ahead.y, ahead.x);
                    p.fillColor = Ui.Of(r.Alliance);
                    p.BeginPath();
                    p.MoveTo(at + ahead * 1.35f);
                    p.LineTo(at + side - ahead * 0.8f);
                    p.LineTo(at - side - ahead * 0.8f);
                    p.ClosePath();
                    p.Fill();
                    if (r != Player) continue;
                    p.strokeColor = Color.white;
                    p.lineWidth = 2.5f;
                    p.Stroke();
                }
            }
        }
    }
}

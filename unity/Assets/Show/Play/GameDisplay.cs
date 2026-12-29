using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace FrcRl.Show
{
    /// <summary>What the player sees over the game: score, clock, robot status, map, captions and hints.</summary>
    public class GameDisplay
    {
        readonly Field field;
        readonly VisualElement root, climbBar, climbFill, captionBox, fade, hints;
        readonly BallSlot[] slots;
        readonly GameWords words;
        readonly Label messageText, nickname, number, status, climbText, caption, count, countNote;
        readonly ScoreBar score;
        readonly Plate message, card, stripe, caption_;
        readonly List<(Label label, float born, float x)> pops = new List<(Label, float, float)>();
        readonly FieldMap map;
        readonly CheckDial dial;
        float messageFrom, messageUntil, countFrom, countUntil;

        public VisualElement Root => root;
        /// <summary>The big words in the middle right now, such as "3".</summary>
        public static string Counting { get; private set; } = "";

        public GameDisplay(VisualElement parent, Field target)
        {
            field = target;
            words = GameWords.Of(field.Game);
            root = Ui.Box(parent).Place(0f, 0f, right: 0f, bottom: 0f);

            root.Add(new Shade(new Color(0.01f, 0.02f, 0.06f, 0.55f), new Color(0.01f, 0.02f, 0.06f, 0f), true).Place(0f, 0f, right: 0f, height: 230f));
            var top = Ui.Box(root).Place(0f, 0f, right: 0f);
            top.style.alignItems = Align.Center;
            top.Add(score = new ScoreBar(field));

            VisualElement news = Ui.Box(root).Place(0f, 188f, right: 0f);
            news.style.alignItems = Align.Center;
            message = new Plate { Corner = 8f, Slant = 18f }.Pad(52f, 6f);
            news.Add(message);
            messageText = Ui.Text(message, "", 32f, Color.white, false, TextAnchor.MiddleCenter).Use(Ui.Face.BoldItalic);

            // Robot card.
            card = new Plate { Corner = 14f }.Lean(0f, 34f).Paint(Ui.PanelTop, Ui.Panel, new Color(0.55f, 0.75f, 1f, 0.35f));
            root.Add(card.Place(40f, bottom: 40f, width: 452f));
            card.style.paddingLeft = 40f;
            card.style.paddingRight = 54f;
            card.style.paddingTop = 10f;
            card.style.paddingBottom = 14f;
            stripe = new Plate { Corner = 5f };
            card.Add(stripe.Place(14f, 14f, 10f, bottom: 14f));
            VisualElement line = Ui.Box(card, true);
            line.style.justifyContent = Justify.SpaceBetween;
            line.style.alignItems = Align.Center;
            VisualElement who = Ui.Box(line, true);
            who.style.alignItems = Align.FlexEnd;
            nickname = Ui.Text(who, "", 46f, Color.white).Use(Ui.Face.BlackItalic);
            number = Ui.Text(who, "", 24f, Ui.Dim, true);
            number.style.marginLeft = 12f;
            number.style.marginBottom = 7f;
            VisualElement held = Ui.Box(line, true);
            slots = new BallSlot[field.Robots[0].Spec.capacity];
            for (int i = 0; i < slots.Length; i++)
            {
                held.Add(slots[i] = new BallSlot(42f, field.Game));
                slots[i].style.marginLeft = 12f;
            }
            status = Ui.Text(card, "", 24f, Ui.Dim, true);
            climbBar = new Plate { Corner = 4f, Slant = 5f }.Paint(new Color(1f, 1f, 1f, 0.16f), new Color(1f, 1f, 1f, 0.16f));
            card.Add(climbBar);
            climbBar.style.height = 13f;
            climbBar.style.marginTop = 8f;
            climbFill = new Plate { Corner = 4f, Slant = 5f }.Paint(new Color(1f, 0.85f, 0.35f), new Color(1f, 0.55f, 0.05f), default, new Color(1f, 0.6f, 0.1f, 0.6f));
            climbBar.Add(climbFill);
            climbFill.style.height = 13f;
            climbText = Ui.Text(card, "", 20f, Ui.Amber, true);
            climbText.style.marginTop = 4f;

            map = new FieldMap(field);
            var mapPlate = new Plate { Corner = 14f }.Lean(34f, 0f).Paint(Ui.PanelTop, Ui.Panel, new Color(0.55f, 0.75f, 1f, 0.35f));
            root.Add(mapPlate.Place(right: 40f, bottom: 40f, width: 420f, height: 200f));
            mapPlate.Add(map.Place(34f, 0f, right: 0f, bottom: 0f));

            captionBox = Ui.Box(root, true).Place(0f, bottom: 104f, right: 0f);
            captionBox.style.justifyContent = Justify.Center;
            caption_ = new Plate { Corner = 8f }.Paint(new Color(0.01f, 0.02f, 0.05f, 0.66f), new Color(0.01f, 0.02f, 0.05f, 0.66f)).Pad(24f, 5f);
            captionBox.Add(caption_);
            caption = Ui.Text(caption_, "", 27f, null, false, TextAnchor.MiddleCenter).Use(Ui.Face.SemiBold);
            hints = Ui.Box(root, true).Place(0f, bottom: 44f, right: 0f);
            hints.style.justifyContent = Justify.Center;
            hints.style.alignItems = Align.Center;

            VisualElement ring = Ui.Box(root).Place(0f, 430f, right: 0f);
            ring.style.alignItems = Align.Center;
            ring.Add(dial = new CheckDial());

            VisualElement middle = Ui.Box(root).Place(0f, 0f, right: 0f, bottom: 0f);
            middle.style.alignItems = Align.Center;
            middle.style.justifyContent = Justify.Center;
            count = Ui.Text(middle, "", 330f, Color.white, false, TextAnchor.MiddleCenter).Use(Ui.Face.BlackItalic);
            count.style.textShadow = new TextShadow { offset = new Vector2(0f, 6f), blurRadius = 24f, color = new Color(0f, 0f, 0f, 0.8f) };
            countNote = Ui.Text(middle, "", 44f, Ui.Ink, false, TextAnchor.MiddleCenter).Use(Ui.Face.BoldItalic);
            countNote.style.textShadow = count.style.textShadow;

            fade = Ui.Box(parent).Place(0f, 0f, right: 0f, bottom: 0f).Fill(Color.black);
            fade.style.opacity = 0f;
        }

        /// <summary>Who drives which robot in an online match, for the scoreboard and the map.</summary>
        public void NameRobots(Dictionary<Robot, string> names)
        {
            score.NameRobots(names);
            map.NameRobots(names);
        }

        public void Fade(float amount) => fade.style.opacity = amount;

        public void Message(string words, Color color, float seconds = 3.2f)
        {
            messageText.text = words.ToUpperInvariant();
            message.Paint(Color.Lerp(color, Color.white, 0.12f), Color.Lerp(color, Color.black, 0.35f), Color.Lerp(color, Color.white, 0.55f), new Color(color.r, color.g, color.b, 0.7f));
            messageFrom = Time.time;
            messageUntil = Time.time + seconds;
        }

        public void Count(string words, string note = "", float seconds = 1f)
        {
            count.text = Counting = words;
            countNote.text = note;
            countFrom = Time.unscaledTime;
            countUntil = countFrom + seconds;
        }

        /// <summary>Floating points for something the player did.</summary>
        public void Pop(string words, Color color)
        {
            Label l = Ui.Text(root, words, 68f, color, false, TextAnchor.MiddleCenter).Use(Ui.Face.BlackItalic);
            l.style.textShadow = new TextShadow { offset = new Vector2(0f, 3f), blurRadius = 10f, color = new Color(0f, 0f, 0f, 0.8f) };
            pops.Add((l, Time.time, 960f + Random.Range(-60f, 60f)));
        }

        /// <summary>Shows the player's skill checks. Says when one starts and when it is over.</summary>
        internal CheckDial.News FollowChecks(Robot player, Controls c) => dial.Follow(player ? player.Climber : null, c.PressName, field.Match.RobotsEnabled);

        /// <summary>Short list of what the controls do right now, as (control, action) pairs.</summary>
        public void Hints(params string[] pairs)
        {
            Ui.Keys(hints, pairs);
        }

        public void Update(Robot player, bool driving, Controls c, Announcer announcer)
        {
            score.Update(player);
            bool telling = Time.time < messageUntil;
            Ui.Show(message, telling);
            if (telling)
            {
                float arrive = Mathf.Clamp01((Time.time - messageFrom) / 0.16f), leave = Mathf.Clamp01((messageUntil - Time.time) / 0.2f);
                message.style.scale = new Scale(new Vector3(0.6f + 0.4f * Mathf.SmoothStep(0f, 1f, arrive), 1f, 1f));
                message.style.opacity = arrive * leave;
            }
            if (Time.unscaledTime > countUntil) count.text = countNote.text = Counting = "";
            else
            {
                float age = Time.unscaledTime - countFrom;
                count.style.scale = new Scale(Vector3.one * (1f + 0.7f * Mathf.Pow(1f - Mathf.Clamp01(age / 0.22f), 2f)));
                count.style.opacity = Mathf.Clamp01(age / 0.08f) * Mathf.Clamp01((countUntil - Time.unscaledTime) / 0.18f);
            }
            Ui.Show(captionBox, PlayOptions.Captions && announcer.Speaking && announcer.Caption.Length > 0);
            caption.text = announcer.Caption;
            Ui.Show(map.parent, PlayOptions.Map);
            map.Player = player;
            map.MarkDirtyRepaint();
            map.Follow();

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
            var look = r.GetComponent<RobotLook>();
            nickname.text = look.Nickname.ToUpperInvariant();
            number.text = look.Number;
            Color side = Ui.Of(r.Alliance);
            stripe.Paint(Color.Lerp(side, Color.white, 0.25f), side, default, new Color(side.r, side.g, side.b, 0.8f));
            for (int i = 0; i < slots.Length; i++) slots[i].Set(i < r.Held.Count ? r.Held[i].Alliance : (Alliance?)null);
            Climber climb = r.Climber;
            bool climbing = climb.State != ClimbState.Idle;
            Ui.Show(climbBar, climbing);
            Ui.Show(climbText, climbing);
            if (climbing)
            {
                climbFill.style.width = Length.Percent(100f * (climb.State == ClimbState.Climbing ? climb.Progress : climb.State == ClimbState.Hanging ? 1f : 0f));
                climbText.text = climb.State == ClimbState.Aligning ? $"Lining up for {NameOf(climb.Goal)}" : climb.State == ClimbState.Climbing ? $"Climbing to {NameOf(climb.Goal)}" : $"On {NameOf(climb.Rung)}, {FieldSpec.Points(climb.Rung)} points";
            }

            Vector3 goal = r.transform.position - field.Goals.Target(Goal.Upper, r.Alliance);
            float distance = new Vector2(goal.x, goal.z).magnitude;
            bool amp = field.Speakers && field.Speakers.IsAtAmp(r) && !field.Speakers.IsLoud(r.Alliance);
            bool ready = look.OnTarget;
            bool canHang = climb.CanClimb(ClimbCommand.Up) || climb.CanClimb(ClimbCommand.Low);
            status.text = climb.OffFloor ? "Off the floor" : !field.Match.RobotsEnabled ? "Disabled" : canHang ? words.ready : r.Held.Count == 0 ? IsAtTheirs(r) ? r.Alliance == Alliance.Blue ? "That note is for red" : "That note is for blue" : words.collect : amp ? "At the amp" : ready ? $"On target from {distance:0.0} m" : $"{distance:0.0} m {words.from}";
            status.style.color = ready && r.Held.Count > 0 && !climb.OffFloor ? Ui.Green : canHang ? Ui.Amber : Ui.Dim;
            bool locked = ready && r.Held.Count > 0 && !climb.OffFloor;
            card.Paint(Ui.PanelTop, Ui.Panel, locked ? new Color(0.35f, 1f, 0.55f, 0.9f) : new Color(0.55f, 0.75f, 1f, 0.35f), locked ? new Color(0.2f, 1f, 0.45f, 0.55f) : default);
            if (!driving) return;
            if (climb.State == ClimbState.Hanging) { if (climb.CanClimb(ClimbCommand.Up)) Hints(c.ClimbName, "keep climbing", c.DriveName, "look around"); else Hints(c.DriveName, "look around"); }
            else if (climb.State == ClimbState.Climbing && field.Speakers) Hints(c.PressName, "hit the skill checks", c.DriveName, "look around");
            else if (climb.State == ClimbState.Climbing) Hints(c.ClimbName, "hold to go higher", c.PressName, "hit the skill checks", c.DriveName, "look around");
            else if (canHang && field.Speakers) Hints(c.ClimbName, "hold to climb");
            else if (canHang) Hints(c.ClimbName, "hold to climb", c.LowClimbName, "hold for the low rung");
            else if (r.Held.Count == 0) Hints(c.IntakeName, "hold to collect");
            else if (amp) Hints(c.AimName, "hold to face the amp", c.LowerName, "put it in the amp");
            else if (r.Held.Count < r.Spec.capacity) Hints(c.AimName, "hold to aim", c.UpperName, "shoot", c.IntakeName, "collect");
            else Hints(c.AimName, "hold to aim", c.UpperName, "shoot");
        }

        /// <summary>True for a robot right in front of a note that is kept for its opponents.</summary>
        bool IsAtTheirs(Robot r)
        {
            foreach (Cargo c in field.Cargo)
            {
                if (c.State != CargoState.Free || c.MayTake(r.Alliance)) continue;
                Vector3 p = r.transform.InverseTransformPoint(c.transform.position);
                if (p.z > 0f && p.z < r.Spec.HalfWidthWithBumpers + 0.5f && Mathf.Abs(p.x) < r.Spec.HalfWidthWithBumpers) return true;
            }
            return false;
        }

        static string NameOf(Rung rung) => rung == Rung.Chain ? "the chain" : rung.ToString().ToLower();

        /// <summary>Small overhead map with blue on the left.</summary>
        class FieldMap : VisualElement
        {
            readonly Field field;
            readonly Dictionary<Robot, Label> names = new Dictionary<Robot, Label>();
            public Robot Player;

            public FieldMap(Field target)
            {
                field = target;
                pickingMode = PickingMode.Ignore;
                generateVisualContent += Draw;
            }

            public void NameRobots(Dictionary<Robot, string> drivers)
            {
                foreach (Label l in names.Values) l.RemoveFromHierarchy();
                names.Clear();
                foreach (var (robot, name) in drivers)
                {
                    Label l = names[robot] = Ui.Text(this, name, 15f, Color.white, true, TextAnchor.MiddleCenter).Shadow(4f).Place(0f, 0f);
                    l.enableRichText = false;
                    l.style.translate = new Translate(Length.Percent(-50f), 7f);
                }
            }

            float Scale => Mathf.Min((contentRect.width - 20f) / (2f * FieldSpec.HalfLength), (contentRect.height - 20f) / (2f * FieldSpec.HalfWidth));

            /// <summary>Moves the names along with their robots.</summary>
            public void Follow()
            {
                if (float.IsNaN(contentRect.width)) return;
                foreach (var (robot, l) in names)
                {
                    Vector3 p = field.transform.InverseTransformPoint(robot.transform.position);
                    l.style.left = contentRect.center.x + p.x * Scale;
                    l.style.top = contentRect.center.y - p.z * Scale;
                }
            }

            void Draw(MeshGenerationContext context)
            {
                Painter2D p = context.painter2D;
                Rect area = contentRect;
                float scale = Scale;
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
                if (field.Speakers) DrawCrescendo(p, area.center, scale);
                else Dot(area.center, FieldSpec.UpperRimRadius * scale * 1.3f, new Color(1f, 1f, 1f, 0.30f));

                foreach (Cargo c in field.Cargo)
                {
                    if (c.State != CargoState.Free) continue;
                    if (c.KeptFor is Alliance owner) Dot(At(c.transform.position), 5.6f, Ui.Of(owner));
                    Dot(At(c.transform.position), c.KeptFor == null ? 3.6f : 3f, c.IsAnyones ? new Color(1f, 0.55f, 0.15f) : Color.Lerp(Ui.Of(c.Alliance), Color.white, 0.25f));
                }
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

            /// <summary>The stages, speakers, amps and sources, in the color of the alliance that uses them.</summary>
            static void DrawCrescendo(Painter2D p, Vector2 center, float scale)
            {
                Vector2 Spot(Vector3 at) => center + new Vector2(at.x, -at.z) * scale;
                void Line(Color c, float width, bool closed, params Vector3[] corners)
                {
                    p.strokeColor = c;
                    p.lineWidth = width;
                    p.BeginPath();
                    p.MoveTo(Spot(corners[0]));
                    for (int i = 1; i < corners.Length; i++) p.LineTo(Spot(corners[i]));
                    if (closed) p.ClosePath();
                    p.Stroke();
                }
                foreach (Alliance side in new[] { Alliance.Blue, Alliance.Red })
                {
                    Color c = Color.Lerp(Ui.Of(side), Color.white, 0.25f), faint = new Color(c.r, c.g, c.b, 0.55f);
                    float back = CrescendoSpec.StageFromWall - CrescendoSpec.StageLegRadius, front = CrescendoSpec.StageFromWall + CrescendoSpec.StageLegRadius * 0.5f, wide = CrescendoSpec.StageLegRadius * 0.866f;
                    Line(faint, 2f, true, CrescendoSpec.Point(side, back, 0f, 0f), CrescendoSpec.Point(side, front, 0f, wide), CrescendoSpec.Point(side, front, 0f, -wide));
                    const float half = 0.6f;
                    Line(c, 5f, false, CrescendoSpec.Point(side, 0.1f, 0f, CrescendoSpec.SpeakerZ - half), CrescendoSpec.Point(side, 0.1f, 0f, CrescendoSpec.SpeakerZ + half));
                    Line(c, 5f, false, CrescendoSpec.Point(side, CrescendoSpec.AmpFromWall - 0.35f, 0f, FieldSpec.HalfWidth - 0.1f), CrescendoSpec.Point(side, CrescendoSpec.AmpFromWall + 0.35f, 0f, FieldSpec.HalfWidth - 0.1f));
                    float x = CrescendoSpec.Out(side);
                    Line(c, 3f, false, new Vector3(x * CrescendoSpec.SourceX, 0f, -FieldSpec.HalfWidth), new Vector3(x * FieldSpec.HalfLength, 0f, CrescendoSpec.SourceZ));
                }
            }
        }
    }
}

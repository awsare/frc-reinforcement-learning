using UnityEngine;
using UnityEngine.UIElements;

namespace FrcRl.Show
{
    /// <summary>The ring for a climbing skill check: a marked zone, a needle that sweeps around once, and the button to press.</summary>
    class CheckDial : VisualElement
    {
        const float Size = 250f, Radius = 98f, After = 0.45f;

        readonly VisualElement middle;
        string button;
        SkillCheck check;
        float needle, finishedAt = -9f;
        int seen;
        bool showing;

        public CheckDial()
        {
            pickingMode = PickingMode.Ignore;
            style.width = style.height = Size;
            generateVisualContent += Draw;
            middle = Ui.Box(this).Place(0f, 0f, right: 0f, bottom: 0f);
            middle.style.alignItems = Align.Center;
            middle.style.justifyContent = Justify.Center;
            Ui.Show(this, false);
        }

        public enum News { None, Started, Finished }

        /// <summary>Follows a robot's checks. Says when one starts and when it is over.</summary>
        public News Follow(Climber climber, string press, bool running)
        {
            SkillCheck now = climber != null && climber.SkillChecks && running ? climber.Check : default;
            var news = News.None;
            if (now.showing && !showing)
            {
                news = News.Started;
                needle = now.needle;
            }
            // Only one step on counts. Anything else is a new match.
            if (now.count == (seen + 1) % SkillCheck.Rounds && now.outcome != SkillCheck.Outcome.None)
            {
                news = News.Finished;
                finishedAt = Time.time;
            }
            seen = now.count;
            showing = now.showing;
            if (now.showing || news == News.Finished) check = now.showing ? now : Finished(check, now);

            // The needle moves on evenly between the steps of the match.
            if (showing)
            {
                needle += Time.deltaTime / SkillCheck.Sweep;
                float off = now.needle - needle;
                needle = Mathf.Abs(off) > 0.08f ? now.needle : needle + off * (1f - Mathf.Exp(-10f * Time.deltaTime));
            }
            float age = (Time.time - finishedAt) / After;
            Ui.Show(this, showing || age < 1f);
            style.opacity = showing ? Mathf.Clamp01((now.needle * SkillCheck.Sweep + SkillCheck.Lead) / 0.08f) : 1f - age * age;
            style.scale = new Scale(Vector3.one * (showing ? 1f : 1f + 0.18f * age));
            if (press != button)
            {
                button = press;
                middle.Clear();
                Ui.Cap(middle, press);
            }
            MarkDirtyRepaint();
            return news;
        }

        static SkillCheck Finished(SkillCheck shown, SkillCheck now)
        {
            shown.outcome = now.outcome;
            return shown;
        }

        void Draw(MeshGenerationContext context)
        {
            Painter2D p = context.painter2D;
            Vector2 centre = new Vector2(Size / 2f, Size / 2f);
            float At(float share) => share * 360f - 90f; // clockwise from the top
            void Ring(float from, float to, float radius, float width, Color c)
            {
                p.BeginPath();
                p.Arc(centre, radius, At(from), At(to));
                p.lineWidth = width;
                p.strokeColor = c;
                p.Stroke();
            }
            p.fillColor = new Color(0.02f, 0.04f, 0.09f, 0.62f);
            p.BeginPath();
            p.Arc(centre, Radius + 16f, 0f, 360f);
            p.Fill();

            Color result = !showing ? check.outcome == SkillCheck.Outcome.Miss ? Ui.Red : check.outcome == SkillCheck.Outcome.Great ? Ui.Amber : Ui.Green : Color.white;
            Ring(0f, 1f, Radius, 5f, showing ? new Color(1f, 1f, 1f, 0.55f) : result);
            float great = check.zone + SkillCheck.GreatZone, end = check.zone + SkillCheck.GoodZone;
            Ring(great, end, Radius, 20f, new Color(1f, 1f, 1f, 0.45f));
            Ring(check.zone, great, Radius, 24f, Ui.Amber);

            float angle = At(Mathf.Max(0f, needle)) * Mathf.Deg2Rad;
            Vector2 way = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            p.lineWidth = 6f;
            p.lineCap = LineCap.Round;
            p.strokeColor = showing ? new Color(1f, 0.25f, 0.2f) : result;
            p.BeginPath();
            p.MoveTo(centre + way * 48f);
            p.LineTo(centre + way * (Radius + 15f));
            p.Stroke();
            p.lineCap = LineCap.Butt;
        }
    }
}

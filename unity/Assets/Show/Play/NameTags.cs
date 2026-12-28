using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace FrcRl.Show
{
    /// <summary>
    /// Names floating above the robots that people drive. AI robots have none, which is how to tell them apart. They are
    /// drawn over everything, so a robot behind the hub still shows whose it is.
    /// </summary>
    class NameTags
    {
        class Tag { public Robot robot; public VisualElement all; public Plate plate; public Label name; }

        const float Height = 1.22f; // above the robot's underside, just over its top

        readonly VisualElement layer;
        readonly List<Tag> tags = new List<Tag>();

        /// <summary>Goes under the score and the robot card.</summary>
        public NameTags(VisualElement parent, VisualElement under)
        {
            layer = Ui.Box(parent).Place(0f, 0f, right: 0f, bottom: 0f);
            layer.PlaceBehind(under);
        }

        public string Over(Robot robot) => tags.Find(t => t.robot == robot)?.name.text;

        /// <summary>Names a robot, or takes its name away. Players do not see their own, because it would sit where they aim.</summary>
        public void Set(Robot robot, string name, bool mine)
        {
            Tag t = tags.Find(o => o.robot == robot);
            if (name == null || mine)
            {
                t?.all.RemoveFromHierarchy();
                tags.Remove(t);
                return;
            }
            if (t == null)
            {
                Color c = Ui.Of(robot.Alliance);
                t = new Tag { robot = robot, all = Ui.Box(layer).Place(0f, 0f) };
                t.all.style.alignItems = Align.Center;
                t.plate = new Plate { Corner = 7f, Slant = 0f }.Paint(Color.Lerp(c, Color.white, 0.12f), Color.Lerp(c, Color.black, 0.35f), new Color(1f, 1f, 1f, 0.9f), new Color(0f, 0f, 0f, 0.5f)).Pad(16f, 1f);
                t.all.Add(t.plate);
                t.name = Ui.Text(t.plate, "", 27f, Color.white, false, TextAnchor.MiddleCenter).Use(Ui.Face.Bold);
                t.name.enableRichText = false;
                t.all.Add(new Pointer());
                tags.Add(t);
            }
            t.name.text = name;
        }

        public void Update(Camera eye, bool on)
        {
            Ui.Show(layer, on && eye != null);
            if (!on || eye == null || layer.panel == null) return;
            foreach (Tag t in tags)
            {
                Vector3 at = t.robot.transform.position + Vector3.up * Height;
                float away = Vector3.Dot(at - eye.transform.position, eye.transform.forward);
                bool ahead = away > 0.5f;
                Ui.Show(t.all, ahead);
                if (!ahead) continue;
                Vector2 p = RuntimePanelUtils.CameraTransformWorldToPanel(layer.panel, at, eye);
                float size = Mathf.Clamp(8f / away, 0.8f, 1.25f); // smaller far away, but always readable
                t.all.style.transformOrigin = new TransformOrigin(Length.Percent(50f), Length.Percent(100f));
                t.all.style.scale = new Scale(new Vector3(size, size, 1f));
                t.all.style.translate = new Translate(Length.Percent(-50f), Length.Percent(-100f));
                t.all.style.left = p.x;
                t.all.style.top = p.y;
            }
        }

        /// <summary>The little triangle that points at the robot.</summary>
        class Pointer : VisualElement
        {
            public Pointer()
            {
                pickingMode = PickingMode.Ignore;
                style.width = 18f;
                style.height = 10f;
                generateVisualContent += context =>
                {
                    Painter2D p = context.painter2D;
                    p.fillColor = new Color(1f, 1f, 1f, 0.9f);
                    p.BeginPath();
                    p.MoveTo(new Vector2(0f, 0f));
                    p.LineTo(new Vector2(18f, 0f));
                    p.LineTo(new Vector2(9f, 10f));
                    p.ClosePath();
                    p.Fill();
                };
            }
        }
    }
}

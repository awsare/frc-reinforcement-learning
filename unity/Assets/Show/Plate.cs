using UnityEngine;
using UnityEngine.UIElements;

namespace FrcRl.Show
{
    /// <summary>A panel with slanted sides, a gradient and a glowing edge: the building block of the game's display.</summary>
    class Plate : VisualElement
    {
        /// <summary>How far each side leans, in pixels. Positive leans like a slash.</summary>
        public float SlantLeft, SlantRight;
        public float Corner = 10f, EdgeWidth = 2f;
        Color top, bottom, edge, glow;

        public float Slant { set => SlantLeft = SlantRight = value; }

        public Plate()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        public Plate Paint(Color above, Color below, Color rim = default, Color light = default)
        {
            if (above == top && below == bottom && rim == edge && light == glow) return this;
            top = above; bottom = below; edge = rim; glow = light;
            MarkDirtyRepaint();
            return this;
        }

        public Plate Lean(float left, float right)
        {
            SlantLeft = left; SlantRight = right;
            return this;
        }

        void Outline(Painter2D p, float w, float h)
        {
            Vector2 tl = new Vector2(Mathf.Max(SlantLeft, 0f), 0f), bl = new Vector2(Mathf.Max(-SlantLeft, 0f), h);
            Vector2 tr = new Vector2(w - Mathf.Max(-SlantRight, 0f), 0f), br = new Vector2(w - Mathf.Max(SlantRight, 0f), h);
            p.BeginPath();
            p.MoveTo((tl + tr) * 0.5f);
            p.ArcTo(tr, br, Corner);
            p.ArcTo(br, bl, Corner);
            p.ArcTo(bl, tl, Corner);
            p.ArcTo(tl, tr, Corner);
            p.ClosePath();
        }

        /// <summary>Light around the outside that fades away smoothly.</summary>
        void Glow(MeshGenerationContext context, float w, float h)
        {
            const int turn = 7, around = 4 * turn;
            var corners = new[] { new Vector2(Mathf.Max(SlantLeft, 0f), 0f), new Vector2(w - Mathf.Max(-SlantRight, 0f), 0f), new Vector2(w - Mathf.Max(SlantRight, 0f), h), new Vector2(Mathf.Max(-SlantLeft, 0f), h) };
            float[] reach = { -1f, 3f, 8f, 18f }, strength = { 0.62f, 0.34f, 0.13f, 0f };
            MeshWriteData mesh = context.Allocate(around * reach.Length, around * (reach.Length - 1) * 6);
            for (int c = 0; c < 4; c++)
            {
                Vector2 at = corners[c], a = (corners[(c + 3) % 4] - at).normalized, b = (corners[(c + 1) % 4] - at).normalized;
                float half = Vector2.Angle(a, b) * 0.5f * Mathf.Deg2Rad;
                Vector2 center = at + (a + b).normalized * (Corner / Mathf.Sin(half));
                Vector2 from = (at + a * (Corner / Mathf.Tan(half)) - center).normalized, to = (at + b * (Corner / Mathf.Tan(half)) - center).normalized;
                for (int i = 0; i < turn; i++)
                {
                    Vector2 way = Vector3.Slerp(from, to, i / (turn - 1f));
                    for (int ring = 0; ring < reach.Length; ring++)
                    {
                        Vector2 v = center + way * (Corner + reach[ring]);
                        mesh.SetNextVertex(new Vertex { position = new Vector3(v.x, v.y, Vertex.nearZ), tint = new Color(glow.r, glow.g, glow.b, glow.a * strength[ring]) });
                    }
                }
            }
            for (int i = 0; i < around; i++)
                for (int ring = 0; ring < reach.Length - 1; ring++)
                {
                    int here = i * reach.Length + ring, next = (i + 1) % around * reach.Length + ring;
                    foreach (int v in new[] { here + 1, next + 1, next, here + 1, next, here }) mesh.SetNextIndex((ushort)v);
                }
        }

        void Draw(MeshGenerationContext context)
        {
            float w = layout.width, h = layout.height;
            if (!(w > 1f) || !(h > 1f)) return;
            Painter2D p = context.painter2D;
            p.lineJoin = LineJoin.Round;
            if (glow.a > 0f) Glow(context, w, h);
            Outline(p, w, h);
            if (top == bottom) p.fillColor = top;
            else p.fillGradient = FillGradient.MakeLinearGradient(top, bottom, Vector2.zero, new Vector2(0f, h), AddressMode.Clamp);
            p.Fill();
            if (edge.a <= 0f) return;
            Outline(p, w, h);
            p.strokeColor = edge;
            p.lineWidth = EdgeWidth;
            p.Stroke();
        }
    }

    /// <summary>Darkens part of the picture behind words, fading from one side to the other.</summary>
    class Shade : VisualElement
    {
        readonly Color from, to;
        readonly bool down;

        public Shade(Color start, Color end, bool vertical = false)
        {
            from = start; to = end; down = vertical;
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        void Draw(MeshGenerationContext context)
        {
            float w = layout.width, h = layout.height;
            if (!(w > 1f) || !(h > 1f)) return;
            const int steps = 12; // eased, so the end of the fade does not show
            MeshWriteData mesh = context.Allocate((steps + 1) * 2, steps * 6);
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                Color c = Color.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t));
                mesh.SetNextVertex(new Vertex { position = down ? new Vector3(0f, h * t, Vertex.nearZ) : new Vector3(w * t, h, Vertex.nearZ), tint = c });
                mesh.SetNextVertex(new Vertex { position = down ? new Vector3(w, h * t, Vertex.nearZ) : new Vector3(w * t, 0f, Vertex.nearZ), tint = c });
            }
            for (int i = 0; i < steps; i++)
            {
                ushort a = (ushort)(i * 2);
                mesh.SetNextIndex(a);
                mesh.SetNextIndex((ushort)(a + 1));
                mesh.SetNextIndex((ushort)(a + 3));
                mesh.SetNextIndex(a);
                mesh.SetNextIndex((ushort)(a + 3));
                mesh.SetNextIndex((ushort)(a + 2));
            }
        }
    }

    /// <summary>A place for one ball: an empty ring, or a lit ball in its alliance color.</summary>
    class BallSlot : VisualElement
    {
        static readonly Color NoteColor = new Color(1f, 0.45f, 0.08f);

        readonly bool isNote;
        Alliance? held;
        bool drawn;

        public BallSlot(float size, Game game)
        {
            isNote = game == Game.Crescendo;
            pickingMode = PickingMode.Ignore;
            style.width = style.height = size;
            generateVisualContent += Draw;
        }

        public void Set(Alliance? ball)
        {
            if (drawn && ball == held) return;
            held = ball;
            drawn = true;
            MarkDirtyRepaint();
        }

        void Draw(MeshGenerationContext context)
        {
            Painter2D p = context.painter2D;
            float r = layout.width * 0.5f;
            Vector2 middle = new Vector2(r, r);
            void Ring(float radius, float width, Color c)
            {
                p.BeginPath();
                p.Arc(middle, radius, 0f, 360f);
                p.lineWidth = width;
                p.strokeColor = c;
                p.Stroke();
            }
            if (held == null)
            {
                p.BeginPath();
                p.Arc(middle, r - 1f, 0f, 360f);
                p.fillColor = new Color(0f, 0f, 0f, 0.35f);
                p.Fill();
                Ring(r - 1.5f, Mathf.Max(1.5f, r * 0.10f), new Color(1f, 1f, 1f, 0.30f));
                return;
            }
            if (isNote)
            {
                for (int i = 3; i > 0; i--) Ring(r * 0.78f, r * (0.38f + 0.22f * i), new Color(NoteColor.r, NoteColor.g, NoteColor.b, 0.16f));
                Ring(r * 0.78f, r * 0.38f, NoteColor);
                Ring(r * 0.84f, r * 0.10f, new Color(1f, 0.78f, 0.45f));
                return;
            }
            Color color = Ui.Of(held.Value);
            for (int i = 3; i > 0; i--) Ring(r, i * r * 0.22f, new Color(color.r, color.g, color.b, 0.16f));
            p.BeginPath();
            p.Arc(middle, r - 0.5f, 0f, 360f);
            p.fillColor = Color.Lerp(color, Color.white, 0.14f);
            p.Fill();
            // The seam of a tennis ball.
            p.BeginPath();
            p.Arc(middle + new Vector2(-r * 1.15f, 0f), r * 0.95f, -47f, 47f);
            p.lineWidth = Mathf.Max(1.2f, r * 0.12f);
            p.strokeColor = new Color(1f, 1f, 1f, 0.9f);
            p.Stroke();
            p.BeginPath();
            p.Arc(middle + new Vector2(r * 1.15f, 0f), r * 0.95f, 133f, 227f);
            p.Stroke();
        }
    }
}

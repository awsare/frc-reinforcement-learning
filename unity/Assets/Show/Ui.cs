using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;
using FontAsset = UnityEngine.TextCore.Text.FontAsset;

namespace FrcRl.Show
{
    /// <summary>Shared look for everything drawn as text and panels: the big screens, the game display and the menus.</summary>
    static class Ui
    {
        public static readonly Color Blue = new Color(0.06f, 0.30f, 0.98f), Red = new Color(0.93f, 0.10f, 0.13f), Amber = new Color(1f, 0.66f, 0.12f), Green = new Color(0.18f, 0.88f, 0.42f),
            Ink = new Color(0.96f, 0.97f, 1f), Dim = new Color(0.72f, 0.78f, 0.90f), Panel = new Color(0.03f, 0.05f, 0.11f, 0.86f), PanelTop = new Color(0.09f, 0.13f, 0.26f, 0.88f), Sky = new Color(0.35f, 0.75f, 1f), Line = new Color(1f, 1f, 1f, 0.12f);

        /// <summary>Barlow Condensed, in the weights the game uses.</summary>
        public enum Face { Medium, SemiBold, Bold, BoldItalic, BlackItalic }

        const float Size = 1.14f; // condensed letters look small next to other fonts

        static readonly FontAsset[] faces = new FontAsset[5];

        public static Color Of(Alliance side) => side == Alliance.Blue ? Blue : Red;

        static FontAsset Load(Face face)
        {
            int i = (int)face;
            if (faces[i] == null)
            {
                var file = Resources.Load<Font>("BarlowCondensed-" + face);
                if (file != null) faces[i] = FontAsset.CreateFontAsset(file, 90, 9, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 1024, 1024);
            }
            return faces[i];
        }

        public static T Use<T>(this T e, Face face) where T : VisualElement
        {
            FontAsset f = Load(face);
            if (f != null) e.style.unityFontDefinition = new StyleFontDefinition(f);
            return e;
        }

        /// <summary>Sets up a whole panel. Everything inside inherits the font.</summary>
        public static void Prepare(VisualElement root)
        {
            root.Use(Face.Medium);
            root.style.color = Ink;
        }

        public static VisualElement Box(VisualElement parent, bool row = false)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.style.flexDirection = row ? FlexDirection.Row : FlexDirection.Column;
            parent.Add(e);
            return e;
        }

        public static Label Text(VisualElement parent, string words, float size, Color? color = null, bool heavy = false, TextAnchor align = TextAnchor.MiddleLeft)
        {
            var t = new Label(words) { pickingMode = PickingMode.Ignore };
            t.style.fontSize = size * Size;
            if (color != null) t.style.color = color.Value;
            if (heavy) t.Use(Face.Bold);
            t.style.whiteSpace = WhiteSpace.Pre;
            t.style.unityTextAlign = align;
            t.style.marginBottom = t.style.marginTop = t.style.marginLeft = t.style.marginRight = 0f;
            t.style.paddingBottom = t.style.paddingTop = t.style.paddingLeft = t.style.paddingRight = 0f;
            parent.Add(t);
            return t;
        }

        public static T Place<T>(this T e, float left = float.NaN, float top = float.NaN, float width = float.NaN, float height = float.NaN, float right = float.NaN, float bottom = float.NaN) where T : VisualElement
        {
            e.style.position = Position.Absolute;
            if (!float.IsNaN(left)) e.style.left = left;
            if (!float.IsNaN(top)) e.style.top = top;
            if (!float.IsNaN(width)) e.style.width = width;
            if (!float.IsNaN(height)) e.style.height = height;
            if (!float.IsNaN(right)) e.style.right = right;
            if (!float.IsNaN(bottom)) e.style.bottom = bottom;
            return e;
        }

        public static T Fill<T>(this T e, Color color, float corner = 0f) where T : VisualElement
        {
            e.style.backgroundColor = color;
            e.style.borderTopLeftRadius = e.style.borderTopRightRadius = e.style.borderBottomLeftRadius = e.style.borderBottomRightRadius = corner;
            return e;
        }

        public static T Pad<T>(this T e, float x, float y) where T : VisualElement
        {
            e.style.paddingLeft = e.style.paddingRight = x;
            e.style.paddingTop = e.style.paddingBottom = y;
            return e;
        }

        public static T Border<T>(this T e, Color color, float width) where T : VisualElement
        {
            e.style.borderLeftWidth = e.style.borderRightWidth = e.style.borderTopWidth = e.style.borderBottomWidth = width;
            e.style.borderLeftColor = e.style.borderRightColor = e.style.borderTopColor = e.style.borderBottomColor = color;
            return e;
        }

        /// <summary>A dark edge around words that sit straight on the picture.</summary>
        public static T Shadow<T>(this T e, float blur = 10f) where T : VisualElement
        {
            e.style.textShadow = new TextShadow { offset = new Vector2(0f, 2f), blurRadius = blur, color = new Color(0f, 0f, 0f, 0.75f) };
            return e;
        }

        /// <summary>A key or button name on a light cap.</summary>
        public static Plate Cap(VisualElement parent, string name)
        {
            var cap = new Plate { Corner = 7f, Slant = 6f }.Paint(new Color(1f, 1f, 1f, 0.97f), new Color(0.80f, 0.85f, 0.95f, 0.97f)).Pad(14f, 1f);
            parent.Add(cap);
            Text(cap, name, 21f, new Color(0.03f, 0.05f, 0.12f), true, TextAnchor.MiddleCenter);
            return cap;
        }

        /// <summary>Key caps with what each does, as (control, action) pairs.</summary>
        public static void Keys(VisualElement row, params string[] pairs)
        {
            string key = string.Join("|", pairs);
            if ((string)row.userData == key) return;
            row.userData = key;
            row.Clear();
            for (int i = 0; i + 1 < pairs.Length; i += 2)
            {
                Plate cap = Cap(row, pairs[i]);
                cap.style.marginLeft = i == 0 ? 0f : 26f;
                Text(row, pairs[i + 1], 21f, Ink, true).Shadow(6f).style.marginLeft = 9f;
            }
        }

        public static void Show(VisualElement e, bool on) => e.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;

        public static string Clock(float seconds)
        {
            int s = Mathf.CeilToInt(seconds);
            return $"{s / 60}:{s % 60:00}";
        }
    }
}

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
            Ink = new Color(0.96f, 0.97f, 1f), Dim = new Color(0.66f, 0.71f, 0.82f), Panel = new Color(0.025f, 0.035f, 0.065f, 0.86f), Line = new Color(1f, 1f, 1f, 0.12f);

        static FontAsset font;

        public static Color Of(Alliance side) => side == Alliance.Blue ? Blue : Red;

        /// <summary>Bahnschrift comes with Windows. Other computers get the nearest thing they have.</summary>
        static FontAsset Load()
        {
            string[] installed = Font.GetPathsToOSFonts();
            foreach (string name in new[] { "bahnschrift", "segoeui", "helveticaneue", "arial" })
                foreach (string path in installed)
                    if (System.IO.Path.GetFileNameWithoutExtension(path).ToLowerInvariant() == name)
                    {
                        FontAsset f = FontAsset.CreateFontAsset(new Font(path));
                        if (f != null) return f;
                    }
            return null;
        }

        /// <summary>Applies the font to a whole panel. Everything inside inherits it.</summary>
        public static void Prepare(VisualElement root)
        {
            if (font == null) font = Load();
            if (font != null) root.style.unityFontDefinition = new StyleFontDefinition(font);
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
            t.style.fontSize = size;
            if (color != null) t.style.color = color.Value;
            if (heavy) t.style.unityFontStyleAndWeight = FontStyle.Bold;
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

        public static void Show(VisualElement e, bool on) => e.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;

        public static string Clock(float seconds)
        {
            int s = Mathf.CeilToInt(seconds);
            return $"{s / 60}:{s % 60:00}";
        }
    }
}

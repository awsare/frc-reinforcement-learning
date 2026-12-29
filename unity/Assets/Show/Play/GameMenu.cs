using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace FrcRl.Show
{
    /// <summary>A column of choices worked with a stick, arrow keys or the mouse.</summary>
    public class GameMenu
    {
        class Row
        {
            public Plate box; public Label name, value; public Action act; public Action<int> change; public Func<string> read, hint; public float lit, nudge;
            // For rows to write in.
            public Action<string> write; public Func<char, bool> allows; public int most;
        }

        const float RowWidth = 640f, RowHeight = 58f, RowGap = 8f, RoomForRows = 10f * (RowHeight + RowGap), Margin = 92f;

        readonly VisualElement root, column, side, help;
        readonly Label title, subtitle, about;
        readonly SoundBooth booth;
        readonly List<Row> rows = new List<Row>();
        Vector2 lastMouse;
        Action back;
        float opened;
        bool writing;
        Keyboard typingOn;
        string typed = "";

        public int Selected { get; private set; }
        public int Rows => rows.Count;
        public bool Open { get; private set; }
        public string Title => title.text;
        /// <summary>Free space to the right of the choices. Emptied whenever the menu changes.</summary>
        public VisualElement Side => side;

        public GameMenu(VisualElement parent, SoundBooth sounds)
        {
            booth = sounds;
            root = Ui.Box(parent).Place(0f, 0f, right: 0f, bottom: 0f);
            root.Add(new Shade(new Color(0.01f, 0.03f, 0.10f, 0.84f), new Color(0.01f, 0.03f, 0.10f, 0f)).Place(0f, 0f, 1100f, bottom: 0f));
            root.Add(new Shade(new Color(0.01f, 0.02f, 0.07f, 0f), new Color(0.01f, 0.02f, 0.07f, 0.85f), true).Place(0f, right: 0f, bottom: 0f, height: 190f));

            side = Ui.Box(root).Place(820f, 0f, right: 70f, bottom: 80f);
            side.style.justifyContent = Justify.Center;

            VisualElement panel = Ui.Box(root).Place(Margin, 0f, RowWidth + 60f, bottom: 80f);
            panel.style.justifyContent = Justify.Center;
            title = Ui.Text(panel, "", 118f, Color.white).Use(Ui.Face.BlackItalic).Shadow(16f);
            title.style.height = 132f;
            title.style.marginLeft = -4f;
            var tag = new Plate { Corner = 5f, Slant = 11f }.Paint(new Color(1f, 0.80f, 0.28f), new Color(1f, 0.58f, 0.06f), default, new Color(1f, 0.6f, 0.1f, 0.35f)).Pad(24f, 3f);
            tag.style.alignSelf = Align.FlexStart;
            tag.style.marginBottom = 30f;
            panel.Add(tag);
            subtitle = Ui.Text(tag, "", 25f, new Color(0.10f, 0.05f, 0f)).Use(Ui.Face.BoldItalic);
            column = Ui.Box(panel);
            about = Ui.Text(panel, "", 24f, new Color(0.86f, 0.91f, 1f)).Shadow(8f);
            about.style.marginTop = 18f;
            about.style.height = 66f;
            about.style.whiteSpace = WhiteSpace.Normal;

            help = Ui.Box(root, true).Place(Margin, bottom: 34f);
            help.style.alignItems = Align.Center;
            Ui.Show(root, false);
        }

        /// <summary>True while a row is being written in.</summary>
        public bool Writing => writing;

        public GameMenu Begin(string heading, string note, Action goBack)
        {
            StopWriting();
            title.text = heading;
            subtitle.text = note.ToUpperInvariant();
            back = goBack;
            rows.Clear();
            column.Clear();
            side.Clear();
            Selected = 0;
            Open = true;
            opened = Time.unscaledTime;
            Ui.Show(root, true);
            return this;
        }

        public GameMenu Button(string name, string hint, Action act) => Add(new Row { act = act, hint = () => hint }, name);

        public GameMenu Button(string name, Func<string> hint, Action act) => Add(new Row { act = act, hint = hint }, name);

        public GameMenu Choice(string name, string hint, Func<string> read, Action<int> change) => Choice(name, () => hint, read, change);

        /// <summary>A choice whose explanation depends on what is chosen.</summary>
        public GameMenu Choice(string name, Func<string> hint, Func<string> read, Action<int> change) => Add(new Row { change = change, read = read, hint = hint }, name);

        /// <summary>A row to write in. With a controller, up and down change the last letter, right adds one and left takes one away.</summary>
        public GameMenu Words(string name, string hint, int most, Func<char, bool> allows, Func<string> read, Action<string> write) =>
            Add(new Row { read = read, write = write, allows = allows, most = most, hint = () => writing ? "Enter when done. With a controller, up and down change the letter, left and right remove and add one." : hint }, name);

        GameMenu Add(Row row, string name)
        {
            row.box = new Plate { Corner = 9f, Slant = 16f };
            row.box.style.flexDirection = FlexDirection.Row;
            row.box.style.justifyContent = Justify.SpaceBetween;
            row.box.style.alignItems = Align.Center;
            row.box.style.width = RowWidth;
            row.box.style.paddingLeft = 34f;
            row.box.style.paddingRight = 30f;
            column.Add(row.box);
            row.name = Ui.Text(row.box, name.ToUpperInvariant(), 33f).Use(Ui.Face.BoldItalic);
            row.value = Ui.Text(row.box, "", 28f, null, true, TextAnchor.MiddleRight);
            row.lit = rows.Count == 0 ? 1f : 0f;
            rows.Add(row);
            // Long menus get lower rows, so that they still fit on the screen.
            float share = Mathf.Min(1f, RoomForRows / (rows.Count * (RowHeight + RowGap)));
            foreach (Row r in rows)
            {
                r.box.style.height = RowHeight * share;
                r.box.style.marginBottom = RowGap * share;
            }
            Refresh();
            return this;
        }

        /// <summary>Starts on another row than the first.</summary>
        public GameMenu From(int row)
        {
            Selected = Mathf.Clamp(row, 0, rows.Count - 1);
            for (int i = 0; i < rows.Count; i++) rows[i].lit = i == Selected ? 1f : 0f;
            Refresh();
            return this;
        }

        /// <summary>Goes straight to a row, for a menu that is shown again because its rows changed.</summary>
        public void Return(int row)
        {
            opened = float.NegativeInfinity;
            From(row);
        }

        public void Close()
        {
            StopWriting();
            Open = false;
            Ui.Show(root, false);
        }

        /// <summary>Reads every row's value and explanation again.</summary>
        public void Refresh()
        {
            for (int i = 0; i < rows.Count; i++)
                if (rows[i].write != null) rows[i].value.text = writing && i == Selected ? rows[i].read() + (Mathf.Repeat(Time.unscaledTime, 0.8f) < 0.5f ? "_" : " ") : rows[i].read();
                else if (rows[i].read != null) rows[i].value.text = i == Selected ? $"‹   {rows[i].read()}   ›" : rows[i].read();
            if (rows.Count > 0) about.text = rows[Selected].hint();
        }

        /// <summary>Slides rows in when the menu opens, and lights up the chosen one.</summary>
        void Animate()
        {
            float step = Time.unscaledDeltaTime;
            for (int i = 0; i < rows.Count; i++)
            {
                Row r = rows[i];
                r.lit = Mathf.MoveTowards(r.lit, i == Selected ? 1f : 0f, step * 9f);
                r.nudge = Mathf.MoveTowards(r.nudge, 0f, step * 6f);
                float arrive = Mathf.Clamp01((Time.unscaledTime - opened - i * 0.03f) / 0.22f), late = (1f - arrive) * (1f - arrive);
                r.box.style.translate = new Translate(26f * Mathf.SmoothStep(0f, 1f, r.lit) - 90f * late, 0f);
                r.box.style.scale = new Scale(Vector3.one * (1f + 0.02f * r.nudge));
                r.box.style.opacity = 1f - late;
                float glow = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 4f);
                r.box.Paint(Color.Lerp(new Color(0.11f, 0.17f, 0.34f, 0.80f), new Color(0.22f, 0.62f, 1f, 1f), r.lit), Color.Lerp(new Color(0.05f, 0.08f, 0.19f, 0.80f), new Color(0.03f, 0.27f, 0.92f, 1f), r.lit),
                    Color.Lerp(new Color(0.45f, 0.62f, 1f, 0.28f), new Color(0.80f, 0.95f, 1f, 1f), r.lit), new Color(0.15f, 0.55f, 1f, r.lit * glow));
                r.name.style.color = Color.Lerp(new Color(0.88f, 0.92f, 1f), Color.white, r.lit);
                r.value.style.color = Color.Lerp(Ui.Sky, Color.white, r.lit);
            }
        }

        public void Update(Controls c)
        {
            if (!Open || rows.Count == 0) return;
            if (writing)
            {
                Write(c);
                Animate();
                return;
            }
            string move = c.OnGamepad ? "Stick / D-pad" : "Arrows";
            if (back != null) Ui.Keys(help, move, "Move", c.SelectName, "Select", c.BackName, "Back");
            else Ui.Keys(help, move, "Move", c.SelectName, "Select");
            if (c.Navigate != 0) Move((Selected + c.Navigate + rows.Count) % rows.Count);
            if (c.Change != 0) Apply(c.Change);
            else if (c.Select) Apply(0);
            else if (c.Back && back != null)
            {
                booth.MenuBack();
                back();
            }
            else ReadMouse();
            Animate();
        }

        void Move(int to)
        {
            if (to == Selected) return;
            Selected = to;
            booth.MenuMove();
            Refresh();
        }

        // ---- Writing ----

        void StartWriting()
        {
            writing = true;
            typed = "";
            if (Keyboard.current != null) (typingOn = Keyboard.current).onTextInput += Type;
            booth.MenuSelect();
            Refresh();
        }

        void StopWriting()
        {
            if (!writing) return;
            writing = false;
            if (typingOn != null) typingOn.onTextInput -= Type;
            typingOn = null;
        }

        void Type(char c) => typed += c;

        void Write(Controls c)
        {
            Row row = rows[Selected];
            string words = row.read(), before = words;
            void Put(char letter)
            {
                if (letter == '\b') words = words.Length > 0 ? words.Substring(0, words.Length - 1) : "";
                else if (words.Length < row.most && !char.IsControl(letter) && row.allows(letter)) words += letter;
            }
            foreach (char letter in typed) Put(letter);
            typed = "";
            Keyboard k = Keyboard.current;
            if (k != null && k.ctrlKey.isPressed && k.vKey.wasPressedThisFrame)
                foreach (char letter in GUIUtility.systemCopyBuffer.Trim()) Put(letter);
            if (c.OnGamepad)
            {
                const string letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789 .";
                if (c.Change > 0) Put('A');
                else if (c.Change < 0) Put('\b');
                else if (c.Navigate != 0 && words.Length > 0)
                {
                    int i = letters.IndexOf(char.ToUpperInvariant(words[words.Length - 1]));
                    for (int tries = 0; tries < letters.Length; tries++)
                    {
                        i = (i + c.Navigate + letters.Length) % letters.Length;
                        if (row.allows(letters[i])) break;
                    }
                    words = words.Substring(0, words.Length - 1) + letters[i];
                }
            }
            if (words != before)
            {
                row.write(words);
                booth.MenuMove();
            }
            Mouse mouse = Mouse.current;
            if (c.Select || c.Back || mouse != null && mouse.leftButton.wasPressedThisFrame)
            {
                StopWriting();
                booth.MenuSelect();
            }
            Refresh();
        }

        /// <summary>Way 0 presses the row. On a choice that means the next option.</summary>
        void Apply(int way)
        {
            Row row = rows[Selected];
            if (row.write != null)
            {
                if (way == 0) StartWriting();
            }
            else if (row.change != null)
            {
                row.change(way == 0 ? 1 : way);
                row.nudge = 1f;
                booth.MenuMove();
                Refresh();
            }
            else if (way == 0)
            {
                booth.MenuSelect();
                row.act();
            }
        }

        void ReadMouse()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null || root.panel == null) return;
            Vector2 screen = mouse.position.ReadValue();
            bool moved = (screen - lastMouse).sqrMagnitude > 4f, click = mouse.leftButton.wasPressedThisFrame;
            lastMouse = screen;
            if (!moved && !click) return;
            Vector2 at = RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(screen.x, Screen.height - screen.y));
            for (int i = 0; i < rows.Count; i++)
            {
                if (!rows[i].box.worldBound.Contains(at)) continue;
                Move(i);
                if (click) Apply(rows[i].change != null && at.x < rows[i].value.worldBound.center.x && at.x > rows[i].value.worldBound.xMin ? -1 : 0);
                return;
            }
        }
    }
}

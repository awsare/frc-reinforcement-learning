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
        class Row { public VisualElement box, arrows; public Label name, value; public Action act; public Action<int> change; public Func<string> read, hint; }

        readonly VisualElement root, column, side;
        readonly Label title, subtitle, about, help;
        readonly SoundBooth booth;
        readonly List<Row> rows = new List<Row>();
        Vector2 lastMouse;
        Action back;

        public int Selected { get; private set; }
        public bool Open { get; private set; }
        public string Title => title.text;
        public VisualElement Side => side;

        public GameMenu(VisualElement parent, SoundBooth sounds)
        {
            booth = sounds;
            root = Ui.Box(parent).Place(0f, 0f, right: 0f, bottom: 0f);
            VisualElement panel = Ui.Box(root).Place(0f, 0f, 760f, bottom: 0f).Fill(new Color(0.012f, 0.018f, 0.04f, 0.88f));
            panel.Pad(96f, 0f);
            panel.style.justifyContent = Justify.Center;
            title = Ui.Text(panel, "", 84f, null, true);
            subtitle = Ui.Text(panel, "", 26f, Ui.Amber);
            subtitle.style.marginBottom = 40f;
            column = Ui.Box(panel);
            about = Ui.Text(panel, "", 22f, Ui.Dim);
            about.style.marginTop = 28f;
            about.style.height = 64f;
            about.style.whiteSpace = WhiteSpace.Normal;
            help = Ui.Text(panel, "", 19f, Ui.Dim);
            help.style.marginTop = 26f;
            side = Ui.Box(root).Place(820f, 0f, right: 60f, bottom: 0f);
            side.style.justifyContent = Justify.Center;
            Ui.Show(root, false);
        }

        public GameMenu Begin(string heading, string note, Action goBack)
        {
            title.text = heading;
            subtitle.text = note;
            back = goBack;
            rows.Clear();
            column.Clear();
            side.Clear();
            Selected = 0;
            Open = true;
            Ui.Show(root, true);
            return this;
        }

        public GameMenu Button(string name, string hint, Action act) => Add(new Row { act = act, hint = () => hint }, name);

        public GameMenu Choice(string name, string hint, Func<string> read, Action<int> change) => Choice(name, () => hint, read, change);

        /// <summary>A choice whose explanation depends on what is chosen.</summary>
        public GameMenu Choice(string name, Func<string> hint, Func<string> read, Action<int> change) => Add(new Row { change = change, read = read, hint = hint }, name);

        GameMenu Add(Row row, string name)
        {
            row.box = new VisualElement();
            row.box.style.flexDirection = FlexDirection.Row;
            row.box.style.justifyContent = Justify.SpaceBetween;
            row.box.style.alignItems = Align.Center;
            row.box.style.height = 58f;
            row.box.style.marginBottom = 6f;
            row.box.Pad(20f, 0f);
            column.Add(row.box);
            row.name = Ui.Text(row.box, name, 32f, null, true);
            row.value = Ui.Text(row.box, "", 28f, Ui.Dim, false, TextAnchor.MiddleRight);
            rows.Add(row);
            Refresh();
            return this;
        }

        public void Close()
        {
            Open = false;
            Ui.Show(root, false);
        }

        void Refresh()
        {
            for (int i = 0; i < rows.Count; i++)
            {
                bool on = i == Selected;
                rows[i].box.Fill(on ? new Color(0.10f, 0.36f, 1f, 0.95f) : new Color(1f, 1f, 1f, 0.04f), 8f);
                rows[i].name.style.color = on ? Color.white : Ui.Ink;
                rows[i].value.style.color = on ? Color.white : Ui.Dim;
                if (rows[i].read != null) rows[i].value.text = on ? $"<   {rows[i].read()}   >" : rows[i].read();
            }
            if (rows.Count > 0) about.text = rows[Selected].hint();
        }

        public void Update(Controls c)
        {
            if (!Open || rows.Count == 0) return;
            help.text = $"{(c.OnGamepad ? "Stick or D-pad" : "Arrows or mouse")}  move and change      {c.SelectName}  select" + (back != null ? $"      {c.BackName}  back" : "");
            if (c.Navigate != 0) Move((Selected + c.Navigate + rows.Count) % rows.Count);
            if (c.Change != 0) Apply(c.Change);
            else if (c.Select) Apply(0);
            else if (c.Back && back != null)
            {
                booth.MenuBack();
                back();
            }
            else ReadMouse();
        }

        void Move(int to)
        {
            if (to == Selected) return;
            Selected = to;
            booth.MenuMove();
            Refresh();
        }

        /// <summary>Way 0 presses the row. On a choice that means the next option.</summary>
        void Apply(int way)
        {
            Row row = rows[Selected];
            if (row.change != null)
            {
                row.change(way == 0 ? 1 : way);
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

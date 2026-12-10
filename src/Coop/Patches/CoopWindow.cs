using System;
using System.Collections.Generic;
using System.Linq;
using BattleTech;
using UnityEngine;
using UnityEngine.UI;
using static Mods.BattletechUCU.MechCommander.Coop.Patches.CoopLook;
using static Mods.BattletechUCU.MechCommander.Coop.Patches.CoopPages;

using Mods.BattletechUCU.MechCommander.Shared;

namespace Mods.BattletechUCU.MechCommander.Coop.Patches
{
    /// <summary>
    /// Opens COOP (Esc > COOP, CAMPAIGN/CAREER > COOP on the main menu, or a click on the players list). The screen is
    /// CoopScreen, built from the game's own Settings menu. If that can't be built, this IMGUI window shows the same
    /// tabs, sub-tabs and rows (CoopPages) in the same layout, drawn with CoopLook; if this fails too, COOP falls back to
    /// the game-popup menu (CoopMenu). A full-screen uGUI layer under it dims the game and catches clicks.
    /// </summary>
    internal sealed class CoopWindow : MonoBehaviour
    {
        static CoopWindow _instance;
        static bool _failed;

        internal static bool IsOpen => CoopScreen.IsOpen || (_instance != null && _instance._open);

        /// <summary>Main menu > CAMPAIGN or CAREER > COOP: the introduction, with NEW and LOAD for that mode.</summary>
        internal static bool OpenIntro(bool career, BattleTech.UI.MainMenu menu)
        {
            Tab tab = Tab.Players;
            if (CoopScreen.Open(tab, career, menu)) return true;
            if (!OpenFallback(tab)) return false;
            _instance._career = career;
            _instance._mainMenu = menu;
            return true;
        }

        /// <summary>Opens COOP on a tab. False if it can't (the caller shows the popup menu instead).</summary>
        internal static bool Open(Tab tab = Tab.Players) => CoopScreen.Open(tab, false, null) || OpenFallback(tab);

        static bool OpenFallback(Tab tab)
        {
            if (_failed) return false;
            try
            {
                if (_instance == null)
                {
                    var go = new GameObject("MechCommander.Coop.CoopWindow");
                    DontDestroyOnLoad(go);
                    _instance = go.AddComponent<CoopWindow>();
                }
                _instance.Show(tab);
                return true;
            }
            catch (Exception e)
            {
                _failed = true;
                Log.Error("could not open the COOP window; using the popup menu", e);
                return false;
            }
        }

        bool _open;
        bool _career;
        BattleTech.UI.MainMenu _mainMenu;
        Tab _tab;
        int _sub;
        string _confirm;      // the button waiting for its second click
        GameObject _blocker;
        Vector2 _scroll;

        void Show(Tab tab)
        {
            _tab = tab;
            _sub = 0;
            _confirm = null;
            _scroll = Vector2.zero;
            _mainMenu = null;
            _career = false;
            _open = true;
            SetBlocker(true);
        }

        void Hide()
        {
            _open = false;
            _confirm = null;
            SetBlocker(false);
        }

        /// <summary>The dim layer: a top-most uGUI canvas with one full-screen image that takes every click.</summary>
        void SetBlocker(bool on)
        {
            if (_blocker == null && on)
            {
                _blocker = new GameObject("MechCommander.Coop.CoopWindowBlocker");
                DontDestroyOnLoad(_blocker);
                Canvas canvas = _blocker.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 32000;
                _blocker.AddComponent<GraphicRaycaster>();
                var dim = new GameObject("Dim");
                dim.transform.SetParent(_blocker.transform, false);
                Image image = dim.AddComponent<Image>();
                image.color = new Color(0f, 0f, 0f, 0.7f);
                image.raycastTarget = true;
                RectTransform rt = image.rectTransform;
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
            }
            if (_blocker != null) _blocker.SetActive(on);
        }

        void Pick(Tab t, int sub)
        {
            if (t == _tab && sub == _sub) return;
            _tab = t;
            _sub = sub;
            _confirm = null;
            _scroll = Vector2.zero;
            _contentHeight = 0;
        }

        // ---------------------------------------------------------------- frame

        void OnGUI()
        {
            if (!_open) return;
            try
            {
                if (Unity.LoadingCurtainUp()) { Hide(); return; }
                Event e = Event.current;
                if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape) { Hide(); e.Use(); return; }
                GUI.depth = -1000;
                if (!Shown(_tab)) Pick(Tab.Players, 0);
                Begin();
                float s = Scale;
                List<Page> pages = Build(_tab, _career);
                if (_sub >= pages.Count) _sub = 0;

                float w = Mathf.Min(1500 * s, Screen.width * 0.92f), h = Mathf.Min(860 * s, Screen.height * 0.9f);
                var win = new Rect((Screen.width - w) / 2, (Screen.height - h) / 2, w, h);
                PanelBox(win);

                // Header: back arrow, title, status.
                var back = new Rect(win.x + 24 * s, win.y + 22 * s, 56 * s, 64 * s);
                Outline(back, Frame, 2 * s);
                if (GUI.Button(back, "", GUIStyle.none)) { Hide(); return; }
                GUI.Label(back, "«", new GUIStyle(Title) { alignment = TextAnchor.MiddleCenter });
                Fit(new Rect(back.xMax + 30 * s, back.y, 400 * s, back.height), "COOP", Title);
                Fit(new Rect(win.xMax - 620 * s, back.y, 590 * s, back.height), Status(), Small);

                // Left: the tabs, under the Settings-style MENU band.
                float top = back.yMax + 28 * s;
                var left = new Rect(win.x + 24 * s, top, w * 0.27f, h - (top - win.y) - 110 * s);
                Box(new Rect(left.x, left.y, left.width, 56 * s), Band);
                Fit(new Rect(left.x + 20 * s, left.y, left.width - 40 * s, 56 * s), "MENU", new GUIStyle(Title) { fontSize = Mathf.RoundToInt(30 * s) });
                float ty = left.y + 80 * s;
                foreach (Tab t in Enum.GetValues(typeof(Tab)))
                {
                    if (!Shown(t)) continue;
                    var r = new Rect(left.x + left.width * 0.12f, ty, left.width * 0.76f, 62 * s);
                    bool on = t == _tab;
                    if (on) Box(r, CoopLook.Light); else Outline(r, Frame, 2 * s);
                    Fit(Inside(r), TabName(t), on ? TabOn : TabStyle);
                    if (GUI.Button(r, "", GUIStyle.none) && !on) Pick(t, 0);
                    ty += 82 * s;
                }

                // Right: the tab's band, its sub-tabs (the game's Settings sub-tab bar), then the sub-tab's rows.
                var right = new Rect(left.xMax + 30 * s, top, win.xMax - left.xMax - 54 * s, left.height);
                Box(new Rect(right.x, right.y, right.width, 56 * s), Band);
                Fit(new Rect(right.x + 20 * s, right.y, right.width - 40 * s, 56 * s), TabName(_tab), new GUIStyle(Title) { fontSize = Mathf.RoundToInt(30 * s) });
                float bodyTop = right.y + 76 * s;
                if (pages.Count > 1)
                {
                    float sw = Mathf.Min(220 * s, (right.width - 40 * s) / pages.Count - 10 * s);
                    for (int i = 0; i < pages.Count; i++)
                    {
                        var r = new Rect(right.x + 20 * s + i * (sw + 10 * s), bodyTop, sw, 46 * s);
                        bool on = i == _sub;
                        if (on) Box(r, CoopLook.Light); else Outline(r, Frame, 2 * s);
                        Fit(Inside(r), pages[i].Title, new GUIStyle(on ? TabOn : TabStyle) { fontSize = Mathf.RoundToInt(19 * s) });
                        if (GUI.Button(r, "", GUIStyle.none) && !on) Pick(_tab, i);
                    }
                    Box(new Rect(right.x + 20 * s, bodyTop + 52 * s, right.width - 40 * s, Mathf.Max(1, s)), Line);
                    bodyTop += 66 * s;
                }
                var body = new Rect(right.x + 20 * s, bodyTop, right.width - 40 * s, right.yMax - bodyTop - 10 * s);
                Body(body, pages.Count == 0 ? null : pages[_sub]);

                // Footer band with CLOSE.
                var foot = new Rect(right.x, win.yMax - 92 * s, right.width, 72 * s);
                Box(foot, Band);
                if (Btn(new Rect(foot.xMax - 250 * s, foot.y + 10 * s, 230 * s, 52 * s), "CLOSE", true)) Hide();
                if (!InGame && _mainMenu != null)
                {
                    // At the main menu: start playing from here. The game's own NEW and LOAD for the chosen mode.
                    string mode = _career ? "CAREER" : "CAMPAIGN";
                    if (Btn(new Rect(foot.x + 20 * s, foot.y + 10 * s, 300 * s, 52 * s), "NEW " + mode, true, true)) Start(_career ? "Career_New" : "New_Campaign");
                    else if (Btn(new Rect(foot.x + 340 * s, foot.y + 10 * s, 300 * s, 52 * s), "LOAD " + mode, true, true)) Start(_career ? "Career_Load" : "Load_Campaign");
                }
            }
            catch (Exception e)
            {
                _failed = true;
                Hide();
                Log.Error("the COOP window failed and is off for this session; COOP uses the popup menu", e);
            }
        }

        void Start(string command)
        {
            BattleTech.UI.MainMenu menu = _mainMenu;
            Hide();
            Log.Info("COOP introduction: " + command);
            menu.ReceiveButtonPress(command);
        }

        // ---------------------------------------------------------------- rows

        float _y;        // next row's top, inside the body
        Rect _body;
        float _contentHeight;

        /// <summary>The sub-tab's rows, in a scroll view when they don't fit (the scroll bar shows only then).</summary>
        void Body(Rect body, Page page)
        {
            bool scroll = _contentHeight > body.height;
            float width = body.width - (scroll ? 24 * Scale : 0);
            _scroll = GUI.BeginScrollView(body, _scroll, new Rect(0, 0, width, Mathf.Max(_contentHeight, body.height)), false, scroll);
            try
            {
                _body = new Rect(0, 0, width, body.height);
                _y = 0;
                if (page != null)
                    foreach (Item item in page.Items)
                        if (Draw(item)) break;
                _contentHeight = _y;
            }
            finally { GUI.EndScrollView(); }
        }

        /// <summary>Draws one item. True when a control closed the window (stop drawing).</summary>
        bool Draw(Item item)
        {
            float s = Scale;
            switch (item.Kind)
            {
                case ItemKind.Section:
                    _y += 10 * s;
                    Fit(new Rect(_body.x, _y, _body.width, 34 * s), item.Title + (item.Text == null ? "" : "   <color=#9DA6AE><size=" + Mathf.RoundToInt(16 * s) + ">" + item.Text + "</size></color>"), CoopLook.Section);
                    _y += 38 * s;
                    Box(new Rect(_body.x, _y, _body.width, Mathf.Max(1, s)), Line);
                    _y += 14 * s;
                    return false;
                case ItemKind.Note:
                {
                    float hgt = Muted.CalcHeight(new GUIContent(item.Text), _body.width);
                    GUI.Label(new Rect(_body.x, _y, _body.width, hgt), item.Text, Muted);
                    _y += hgt + 10 * s;
                    return false;
                }
                case ItemKind.Banner:
                {
                    float textH = Muted.CalcHeight(new GUIContent(item.Text), _body.width - 40 * s);
                    var box = new Rect(_body.x, _y, _body.width, 52 * s + textH);
                    Box(box, Band);
                    Box(new Rect(box.x, box.y, 6 * s, box.height), Amber);
                    Fit(new Rect(box.x + 24 * s, box.y + 8 * s, box.width - 40 * s, 34 * s), "<color=#F5A31A>NEXT</color>   " + item.Title, Label);
                    GUI.Label(new Rect(box.x + 24 * s, box.y + 44 * s, box.width - 40 * s, textH), item.Text, Muted);
                    _y += box.height + 18 * s;
                    return false;
                }
            }

            // A row: colour, title and detail on the left, its controls on the right.
            var row = new Rect(_body.x, _y, _body.width, 56 * s);
            _y += 64 * s;
            float x = row.x;
            if (item.Colour >= 0) { Square(row, x, item.Colour); x += 34 * s; }
            float controlsW = 0;
            foreach (Control c in item.Controls)
                controlsW += c.Kind == ControlKind.Check ? 50 * s : c.Kind == ControlKind.Button ? 280 * s : row.width * item.ChoiceShare + 10 * s;
            float textW = row.xMax - x - controlsW - 10 * s;
            if (string.IsNullOrEmpty(item.Text)) Fit(new Rect(x, row.y, textW, row.height), item.Title, Label);
            else
            {
                Fit(new Rect(x, row.y, textW * 0.55f, row.height), item.Title, Label);
                Fit(new Rect(x + textW * 0.57f, row.y, textW * 0.43f, row.height), item.Text, MutedLine);
            }

            float right = row.xMax;
            for (int k = item.Controls.Count - 1; k >= 0; k--)
            {
                Control c = item.Controls[k];
                if (c.Kind == ControlKind.Check)
                {
                    var cell = new Rect(right - 50 * s, row.y, 50 * s, row.height);
                    if (CoopLook.Check(cell, c.On, c.Enabled)) c.Click?.Invoke();
                    right -= 50 * s;
                }
                else if (c.Kind == ControlKind.Button)
                {
                    var r = new Rect(right - 260 * s, row.y + 6 * s, 260 * s, row.height - 12 * s);
                    bool asking = c.ConfirmId != null && _confirm == c.ConfirmId;
                    if (Btn(r, asking ? "CONFIRM" : c.Text, c.Enabled, c.Primary || asking))
                    {
                        if (c.ConfirmId != null && !asking) _confirm = c.ConfirmId;
                        else
                        {
                            _confirm = null;
                            if (c.Closes) Hide();
                            c.Click?.Invoke();
                            if (c.Closes) return true;
                        }
                    }
                    right -= 280 * s;
                }
                else
                {
                    var area = new Rect(right - row.width * item.ChoiceShare, row.y, row.width * item.ChoiceShare, row.height);
                    int picked = Choice(area, c);
                    if (picked >= 0 && picked != c.Chosen) c.Pick?.Invoke(picked);
                    right -= area.width + 10 * s;
                }
            }
            return false;
        }

        /// <summary>A row of seat buttons; the chosen one is filled in that seat's colour. Returns the pick, or -1.</summary>
        int Choice(Rect area, Control c)
        {
            float s = Scale, gap = 10 * s, bw = Mathf.Min(220 * s, (area.width - gap * (c.Choices.Length - 1)) / Mathf.Max(1, c.Choices.Length));
            int result = -1;
            for (int i = 0; i < c.Choices.Length; i++)
            {
                var r = new Rect(area.xMax - (c.Choices.Length - i) * (bw + gap) + gap, area.y + 6 * s, bw, area.height - 12 * s);
                if (!c.Enabled && i != c.Chosen) continue; // read-only: only the chosen one shows
                float[] rgb = CoopRules.Rgb(c.ColourOf == null ? 0 : c.ColourOf(i));
                if (i == c.Chosen) Box(r, new Color(rgb[0], rgb[1], rgb[2], 1f));
                else Outline(r, Frame, 2 * s);
                Fit(Inside(r), c.Choices[i].ToUpperInvariant(), i == c.Chosen ? CoopLook.Button : new GUIStyle(TabStyle) { fontSize = CoopLook.Button.fontSize, normal = { textColor = c.Enabled ? CoopLook.Text : Grey } });
                if (c.Enabled && i != c.Chosen && GUI.Button(r, "", GUIStyle.none)) result = i;
            }
            return result;
        }
    }
}

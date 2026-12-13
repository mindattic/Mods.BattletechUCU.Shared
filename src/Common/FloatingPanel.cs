using System;
using UnityEngine;
using UnityEngine.UI;

namespace Mods.BattletechUCU.Shared
{
    /// <summary>
    /// One floating panel for every BattletechUCU mod (owner, 2026-12-10: the battle log and the co-op party list share
    /// the same code for drawing, dragging and collapsing). Drawn with Unity's IMGUI from the owner's OnGUI:
    ///  - The mouse away: transparent, only the owner's content shows.
    ///  - Pointed at: a background (Opacity, 90% opaque by default), a white outline and a header band with
    ///    the title and the collapse button
    ///    (and room for the owner's own header buttons, <see cref="Extra"/>).
    ///  - Dragged by its header: solid, with a brighter outline. It stays where it is dropped (owner, 2026-12-12: no corner
    ///    docking). A resizable panel resizes from any edge or corner (the edge under the mouse lights up) and has a grip
    ///    at its lower right.
    ///  - Collapsed: only a small rectangle with its title ("COOP  +"); click or double-click it to expand it, drag it to
    ///    move it. A double-click on the title bar collapses it (owner, 2026-12-12).
    /// Place, size and collapse are kept in Unity PlayerPrefs under the panel's key, one set per screen kind when the owner
    /// sets <see cref="Screen"/> (the main menu, the ship and battle have different layouts). An invisible uGUI image under
    /// the panel stops clicks reaching the game behind it (IMGUI doesn't). Everything by mouse; no keys.
    /// </summary>
    internal sealed class FloatingPanel
    {
        readonly string _pref, _title;
        readonly Vector2 _defaultAt, _defaultSize;
        readonly bool _resizable;
        string _screen = "";
        bool _loaded, _collapsed, _drag, _resize, _moved;
        Vector2 _at, _size, _grab;
        Vector2 _atTab; // the collapsed square's corner (owner, 2026-12-12: it always docks to the nearest corner)
        Rect _lastTab;  // where the collapsed square was last drawn
        GameObject _catcher;
        RectTransform _catchRect;
        GUIStyle _titleStyle, _buttonStyle;
        int _styleFont;

        /// <param name="pref">PlayerPrefs prefix, e.g. "Mods.BattletechUCU.Coop.Party".</param>
        /// <param name="title">Shown in the header and on the collapsed tab.</param>
        /// <param name="defaultAt">Top-left as a fraction of the screen (1 = flush right/bottom) before the player moves it.</param>
        /// <param name="defaultSize">For a resizable panel: its size as a fraction of the screen. Null: sized by its content.</param>
        internal FloatingPanel(string pref, string title, Vector2 defaultAt, Vector2? defaultSize = null)
        {
            _pref = pref;
            _title = title;
            _defaultAt = defaultAt;
            _resizable = defaultSize.HasValue;
            _defaultSize = defaultSize ?? Vector2.zero;
        }

        /// <summary>Which kind of screen the panel is on ("Menu", "Ship", "Battle"): each keeps its own place. "" = one place everywhere.</summary>
        internal string Screen
        {
            get => _screen;
            set { value = value ?? ""; if (value != _screen) { _screen = value; _loaded = false; _drag = _resize = false; } }
        }

        /// <summary>Optional: a screen kind's own starting place and whether it starts collapsed (before the player moves
        /// or opens it there); null for the panel's default. E.g. a screen with no free space starts as its tab.</summary>
        internal Func<string, (Vector2 at, bool collapsed)?> ScreenDefault;

        internal bool Collapsed => _collapsed;

        /// <summary>Show the title in the expanded panel's title bar (owner, 2026-12-12: the COOP panel shows only its
        /// tabs there; its title is on the collapsed rectangle).</summary>
        internal bool TitleWhenOpen = true;

        /// <summary>How wide (px) the owner's own header controls are (Extra), e.g. its tabs; the rest of the title bar
        /// drags the panel (owner, 2026-12-12: "need to be able to drag ... from the title bar when it's expanded").
        /// Negative: all the free header space.</summary>
        internal float ExtraWidth = -1;

        /// <summary>The title bar (with the owner's Extra controls, e.g. tabs) shows whenever the panel is open, not only
        /// while pointed at (owner, 2026-12-12: the tabs are static when the window is expanded).</summary>
        internal bool HeaderAlways;

        /// <summary>The title bar drags from anywhere, the owner's Extra controls (e.g. tabs) included: the owner tells a
        /// click on them from a drag itself (owner, 2026-12-12: "drag from anywhere in the titlebar and tabs").</summary>
        internal bool DragOverExtra;

        /// <summary>Where the last press on the title bar began, and whether it has moved since (a click, not a drag).</summary>
        internal Vector2 PressAt { get; private set; }
        internal bool PressMoved { get; private set; }

        /// <summary>This event let go of a press on the title bar that never moved: a click at PressAt (e.g. on a tab).</summary>
        internal bool Clicked { get; private set; }

        /// <summary>The "–" collapse button at the right of the title bar. Off: the title bar itself collapses (double-click)
        /// and the collapsed rectangle expands (owner, 2026-12-12: the dash hid the panel).</summary>
        internal bool CollapseButton = true;

        /// <summary>The collapsed rectangle reads "TITLE  +"; off, just the title (owner, 2026-12-12: no plus).</summary>
        internal bool PlusOnTab = true;

        int _edges;                 // the edges being dragged (PanelRules.EdgesAt), while resizing
        Rect _startRect;            // the panel when the resize began
        Vector2 _startMouse;

        /// <summary>How opaque the background behind a panel is while the mouse is in it, 0-1 (owner, 2026-12-12: 90% by
        /// default, adjustable in the mod's settings). The mouse away, a panel has no background at all.</summary>
        internal static float Opacity = 0.9f;

        /// <summary>The panel looks the same whether the mouse is on it or not (owner, 2026-12-12: "same opacity all the
        /// time ... no mouse in mouse out change, it's confusing"): its background at Opacity, its outline and title bar.</summary>
        internal bool AlwaysSolid;

        /// <summary>The collapsed panel expands on a double-click only; a press drags it (owner, 2026-12-12). Off: a click expands.</summary>
        internal bool DoubleClickExpands;

        /// <summary>The CollapsedIcon also sits at the left of the open panel's title bar (owner, 2026-12-12: "the upper
        /// left corner of both the collapsed and expanded so people know for sure").</summary>
        internal bool IconInHeader;

        /// <summary>Collapsed, a little square with this icon instead of a rectangle with the title (owner, 2026-12-12:
        /// "a little square with a tiny MechWarrior icon in it"). Null: the title rectangle.</summary>
        internal Texture2D CollapsedIcon;

        /// <summary>Opens the panel if it is collapsed (SeamlessCoop: ENTER opens the battle log's chat line).</summary>
        internal void Expand()
        {
            if (!_loaded) Load();
            if (!_collapsed) return;
            if (_lastTab.width > 0) ExpandAt(_lastTab, UnityEngine.Screen.width, UnityEngine.Screen.height); // the icon stays put
            else { _collapsed = false; Save(); }
        }
        /// <summary>The mouse is on the panel (or it is being dragged or resized).</summary>
        internal bool Hover { get; private set; }
        internal bool Moving => _drag || _resize;
        /// <summary>The header's free space between the title and the panel's buttons, for the owner's own buttons (on hover).</summary>
        internal Rect Extra { get; private set; }
        internal float HeaderHeight { get; private set; }

        string Key(string what) => _pref + "." + what + (_screen.Length > 0 ? "." + _screen : "");

        void Load()
        {
            _loaded = true;
            _at = _defaultAt;
            _size = _defaultSize;
            _collapsed = false;
            var own = ScreenDefault?.Invoke(_screen);
            if (own.HasValue) { _at = own.Value.at; _collapsed = own.Value.collapsed; }
            try
            {
                if (PlayerPrefs.HasKey(Key("X"))) _at = new Vector2(PlayerPrefs.GetFloat(Key("X")), PlayerPrefs.GetFloat(Key("Y")));
                _atTab = PlayerPrefs.HasKey(Key("TX")) ? new Vector2(PlayerPrefs.GetFloat(Key("TX")), PlayerPrefs.GetFloat(Key("TY"))) : _at;
                if (_resizable && PlayerPrefs.HasKey(Key("W"))) _size = new Vector2(PlayerPrefs.GetFloat(Key("W")), PlayerPrefs.GetFloat(Key("H")));
                _collapsed = PlayerPrefs.GetInt(Key("Collapsed"), _collapsed ? 1 : 0) != 0; // nothing saved: the screen's own start
            }
            catch (Exception e) { Log.Error(_title + ": could not read its saved place", e); }
        }

        void Save()
        {
            try
            {
                PlayerPrefs.SetFloat(Key("X"), _at.x);
                PlayerPrefs.SetFloat(Key("Y"), _at.y);
                PlayerPrefs.SetFloat(Key("TX"), _atTab.x);
                PlayerPrefs.SetFloat(Key("TY"), _atTab.y);
                if (_resizable) { PlayerPrefs.SetFloat(Key("W"), _size.x); PlayerPrefs.SetFloat(Key("H"), _size.y); }
                PlayerPrefs.SetInt(Key("Collapsed"), _collapsed ? 1 : 0);
                PlayerPrefs.Save();
            }
            catch (Exception e) { Log.Error(_title + ": could not save its place", e); }
        }

        void Styles(int font)
        {
            if (_titleStyle != null && _styleFont == font && _titleStyle.font == GameLook.Font) return;
            _styleFont = font;
            _titleStyle = new GUIStyle(GUI.skin.label) { font = GameLook.Font, fontSize = font, alignment = TextAnchor.MiddleLeft, wordWrap = false, clipping = TextClipping.Clip };
            _titleStyle.normal.textColor = GameLook.Text;
            _buttonStyle = new GUIStyle(_titleStyle) { alignment = TextAnchor.MiddleCenter };
        }

        /// <summary>The panel is not shown this frame (wrong screen, loading, ...): let go of drags and stop catching clicks.</summary>
        internal void Hide()
        {
            ResizeCursor(0);
            _drag = _resize = false;
            Hover = false;
            if (Event.current != null && Event.current.type == EventType.Repaint) Catch(default(Rect), false);
        }

        /// <summary>The panel failed: stop catching clicks for good.</summary>
        internal void Off()
        {
            _drag = _resize = false;
            if (_catcher != null) _catcher.SetActive(false);
        }

        /// <summary>
        /// Draws the frame and handles the mouse. Call from OnGUI (after GameLook.Begin or the mod's own look). contentSize:
        /// the content's size in pixels (ignored for a resizable panel, whose content fills its size). Returns where to draw
        /// the content, or null when collapsed (nothing more to draw).
        /// </summary>
        internal Rect? Draw(Vector2 contentSize, int font)
        {
            if (!_loaded) Load();
            Styles(font);
            Event e = Event.current;
            float w = UnityEngine.Screen.width, h = UnityEngine.Screen.height;
            // With the icon in it the title bar is the icon's 32 px (owner, 2026-12-12), else sized from the font.
            float headerH = IconInHeader && CollapsedIcon != null ? CollapsedIcon.height : Mathf.Ceil(font * 1.7f); // the icon's own height
            HeaderHeight = headerH;

            Clicked = false;
            if (_collapsed) { Tab(e, w, h, headerH); return null; }

            Vector2 size = _resizable ? new Vector2(Mathf.Max(180, _size.x * w), Mathf.Max(80, _size.y * h))
                                      : new Vector2(Mathf.Max(contentSize.x, TitleWidth() + 3 * headerH), headerH + contentSize.y);
            var r = new Rect(PanelRules.Place(_at.x, w, size.x), PanelRules.Place(_at.y, h, size.y), size.x, size.y);
            var header = new Rect(r.x, r.y, r.width, headerH);
            var collapse = CollapseButton ? new Rect(header.xMax - headerH, header.y, headerH, headerH) : new Rect(header.xMax, header.y, 0, headerH);
            float barEnd = collapse.x;
            var grip = new Rect(r.xMax - headerH * 0.7f, r.yMax - headerH * 0.7f, headerH * 0.7f, headerH * 0.7f);
            float iconW = IconInHeader && CollapsedIcon != null ? headerH : 0;
            float titleEnd = (TitleWhenOpen ? header.x + 8 + TitleWidth() + 8 : header.x + 4) + iconW;
            float band = Mathf.Max(5f, headerH * 0.3f);
            int edgesHere = _resizable && !_drag && !_resize ? PanelRules.EdgesAt(r.x, r.y, r.width, r.height, e.mousePosition.x, e.mousePosition.y, band) : 0;
            float free = Mathf.Max(0, barEnd - 4 - titleEnd);
            Extra = new Rect(titleEnd, header.y, ExtraWidth < 0 ? free : Mathf.Min(free, ExtraWidth), headerH);
            Hover = r.Contains(e.mousePosition) || _drag || _resize;
            if (e.type == EventType.Repaint) Catch(r, Hover);

            if (e.type == EventType.MouseDown && e.button == 0 && Hover)
            {
                if (CollapseButton && collapse.Contains(e.mousePosition)) { CollapseAt(r, w, h); e.Use(); Tab(Event.current, w, h, headerH); return null; }
                if (_resizable && (grip.Contains(e.mousePosition) || edgesHere != 0))
                {
                    // Resize from any edge or corner (owner, 2026-12-12); the grip is the lower-right corner.
                    _resize = true; _edges = grip.Contains(e.mousePosition) ? 2 | 8 : edgesHere; _startRect = r; _startMouse = e.mousePosition; e.Use();
                }
                else if (header.Contains(e.mousePosition) && (DragOverExtra || !Extra.Contains(e.mousePosition)) && e.clickCount == 2)
                {
                    // Owner, 2026-12-12: a double-click on the title bar collapses (and on the collapsed rectangle expands).
                    CollapseAt(r, w, h); e.Use(); Tab(Event.current, w, h, headerH); return null;
                }
                else if (header.Contains(e.mousePosition) && (DragOverExtra || !Extra.Contains(e.mousePosition)))
                {
                    _drag = true; _grab = e.mousePosition - r.position; PressAt = e.mousePosition; PressMoved = false; e.Use();
                }
            }
            else if (e.type == EventType.MouseDrag && (_drag || _resize))
            {
                if (_drag)
                {
                    if ((e.mousePosition - PressAt).sqrMagnitude > 16) PressMoved = true;
                    if (PressMoved) { Vector2 to = e.mousePosition - _grab; _at = new Vector2(to.x / Mathf.Max(1, w), to.y / Mathf.Max(1, h)); }
                }
                else
                {
                    Vector2 d = e.mousePosition - _startMouse;
                    var n = PanelRules.Resize(_startRect.x, _startRect.y, _startRect.width, _startRect.height, _edges, d.x, d.y, 180, 80);
                    _size = new Vector2(n.w / Mathf.Max(1, w), n.h / Mathf.Max(1, h));
                    _at = new Vector2(n.x / Mathf.Max(1, w), n.y / Mathf.Max(1, h));
                }
                e.Use();
            }
            else if (e.rawType == EventType.MouseUp && (_drag || _resize))
            {
                if (_drag && PressMoved) Drop(r.x, r.y, r.width, r.height, w, h);
                else if (_drag) Clicked = true;
                _drag = _resize = false;
                Save();
                e.Use();
            }

            // Frame: solid while moving; a white outline and the header while pointed at; transparent otherwise.
            if (Moving) { GameLook.Box(r, new Color(GameLook.Panel.r, GameLook.Panel.g, GameLook.Panel.b, 0.92f)); GameLook.Outline(r, Color.white, 2); }
            else if (AlwaysSolid)
            {
                GameLook.Box(r, new Color(GameLook.Panel.r, GameLook.Panel.g, GameLook.Panel.b, Mathf.Clamp01(Opacity)));
                GameLook.Outline(r, GameLook.Line, 1);
            }
            else if (Hover)
            {
                GameLook.Box(r, new Color(GameLook.Panel.r, GameLook.Panel.g, GameLook.Panel.b, Mathf.Clamp01(Opacity)));
                GameLook.Outline(r, new Color(1f, 1f, 1f, 0.85f), 1);
            }
            ResizeCursor(_resize ? _edges : (Hover && !_drag ? edgesHere : 0));
            if (Hover || HeaderAlways || AlwaysSolid)
            {
                GameLook.Box(header, new Color(GameLook.Band.r, GameLook.Band.g, GameLook.Band.b, AlwaysSolid ? Mathf.Clamp01(Opacity) : Hover ? 0.9f : 0.6f));
                if (iconW > 0) GUI.DrawTexture(new Rect(header.x, header.y, CollapsedIcon.width, CollapsedIcon.height), CollapsedIcon, ScaleMode.StretchToFill, true); // the same as the square
                if (TitleWhenOpen) GUI.Label(new Rect(header.x + 8 + iconW, header.y, TitleWidth() + 8, headerH), _title, _titleStyle);
                if (CollapseButton) GUI.Label(collapse, "–", _buttonStyle);
            }
            if (_resizable && (Hover || AlwaysSolid)) GUI.Label(grip, "◢", _buttonStyle);
            if (Hover)
            {
                // The edge under the mouse lights up: drag it to resize.
                int lit = _resize ? _edges : edgesHere;
                if ((lit & 1) != 0) GameLook.Box(new Rect(r.x, r.y, 2, r.height), Color.white);
                if ((lit & 2) != 0) GameLook.Box(new Rect(r.xMax - 2, r.y, 2, r.height), Color.white);
                if ((lit & 4) != 0) GameLook.Box(new Rect(r.x, r.y, r.width, 2), Color.white);
                if ((lit & 8) != 0) GameLook.Box(new Rect(r.x, r.yMax - 2, r.width, 2), Color.white);
            }
            return new Rect(r.x, r.y + headerH, r.width, r.height - headerH);
        }

        float TitleWidth() => Mathf.Ceil(_titleStyle.CalcSize(new GUIContent(_title)).x);

        // ------------------------------------------------------------------ icons

        /// <summary>
        /// A crisp (point filtered) icon from a grid of characters, one per pixel, top row first; colour gives each
        /// character's colour, null for clear (owner, 2026-12-12: "make it constructable with pixels").
        /// </summary>
        internal static Texture2D Pixels(string[] rows, Func<char, Color32?> colour)
        {
            if (rows == null || rows.Length == 0 || colour == null) return null;
            int h = rows.Length, w = rows[0].Length;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    string row = rows[h - 1 - y]; // texture rows run bottom to top
                    px[y * w + x] = (x < row.Length ? colour(row[x]) : null) ?? new Color32(0, 0, 0, 0);
                }
            t.SetPixels32(px);
            t.Apply();
            return t;
        }

        // ------------------------------------------------------------------ resize cursors

        static Texture2D _cursorH, _cursorV, _cursorD1, _cursorD2, _gameCursor;
        static bool _gameCursorRead;
        static int _cursorShown; // the edges whose cursor is up (0: the game's own)

        /// <summary>
        /// The mouse cursor over an edge (owner, 2026-12-12): <> on the left or right edge, up/down on the top or bottom, a
        /// diagonal double arrow at a corner; the game's own cursor (SetCursorOnStart.cursorTexture) everywhere else.
        /// </summary>
        static void ResizeCursor(int edges)
        {
            if (edges == _cursorShown) return;
            try
            {
                if (!_gameCursorRead)
                {
                    _gameCursorRead = true;
                    var type = HarmonyLib.AccessTools.TypeByName("SetCursorOnStart");
                    var owner = type == null ? null : UnityEngine.Object.FindObjectOfType(type);
                    _gameCursor = owner == null ? null : HarmonyLib.AccessTools.Field(type, "cursorTexture")?.GetValue(owner) as Texture2D;
                }
                bool side = (edges & 3) != 0, end = (edges & 12) != 0;
                Texture2D t = edges == 0 ? null
                    : side && end ? (((edges & 1) != 0) == ((edges & 4) != 0) ? D1() : D2())
                    : side ? H() : V();
                if (t == null) Cursor.SetCursor(_gameCursor, Vector2.zero, CursorMode.Auto);
                else Cursor.SetCursor(t, new Vector2(16, 16), CursorMode.Auto);
                _cursorShown = edges;
            }
            catch (Exception e) { _cursorShown = edges; Log.Error("panel: could not change the mouse cursor", e); }
        }

        static Texture2D H() => _cursorH ?? (_cursorH = Arrow((x, y) => Math.Abs(y - 15.5f) <= 1.2f && x >= 4 && x <= 27 || Head(x, y, 4, 15.5f, 1, 0) || Head(x, y, 27, 15.5f, -1, 0)));
        static Texture2D V() => _cursorV ?? (_cursorV = Arrow((x, y) => Math.Abs(x - 15.5f) <= 1.2f && y >= 4 && y <= 27 || Head(x, y, 15.5f, 4, 0, 1) || Head(x, y, 15.5f, 27, 0, -1)));
        // A corner: top-left/bottom-right, or top-right/bottom-left (texture rows run bottom to top).
        static Texture2D D1() => _cursorD1 ?? (_cursorD1 = Arrow((x, y) => Diagonal(x, 31 - y)));
        static Texture2D D2() => _cursorD2 ?? (_cursorD2 = Arrow((x, y) => Diagonal(x, y)));

        static bool Diagonal(float x, float y) =>
            Math.Abs(x - y) <= 1.6f && x >= 6 && x <= 25 || Head(x, y, 6, 6, 0.7071f, 0.7071f) || Head(x, y, 25, 25, -0.7071f, -0.7071f);

        /// <summary>A filled arrowhead with its tip at (tx, ty), opening in the direction (dx, dy).</summary>
        static bool Head(float x, float y, float tx, float ty, float dx, float dy)
        {
            float along = (x - tx) * dx + (y - ty) * dy, across = Math.Abs((x - tx) * -dy + (y - ty) * dx);
            return along >= 0 && along <= 7 && across <= along * 0.9f + 0.6f;
        }

        /// <summary>A 32x32 cursor: the shape in white with a black outline, the rest clear.</summary>
        static Texture2D Arrow(Func<float, float, bool> shape)
        {
            var t = new Texture2D(32, 32, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            var px = new Color32[32 * 32];
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++)
                {
                    bool on = shape(x, y), edge = false;
                    if (!on)
                        for (int oy = -1; oy <= 1 && !edge; oy++)
                            for (int ox = -1; ox <= 1 && !edge; ox++) edge = shape(x + ox, y + oy);
                    px[y * 32 + x] = on ? new Color32(255, 255, 255, 255) : edge ? new Color32(0, 0, 0, 255) : new Color32(0, 0, 0, 0);
                }
            t.SetPixels32(px);
            t.Apply();
            return t;
        }

        /// <summary>Collapses into the screen corner nearest the open panel (owner, 2026-12-12: "always dock the skull to the
        /// nearest corner ... when collapsed, dock the skull to the new nearest corner"); the open panel keeps its place.</summary>
        void CollapseAt(Rect open, float w, float h)
        {
            var c = PanelRules.NearestCorner(open.center.x / Mathf.Max(1, w), open.center.y / Mathf.Max(1, h));
            _atTab = new Vector2(c.x, c.y);
            _collapsed = true;
            Save();
        }

        /// <summary>Opens where the panel was last open (owner, 2026-12-12: "remember position of last expanded window").</summary>
        void ExpandAt(Rect square, float w, float h)
        {
            _collapsed = false;
            Save();
        }

        void Drop(float x, float y, float width, float height, float w, float h)
        {
            var s = PanelRules.Drop(x / Mathf.Max(1, w), y / Mathf.Max(1, h));
            _at = new Vector2(s.x, s.y);
        }

        void Tab(Event e, float w, float h, float headerH)
        {
            string text = PlusOnTab ? PanelRules.TabText(_title) : (_title ?? "").ToUpperInvariant();
            float side = CollapsedIcon != null ? CollapsedIcon.width : 32f; // the icon's own size: as little space as possible
            float tw = CollapsedIcon != null ? side : Mathf.Max(_titleStyle.CalcSize(new GUIContent(text)).x + 16, headerH * 4);
            float th = CollapsedIcon != null ? side : headerH;
            var tab = new Rect(PanelRules.Place(_atTab.x, w, tw), PanelRules.Place(_atTab.y, h, th), tw, th);
            _lastTab = tab;
            Extra = default(Rect);
            Hover = tab.Contains(e.mousePosition) || _drag;
            if (e.type == EventType.Repaint) Catch(tab, Hover);
            if (e.type == EventType.MouseDown && e.button == 0 && tab.Contains(e.mousePosition) && e.clickCount == 2 && DoubleClickExpands)
            {
                _drag = false; ExpandAt(tab, w, h); e.Use(); // owner, 2026-12-12: double-click expands
            }
            else if (e.type == EventType.MouseDown && e.button == 0 && tab.Contains(e.mousePosition)) { _drag = true; _moved = false; _grab = e.mousePosition - tab.position; e.Use(); }
            else if (e.type == EventType.MouseDrag && _drag)
            {
                Vector2 to = e.mousePosition - _grab;
                _atTab = new Vector2(to.x / Mathf.Max(1, w), to.y / Mathf.Max(1, h));
                _moved = true;
                e.Use();
            }
            else if (e.rawType == EventType.MouseUp && _drag)
            {
                _drag = false;
                if (_moved) { var d = PanelRules.NearestCorner(tab.center.x / Mathf.Max(1, w), tab.center.y / Mathf.Max(1, h)); _atTab = new Vector2(d.x, d.y); } // docks to the nearest corner
                else if (!DoubleClickExpands) ExpandAt(tab, w, h); // a click (no drag) expands it
                Save();
                e.Use();
            }
            if (_drag && _moved) { GameLook.Box(tab, GameLook.Panel); GameLook.Outline(tab, Color.white, 2); }
            else if (CollapsedIcon != null)
            {
                // The square: the panel's background colour and a thin border, the same all the time.
                GameLook.Box(tab, new Color(GameLook.Panel.r, GameLook.Panel.g, GameLook.Panel.b, Mathf.Max(0.85f, Mathf.Clamp01(Opacity))));
                GameLook.Outline(tab, Hover ? new Color(1f, 1f, 1f, 0.9f) : GameLook.Line, 1);
            }
            else
            {
                GameLook.Box(tab, new Color(GameLook.Band.r, GameLook.Band.g, GameLook.Band.b, 0.85f));
                GameLook.Outline(tab, Hover ? new Color(1f, 1f, 1f, 0.85f) : GameLook.Line, 1);
            }
            if (CollapsedIcon != null)
            {
                // The icon at its own size (one texel per pixel, point filtered: crisp); its empty edge leaves room for the border.
                GUI.DrawTexture(new Rect(tab.x, tab.y, CollapsedIcon.width, CollapsedIcon.height), CollapsedIcon, ScaleMode.StretchToFill, true);
            }
            else GUI.Label(new Rect(tab.x + 8, tab.y, tab.width - 16, tab.height), text, _titleStyle);
        }

        /// <summary>An invisible uGUI image under the panel while it is pointed at, so clicks don't reach the game behind it.</summary>
        void Catch(Rect r, bool on)
        {
            if (_catcher == null && on)
            {
                _catcher = new GameObject("BattletechUCU.FloatingPanel.ClickCatcher." + _pref);
                UnityEngine.Object.DontDestroyOnLoad(_catcher);
                Canvas canvas = _catcher.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 31999;
                _catcher.AddComponent<GraphicRaycaster>();
                var img = new GameObject("Area");
                img.transform.SetParent(_catcher.transform, false);
                Image image = img.AddComponent<Image>();
                image.color = new Color(0, 0, 0, 0);
                image.raycastTarget = true;
                _catchRect = image.rectTransform;
                _catchRect.anchorMin = _catchRect.anchorMax = _catchRect.pivot = Vector2.zero;
            }
            if (_catcher == null) return;
            if (_catcher.activeSelf != on) _catcher.SetActive(on);
            if (!on) return;
            _catchRect.anchoredPosition = new Vector2(r.x, UnityEngine.Screen.height - r.yMax);
            _catchRect.sizeDelta = new Vector2(r.width, r.height);
        }
    }
}

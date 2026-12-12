using System;
using UnityEngine;
using UnityEngine.UI;

namespace Mods.BattletechUCU.Shared
{
    /// <summary>
    /// One floating panel for every BattletechUCU mod (owner, 2026-12-10: the battle log and the co-op party list share
    /// the same code for drawing, dragging and collapsing). Drawn with Unity's IMGUI from the owner's OnGUI:
    ///  - The mouse away: transparent, only the owner's content shows.
    ///  - Pointed at: a white outline and a header band with the title, the corner button and the collapse button
    ///    (and room for the owner's own header buttons, <see cref="Extra"/>).
    ///  - Dragged by its header: solid, with a brighter outline. It stays where it is dropped; dropped near a corner it snaps into it; the corner
    ///    button sends it to the next corner clockwise (PanelRules). A resizable panel has a grip at its lower right.
    ///  - Collapsed: only a tab with its title ("PARTY  +", "BATTLE LOG  +"); click the tab to expand it, drag it to move it.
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
            float headerH = Mathf.Ceil(font * 1.7f);
            HeaderHeight = headerH;

            if (_collapsed) { Tab(e, w, h, headerH); return null; }

            Vector2 size = _resizable ? new Vector2(Mathf.Max(180, _size.x * w), Mathf.Max(80, _size.y * h))
                                      : new Vector2(Mathf.Max(contentSize.x, TitleWidth() + 3 * headerH), headerH + contentSize.y);
            var r = new Rect(PanelRules.Place(_at.x, w, size.x), PanelRules.Place(_at.y, h, size.y), size.x, size.y);
            var header = new Rect(r.x, r.y, r.width, headerH);
            var collapse = new Rect(header.xMax - headerH, header.y, headerH, headerH);
            var corner = new Rect(collapse.x - headerH, header.y, headerH, headerH);
            var grip = new Rect(r.xMax - headerH * 0.7f, r.yMax - headerH * 0.7f, headerH * 0.7f, headerH * 0.7f);
            float titleEnd = header.x + 8 + TitleWidth() + 8;
            Extra = new Rect(titleEnd, header.y, Mathf.Max(0, corner.x - 4 - titleEnd), headerH);
            Hover = r.Contains(e.mousePosition) || _drag || _resize;
            if (e.type == EventType.Repaint) Catch(r, Hover);

            if (e.type == EventType.MouseDown && e.button == 0 && Hover)
            {
                if (collapse.Contains(e.mousePosition)) { _collapsed = true; Save(); e.Use(); Tab(Event.current, w, h, headerH); return null; }
                if (corner.Contains(e.mousePosition)) { var c = PanelRules.NextCorner(_at.x, _at.y); _at = new Vector2(c.x, c.y); Save(); e.Use(); }
                else if (_resizable && grip.Contains(e.mousePosition)) { _resize = true; _grab = new Vector2(r.xMax, r.yMax) - e.mousePosition; e.Use(); }
                else if (header.Contains(e.mousePosition) && !Extra.Contains(e.mousePosition)) { _drag = true; _grab = e.mousePosition - r.position; e.Use(); }
            }
            else if (e.type == EventType.MouseDrag && (_drag || _resize))
            {
                if (_drag) { Vector2 to = e.mousePosition - _grab; _at = new Vector2(to.x / Mathf.Max(1, w), to.y / Mathf.Max(1, h)); }
                else
                {
                    Vector2 c = e.mousePosition + _grab;
                    _size = new Vector2(Mathf.Max(180, c.x - r.x) / Mathf.Max(1, w), Mathf.Max(80, c.y - r.y) / Mathf.Max(1, h));
                    _at = new Vector2(r.x / Mathf.Max(1, w), r.y / Mathf.Max(1, h)); // resizing from a corner keeps the top-left still
                }
                e.Use();
            }
            else if (e.rawType == EventType.MouseUp && (_drag || _resize))
            {
                if (_drag) Drop(r.x, r.y, r.width, r.height, w, h);
                _drag = _resize = false;
                Save();
                e.Use();
            }

            // Frame: solid while moving; a white outline and the header while pointed at; transparent otherwise.
            if (Moving) { GameLook.Box(r, new Color(GameLook.Panel.r, GameLook.Panel.g, GameLook.Panel.b, 0.92f)); GameLook.Outline(r, Color.white, 2); }
            else if (Hover) GameLook.Outline(r, new Color(1f, 1f, 1f, 0.85f), 1);
            if (Hover)
            {
                GameLook.Box(header, new Color(GameLook.Band.r, GameLook.Band.g, GameLook.Band.b, 0.9f));
                GUI.Label(new Rect(header.x + 8, header.y, TitleWidth() + 8, headerH), _title, _titleStyle);
                GUI.Label(corner, PanelRules.CornerGlyph(_at.x, _at.y), _buttonStyle);
                GUI.Label(collapse, "–", _buttonStyle);
                if (_resizable) GUI.Label(grip, "◢", _buttonStyle);
            }
            return new Rect(r.x, r.y + headerH, r.width, r.height - headerH);
        }

        float TitleWidth() => Mathf.Ceil(_titleStyle.CalcSize(new GUIContent(_title)).x);

        void Drop(float x, float y, float width, float height, float w, float h)
        {
            var s = PanelRules.Snap(x / Mathf.Max(1, w), y / Mathf.Max(1, h), width / Mathf.Max(1, w), height / Mathf.Max(1, h));
            _at = new Vector2(s.x, s.y);
        }

        void Tab(Event e, float w, float h, float headerH)
        {
            string text = PanelRules.TabText(_title);
            float tw = Mathf.Max(_titleStyle.CalcSize(new GUIContent(text)).x + 16, headerH * 4);
            var tab = new Rect(PanelRules.Place(_at.x, w, tw), PanelRules.Place(_at.y, h, headerH), tw, headerH);
            Extra = default(Rect);
            Hover = tab.Contains(e.mousePosition) || _drag;
            if (e.type == EventType.Repaint) Catch(tab, Hover);
            if (e.type == EventType.MouseDown && e.button == 0 && tab.Contains(e.mousePosition)) { _drag = true; _moved = false; _grab = e.mousePosition - tab.position; e.Use(); }
            else if (e.type == EventType.MouseDrag && _drag)
            {
                Vector2 to = e.mousePosition - _grab;
                _at = new Vector2(to.x / Mathf.Max(1, w), to.y / Mathf.Max(1, h));
                _moved = true;
                e.Use();
            }
            else if (e.rawType == EventType.MouseUp && _drag)
            {
                _drag = false;
                if (_moved) Drop(tab.x, tab.y, tab.width, tab.height, w, h);
                else _collapsed = false; // a click (no drag) expands it
                Save();
                e.Use();
            }
            if (_drag && _moved) { GameLook.Box(tab, GameLook.Panel); GameLook.Outline(tab, Color.white, 2); }
            else
            {
                GameLook.Box(tab, new Color(GameLook.Band.r, GameLook.Band.g, GameLook.Band.b, 0.85f));
                GameLook.Outline(tab, Hover ? new Color(1f, 1f, 1f, 0.85f) : GameLook.Line, 1);
            }
            GUI.Label(new Rect(tab.x + 8, tab.y, tab.width - 16, tab.height), text, _titleStyle);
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

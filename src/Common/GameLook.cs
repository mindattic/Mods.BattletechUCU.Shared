using System;
using System.Collections.Generic;
using System.Linq;
using BattleTech.UI;
using HarmonyLib;
using HBS;
using UnityEngine;

namespace Mods.BattletechUCU.Shared
{
    /// <summary>
    /// The game's own look for every screen a BattletechUCU mod draws with IMGUI (BattleLog's window, BattleMechs' setup;
    /// the co-op mods' COOP screens use CoopLook, the same look with more widgets): colours from the game's palette
    /// (UIManager.UIColorRefs), the font the game's text is made from (its most-used TextMeshPro font's Unity font, read
    /// by reflection), with hand-matched fallbacks. Text that doesn't fit scrolls (Fit), never wraps or is cut.
    /// </summary>
    internal static class GameLook
    {
        internal static Color Panel = new Color(0.035f, 0.037f, 0.042f, 0.97f);
        internal static Color Band = new Color(0.10f, 0.105f, 0.115f, 1f);
        internal static Color Line = new Color(1f, 1f, 1f, 0.22f);
        internal static Color Frame = new Color(1f, 1f, 1f, 0.55f);
        internal static Color Text = new Color(0.93f, 0.93f, 0.93f, 1f);
        internal static Color Grey = new Color(0.62f, 0.65f, 0.68f, 1f);
        internal static Color Amber = new Color(0.96f, 0.64f, 0.10f, 1f);
        internal static Color Light = new Color(0.86f, 0.87f, 0.88f, 1f);       // light buttons
        internal static Color Dark = new Color(0.08f, 0.08f, 0.09f, 1f);        // text on light buttons
        internal static Color Off = new Color(0.35f, 0.36f, 0.37f, 1f);         // a disabled button

        static bool _palette, _fontLooked;
        static float _paletteTry;
        static Font _font;
        internal static Font Font { get { if (!_fontLooked) { _fontLooked = true; _font = GameFont(); } return _font; } }

        internal static void Begin()
        {
            if (_palette || Time.unscaledTime < _paletteTry) return;
            _paletteTry = Time.unscaledTime + 3f;
            try
            {
                if (!LazySingletonBehavior<UIManager>.HasInstance) return;
                UIColorRefs c = LazySingletonBehavior<UIManager>.Instance.UIColorRefs;
                if (c == null) return;
                Panel = Opaque(c.popupBackFillDark, Panel, 0.97f);
                Band = Opaque(c.darkGray, Band, 1f);
                Line = Usable(c.whiteQuarter, Line);
                Frame = Usable(c.whiteHalf, Frame);
                Text = Usable(c.white, Text);
                Grey = Usable(c.medGray, Grey);
                Amber = Usable(c.gold, Amber);
                _palette = true;
                Log.Info("look: the game's palette");
            }
            catch (Exception e) { _palette = true; Log.Error("look: could not read the game's palette; using the built-in colours", e); }
        }

        static Color Usable(Color game, Color fallback) => game.a <= 0.01f ? fallback : game;
        static Color Opaque(Color game, Color fallback, float alpha) { Color c = Usable(game, fallback); c.a = alpha; return c; }

        static Font GameFont()
        {
            try
            {
                Type tmpFont = AccessTools.TypeByName("TMPro.TMP_FontAsset"), tmpText = AccessTools.TypeByName("TMPro.TMP_Text");
                if (tmpFont != null && tmpText != null)
                {
                    var source = AccessTools.Property(tmpFont, "sourceFontFile");
                    var fontOf = AccessTools.Property(tmpText, "font");
                    var uses = new Dictionary<UnityEngine.Object, int>();
                    foreach (UnityEngine.Object t in Resources.FindObjectsOfTypeAll(tmpText))
                        if (fontOf?.GetValue(t, null) is UnityEngine.Object fa && fa != null) uses[fa] = uses.TryGetValue(fa, out int n) ? n + 1 : 1;
                    foreach (var pair in uses.OrderByDescending(p => p.Value))
                        if (source?.GetValue(pair.Key, null) is Font f && f != null) { Log.Info("look: the game's font " + f.name); return f; }
                }
                Font[] fonts = Resources.FindObjectsOfTypeAll<Font>();
                foreach (string want in new[] { "Rajdhani", "Teko", "Barlow", "Roboto Condensed", "Oswald", "DIN" })
                {
                    Font f = fonts.FirstOrDefault(x => x != null && x.name.IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0);
                    if (f != null) { Log.Info("look: font " + f.name); return f; }
                }
            }
            catch (Exception e) { Log.Error("look: could not look for the game's font", e); }
            return null;
        }

        static Texture2D _white;
        static Texture2D White
        {
            get
            {
                if (_white == null) { _white = new Texture2D(1, 1); _white.SetPixel(0, 0, Color.white); _white.Apply(); _white.hideFlags = HideFlags.HideAndDontSave; }
                return _white;
            }
        }

        internal static void Box(Rect r, Color c)
        {
            Color old = GUI.color; GUI.color = c; GUI.DrawTexture(r, White); GUI.color = old;
        }

        internal static void Outline(Rect r, Color c, float w)
        {
            Box(new Rect(r.x, r.y, r.width, w), c); Box(new Rect(r.x, r.yMax - w, r.width, w), c);
            Box(new Rect(r.x, r.y, w, r.height), c); Box(new Rect(r.xMax - w, r.y, w, r.height), c);
        }

        /// <summary>The screen's scale against 1080p (sizes in these helpers are 1080p pixels times this).</summary>
        internal static float Scale => Mathf.Max(0.6f, Screen.height / 1080f);

        /// <summary>The game's popup panel: dark fill, a thin line and gold corner marks.</summary>
        internal static void PanelBox(Rect r)
        {
            float s = Scale, len = 14 * s, w = 2 * s;
            Box(r, Panel);
            Outline(r, Line, 1);
            Box(new Rect(r.x, r.y, len, w), Amber); Box(new Rect(r.x, r.y, w, len), Amber);
            Box(new Rect(r.xMax - len, r.y, len, w), Amber); Box(new Rect(r.xMax - w, r.y, w, len), Amber);
            Box(new Rect(r.x, r.yMax - w, len, w), Amber); Box(new Rect(r.x, r.yMax - len, w, len), Amber);
            Box(new Rect(r.xMax - len, r.yMax - w, len, w), Amber); Box(new Rect(r.xMax - w, r.yMax - len, w, len), Amber);
        }

        /// <summary>A text style in the game's font at a 1080p size.</summary>
        internal static GUIStyle Style(int size1080, Color colour, TextAnchor align = TextAnchor.MiddleLeft) =>
            new GUIStyle { font = Font, fontSize = Mathf.RoundToInt(size1080 * Scale), wordWrap = false, richText = false, alignment = align, normal = { textColor = colour } };

        /// <summary>One line of text in r. Too wide, it shrinks to fit (then ends in "…"); it never scrolls or blinks (TextScroll).</summary>
        internal static void Fit(Rect r, string text, GUIStyle style)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (style.wordWrap) style = new GUIStyle(style) { wordWrap = false };
            float need = style.CalcSize(new GUIContent(text)).x;
            if (need <= r.width) { GUI.Label(r, text, style); return; }
            // Too wide: shrink the font (TextScroll.FitScale), then cut with "…" if it still doesn't fit. Never scrolls.
            int size = style.fontSize > 0 ? style.fontSize : style.font != null ? style.font.fontSize : 14;
            var small = new GUIStyle(style) { fontSize = Mathf.Max(1, Mathf.FloorToInt(size * TextScroll.FitScale(need, r.width))), clipping = TextClipping.Clip };
            GUI.Label(r, TextScroll.Cut(text, r.width, t => small.CalcSize(new GUIContent(t)).x), small);
        }

        /// <summary>The game's button: light with a frame (gold when primary, grey when disabled). True when clicked.</summary>
        internal static bool Btn(Rect r, string text, bool enabled, bool primary = false)
        {
            float s = Scale;
            Box(r, !enabled ? Off : primary ? Amber : r.Contains(Event.current.mousePosition) ? Color.white : Light);
            Outline(new Rect(r.x - 3 * s, r.y - 3 * s, r.width + 6 * s, r.height + 6 * s), enabled ? Frame : Line, Mathf.Max(1, s));
            Fit(new Rect(r.x + 8 * s, r.y, r.width - 16 * s, r.height), text, Style(18, Dark, TextAnchor.MiddleCenter));
            return enabled && GUI.Button(r, "", GUIStyle.none);
        }

        internal static Color Hex(string rrggbb, Color fallback)
        {
            if (rrggbb != null && rrggbb.Length == 6 && ColorUtility.TryParseHtmlString("#" + rrggbb, out Color c)) return c;
            return fallback;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using BattleTech.UI;
using HarmonyLib;
using HBS;
using UnityEngine;

using Mods.BattletechUCU.Shared;

namespace Mods.BattletechUCU.Coop.Patches
{
    /// <summary>
    /// The one look every screen the mod draws shares (the COOP window and its tabs, the players list, and any menu added
    /// later), so they sit in the game as if the game drew them. Colours come from the game's own palette
    /// (<c>UIManager.UIColorRefs</c>: the gold accent, the grays, the popup back fill), the font from the game's own text
    /// (the TextMeshPro font most of its labels use, through the Unity font it was made from), and the controls follow
    /// the game's Settings menu: titled, underlined sections; one row per thing with its control on the right; square
    /// gold checkboxes; light buttons with a frame; a gold primary button. Text that doesn't fit scrolls (Fit).
    ///
    /// New screens use these styles and widgets instead of their own: that is the standard (CLAUDE.md). Anything the game
    /// doesn't offer keeps the fallback values below, which were matched to the Settings menu by eye.
    /// </summary>
    internal static class CoopLook
    {
        // ---------------------------------------------------------------- palette (the game's, once it is loaded)

        internal static Color Panel = new Color(0.035f, 0.037f, 0.042f, 0.97f); // popup back fill
        internal static Color Band = new Color(0.10f, 0.105f, 0.115f, 1f);      // section and header bands
        internal static Color Line = new Color(1f, 1f, 1f, 0.22f);              // underlines
        internal static Color Frame = new Color(1f, 1f, 1f, 0.55f);             // control frames
        internal static Color Text = new Color(0.93f, 0.93f, 0.93f, 1f);
        internal static Color Grey = new Color(0.62f, 0.65f, 0.68f, 1f);        // muted text
        internal static Color Amber = new Color(0.96f, 0.64f, 0.10f, 1f);       // the game's gold: checkboxes, primary buttons
        internal static Color Light = new Color(0.86f, 0.87f, 0.88f, 1f);       // light buttons
        internal static Color Dark = new Color(0.08f, 0.08f, 0.09f, 1f);        // text on light buttons
        internal static Color Off = new Color(0.35f, 0.36f, 0.37f, 1f);         // a disabled button

        static bool _palette;
        static float _paletteTry;

        /// <summary>Takes the game's palette once its UI manager is up (tried every few seconds until then).</summary>
        static void ReadPalette()
        {
            if (_palette || Time.unscaledTime < _paletteTry) return;
            _paletteTry = Time.unscaledTime + 3f;
            try
            {
                if (!LazySingletonBehavior<UIManager>.HasInstance) return; // never create the game's UI manager ourselves
                UIColorRefs c = LazySingletonBehavior<UIManager>.Instance.UIColorRefs;
                if (c == null) return;
                Panel = Opaque(c.popupBackFillDark, Panel, 0.97f);
                Band = Opaque(c.darkGray, Band, 1f);
                Line = Usable(c.whiteQuarter, Line);
                Frame = Usable(c.whiteHalf, Frame);
                Text = Usable(c.white, Text);
                Grey = Usable(c.medGray, Grey);
                Amber = Usable(c.gold, Amber);
                Light = Usable(c.lightGray, Light);
                Dark = Usable(c.black, Dark);
                Off = Usable(c.disabled, Off);
                _palette = true;
                Fills.Clear();
                _styledAt = -1;
                Log.Info("COOP look: the game's palette: panel " + Hex(Panel) + ", band " + Hex(Band) + ", text " + Hex(Text) + ", muted " + Hex(Grey) +
                         ", gold " + Hex(Amber) + ", light " + Hex(Light) + ", disabled " + Hex(Off));
            }
            catch (Exception e)
            {
                _palette = true; // keep the fallback colours; don't retry every frame
                Log.Error("COOP look: could not read the game's palette; using the built-in colours", e);
            }
        }

        /// <summary>A palette entry the game left empty (clear) keeps the fallback.</summary>
        static Color Usable(Color game, Color fallback) => game.a <= 0.01f ? fallback : game;
        static Color Opaque(Color game, Color fallback, float alpha) { Color c = Usable(game, fallback); c.a = alpha; return c; }
        static string Hex(Color c) => "#" + ColorUtility.ToHtmlStringRGBA(c);

        // ---------------------------------------------------------------- font (the game's)

        static Font _font;
        static bool _fontLooked;

        /// <summary>
        /// The game's UI typeface. Its labels are TextMeshPro; IMGUI can't draw those, so this takes the Unity font the most
        /// used TextMeshPro font was made from (read by reflection: the mod doesn't reference TextMeshPro). If none carries
        /// one, a loaded Unity font of the same families, else Unity's default.
        /// </summary>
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
                        if (source?.GetValue(pair.Key, null) is Font f && f != null)
                        {
                            Log.Info("COOP look: the game's font: " + f.name + " (from " + pair.Key.name + ", used by " + pair.Value + " labels)");
                            return f;
                        }
                    Log.Info("COOP look: the game's text fonts (" + string.Join(", ", uses.OrderByDescending(p => p.Value).Take(8).Select(p => p.Key.name + " x" + p.Value).ToArray()) +
                             ") carry no Unity font; looking for one by name");
                }
                Font[] fonts = Resources.FindObjectsOfTypeAll<Font>();
                foreach (string want in new[] { "Rajdhani", "Teko", "Barlow", "Roboto Condensed", "Oswald", "DIN" })
                {
                    Font f = fonts.FirstOrDefault(x => x != null && x.name.IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0);
                    if (f != null) { Log.Info("COOP look: font " + f.name); return f; }
                }
                Log.Info("COOP look: no game font found (" + string.Join(", ", fonts.Select(f => f.name).Distinct().Take(20).ToArray()) + "); using Unity's default");
            }
            catch (Exception e) { Log.Error("COOP look: could not look for the game's font", e); }
            return null;
        }

        // ---------------------------------------------------------------- styles

        /// <summary>Screen scale: 1 at 1080 lines.</summary>
        internal static float Scale { get; private set; } = 1;
        static float _styledAt = -1;

        internal static GUIStyle Title, TabStyle, TabOn, Section, Label, Muted, MutedLine, Button, Small;

        /// <summary>Call at the top of every OnGUI that draws with this look: reads the game's palette and font, sizes the styles.</summary>
        internal static void Begin()
        {
            ReadPalette();
            if (!_fontLooked) { _fontLooked = true; _font = GameFont(); }
            float s = Mathf.Clamp(Screen.height / 1080f, 0.6f, 2f);
            if (Mathf.Approximately(s, _styledAt) && Title != null) return;
            _styledAt = Scale = s;
            GUIStyle Make(int size, Color colour, TextAnchor anchor, FontStyle style = FontStyle.Normal) =>
                new GUIStyle { font = _font, fontSize = Mathf.RoundToInt(size * s), alignment = anchor, fontStyle = style, richText = true, wordWrap = false, clipping = TextClipping.Clip, normal = { textColor = colour } };
            Title = Make(46, Text, TextAnchor.MiddleLeft);
            TabStyle = Make(24, Text, TextAnchor.MiddleCenter);
            TabOn = Make(24, Dark, TextAnchor.MiddleCenter);
            Section = Make(21, Text, TextAnchor.LowerLeft);
            Label = Make(21, Text, TextAnchor.MiddleLeft);
            Muted = Make(17, Grey, TextAnchor.MiddleLeft);
            Muted.wordWrap = true; // paragraphs only (notes, the NEXT banner); one-line text uses MutedLine and Fit()
            MutedLine = Make(17, Grey, TextAnchor.MiddleLeft);
            Small = Make(16, Grey, TextAnchor.MiddleRight);
            Button = Make(19, Dark, TextAnchor.MiddleCenter, FontStyle.Bold);
        }

        // ---------------------------------------------------------------- drawing

        static readonly Dictionary<Color, Texture2D> Fills = new Dictionary<Color, Texture2D>();
        static Texture2D Fill(Color c)
        {
            if (Fills.TryGetValue(c, out Texture2D t) && t != null) return t;
            t = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            t.SetPixel(0, 0, c);
            t.Apply();
            Fills[c] = t;
            return t;
        }

        internal static void Box(Rect r, Color c) => GUI.DrawTexture(r, Fill(c));

        internal static void Outline(Rect r, Color c, float w)
        {
            Box(new Rect(r.x, r.y, r.width, w), c);
            Box(new Rect(r.x, r.yMax - w, r.width, w), c);
            Box(new Rect(r.x, r.y, w, r.height), c);
            Box(new Rect(r.xMax - w, r.y, w, r.height), c);
        }

        /// <summary>The bracket corners the game's panels have.</summary>
        internal static void Corners(Rect r, float len, float w)
        {
            foreach (var p in new[] { new Vector2(r.x, r.y), new Vector2(r.xMax - len, r.y), new Vector2(r.x, r.yMax - w), new Vector2(r.xMax - len, r.yMax - w) })
                Box(new Rect(p.x, p.y, len, w), Frame);
            foreach (var p in new[] { new Vector2(r.x, r.y), new Vector2(r.xMax - w, r.y), new Vector2(r.x, r.yMax - len), new Vector2(r.xMax - w, r.yMax - len) })
                Box(new Rect(p.x, p.y, w, len), Frame);
        }

        /// <summary>A panel: the popup back fill, a thin frame and the bracket corners.</summary>
        internal static void PanelBox(Rect r)
        {
            Box(r, Panel);
            Outline(r, Line, 1);
            Corners(r, 14 * Scale, 2 * Scale);
        }

        /// <summary>
        /// One line of text in r. If it doesn't fit it is never cut or wrapped: it scrolls (CoopRules.Marquee): rests
        /// left-aligned, scrolls until the last letter shows, waits, blinks three times, pops back and starts over.
        /// </summary>
        internal static void Fit(Rect r, string text, GUIStyle style)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (style.wordWrap) style = new GUIStyle(style) { wordWrap = false };
            float need = style.CalcSize(new GUIContent(text)).x;
            if (need <= r.width) { GUI.Label(r, text, style); return; }
            var (offset, visible) = CoopRules.Marquee(need - r.width, CoopRules.MarqueeSpeed * Scale, Time.unscaledTime);
            if (!visible) return;
            var left = new GUIStyle(style) { alignment = LeftOf(style.alignment), clipping = TextClipping.Overflow };
            GUI.BeginGroup(r);
            try { GUI.Label(new Rect(-offset, 0, need + 2, r.height), text, left); }
            finally { GUI.EndGroup(); }
        }

        static TextAnchor LeftOf(TextAnchor a) =>
            a == TextAnchor.UpperCenter || a == TextAnchor.UpperRight ? TextAnchor.UpperLeft
            : a == TextAnchor.LowerCenter || a == TextAnchor.LowerRight ? TextAnchor.LowerLeft
            : a == TextAnchor.UpperLeft || a == TextAnchor.LowerLeft ? a : TextAnchor.MiddleLeft;

        /// <summary>The text area of a button: inset so scrolling text doesn't touch the edges.</summary>
        internal static Rect Inside(Rect r) => new Rect(r.x + 8 * Scale, r.y, r.width - 16 * Scale, r.height);

        /// <summary>The game's button: light with a frame (gold when primary, grey when disabled). True when clicked.</summary>
        internal static bool Btn(Rect r, string text, bool enabled, bool primary = false, GUIStyle style = null)
        {
            float s = Scale;
            Box(r, !enabled ? Off : primary ? Amber : r.Contains(Event.current.mousePosition) ? Color.white : Light);
            Outline(new Rect(r.x - 3 * s, r.y - 3 * s, r.width + 6 * s, r.height + 6 * s), enabled ? Frame : Line, Mathf.Max(1, s));
            Fit(Inside(r), text, style ?? Button);
            return enabled && GUI.Button(r, "", GUIStyle.none);
        }

        /// <summary>The game's checkbox at the right end of a row: a framed square, filled gold when on. True when the row is clicked.</summary>
        internal static bool Check(Rect row, bool on, bool enabled)
        {
            float s = Scale, size = 30 * s;
            var r = new Rect(row.xMax - size - 6 * s, row.y + (row.height - size) / 2, size, size);
            Outline(r, enabled ? Frame : Line, 2 * s);
            if (on) Box(new Rect(r.x + 6 * s, r.y + 6 * s, r.width - 12 * s, r.height - 12 * s), enabled ? Amber : Grey);
            return enabled && GUI.Button(new Rect(row.x, row.y, row.width, row.height), "", GUIStyle.none);
        }

        /// <summary>
        /// A player's colour badge at x, centred in the row (CoopRules.BadgeSide): a square the width of an M in
        /// <paramref name="text"/>, on whole pixels, with a 1 px white border. Returns the width it takes, gap included, so
        /// the caller starts its text after it.
        /// </summary>
        internal static float Badge(Rect row, float x, int colour, GUIStyle text)
        {
            float m = MWidth(text);
            int side = CoopRules.BadgeSide(m);
            float px = Mathf.Round(x), py = Mathf.Round(row.y + (row.height - side) / 2f);
            Box(new Rect(px, py, side, side), Color.white);
            float[] c = CoopRules.Rgb(colour);
            Box(new Rect(px + 1, py + 1, side - 2, side - 2), new Color(c[0], c[1], c[2], 1f));
            return side + CoopRules.BadgeGap(m);
        }

        /// <summary>The width in pixels of the letter M in a style's font and size.</summary>
        internal static float MWidth(GUIStyle style)
        {
            Font f = style.font != null ? style.font : GUI.skin.font;
            int size = style.fontSize > 0 ? style.fontSize : (f != null ? f.fontSize : 14);
            if (f != null)
            {
                f.RequestCharactersInTexture("M", size, style.fontStyle);
                if (f.GetCharacterInfo('M', out CharacterInfo ci, size, style.fontStyle) && ci.advance > 0) return ci.advance;
            }
            return Mathf.Max(6, style.CalcSize(new GUIContent("M")).x - style.padding.horizontal);
        }
    }
}

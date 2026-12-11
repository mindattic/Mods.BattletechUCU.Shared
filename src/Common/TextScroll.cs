using System;
namespace Mods.BattletechUCU.Shared
{
    /// <summary>
    /// Text that is wider than its space shrinks to fit, never scrolls or blinks (owner, 2026-12-11: "everything is
    /// scrolling and flashing and nothing fits in the little boxes"): its font is made smaller, down to MinShrink of its
    /// size, and only text still too wide after that ends in "…". Every mod's screens use this (GameLook.Fit, CoopLook.Fit,
    /// the COOP screen's labels). The old scroll timing (At) is kept for nothing but its tests.
    /// </summary>
    public static class TextScroll
    {
        /// <summary>The smallest a label is shrunk to, as a share of its size, before it is cut with "…".</summary>
        public const float MinShrink = 0.6f;

        /// <summary>How much to scale a label's font so `need` pixels fit in `room`: 1 when it fits, never below MinShrink.</summary>
        public static float FitScale(float need, float room)
        {
            if (need <= room || need <= 0) return 1f;
            if (room <= 0) return MinShrink;
            return Math.Max(MinShrink, room / need);
        }

        /// <summary>
        /// The text to show once shrunk: the whole text if it fits, else as many letters as fit (measured by `width`)
        /// followed by "…". Text with rich-text tags is never cut (a cut tag would show); it is left to the clip.
        /// </summary>
        public static string Cut(string text, float room, Func<string, float> width)
        {
            if (string.IsNullOrEmpty(text) || width(text) <= room || text.IndexOf('<') >= 0) return text;
            for (int n = text.Length - 1; n > 0; n--)
            {
                string s = text.Substring(0, n).TrimEnd() + "\u2026";
                if (width(s) <= room) return s;
            }
            return "\u2026";
        }

        /// <summary>Speed in pixels a second at 1080p (scale with the screen).</summary>
        public const float Speed = 70f;
        /// <summary>Seconds shown left-aligned before scrolling, and held at the end before blinking.</summary>
        public const float Rest = 1f, Hold = 1f;
        /// <summary>The end blinks this many times, each blink off then on for Blink seconds.</summary>
        public const int Blinks = 3;
        public const float Blink = 0.25f;

        /// <summary>Given how far the text overflows (pixels), the speed and the clock (seconds): how far to shift it left, and whether it is drawn (false while a blink is off).</summary>
        public static (float Offset, bool Visible) At(float overflow, float speed, double time)
        {
            if (overflow <= 0 || speed <= 0) return (0, true);
            double scroll = overflow / speed;
            double cycle = Rest + scroll + Hold + Blinks * 2 * Blink;
            double t = time % cycle;
            if (t < 0) t += cycle;
            if (t < Rest) return (0, true);
            t -= Rest;
            if (t < scroll) return ((float)(t * speed), true);
            t -= scroll;
            if (t < Hold) return (overflow, true);
            t -= Hold;
            return (overflow, (int)(t / Blink) % 2 == 1);
        }
    }
}

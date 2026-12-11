namespace Mods.BattletechUCU.Shared
{
    /// <summary>
    /// Text that is wider than its space never wraps and is never cut (owner's rule, 2026-12-10): it rests left-aligned,
    /// scrolls left until its last letter shows, waits a second, blinks three times, then pops back to left-aligned and
    /// starts over. Every mod's screens use this (GameLook.Fit, the COOP screens through CoopRules.Marquee).
    /// </summary>
    public static class TextScroll
    {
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

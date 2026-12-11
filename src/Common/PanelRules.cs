using System;

namespace Mods.BattletechUCU.Shared
{
    /// <summary>
    /// Where a FloatingPanel sits (the battle log, the co-op party list, any mod's floating panel). Pure: no Unity types,
    /// so it is unit-tested. A panel's place is its top-left as a fraction of the screen, where 0 is flush with the left or
    /// top edge and 1 flush with the right or bottom edge whatever the panel's size: a panel in a corner stays in that
    /// corner when it collapses, expands or the screen size changes.
    /// </summary>
    public static class PanelRules
    {
        /// <summary>Within this fraction of the screen from an edge, a dropped panel snaps flush against it.</summary>
        public const float SnapZone = 0.04f;

        /// <summary>The panel's left (or top) in pixels for a place fraction, kept fully on screen.</summary>
        public static float Place(float fraction, float screen, float size) =>
            Math.Max(0f, Math.Min(fraction * screen, Math.Max(0f, screen - size)));

        /// <summary>
        /// A panel dropped after a drag: its top-left (x, y) and size (w, h), all as fractions of the screen. Near an edge
        /// it snaps flush: 0 = left/top, 1 = right/bottom.
        /// </summary>
        public static (float x, float y) Snap(float x, float y, float w, float h, float zone = SnapZone)
        {
            x = x < zone ? 0f : x + w > 1f - zone ? 1f : Math.Max(0f, Math.Min(1f, x));
            y = y < zone ? 0f : y + h > 1f - zone ? 1f : Math.Max(0f, Math.Min(1f, y));
            return (x, y);
        }

        /// <summary>The corner button: the next corner clockwise (top-left, top-right, bottom-right, bottom-left). A panel
        /// not in a corner goes to the nearest one first.</summary>
        public static (float x, float y) NextCorner(float x, float y)
        {
            bool right = x >= 0.5f, bottom = y >= 0.5f;
            bool inCorner = (x <= 0f || x >= 1f) && (y <= 0f || y >= 1f);
            if (!inCorner) return (right ? 1f : 0f, bottom ? 1f : 0f);
            if (!right && !bottom) return (1f, 0f); // top-left -> top-right
            if (right && !bottom) return (1f, 1f);  // top-right -> bottom-right
            if (right) return (0f, 1f);             // bottom-right -> bottom-left
            return (0f, 0f);                        // bottom-left -> top-left
        }

        /// <summary>The glyph on the corner button: an arrow into the corner the panel goes to next.</summary>
        public static string CornerGlyph(float x, float y)
        {
            var (nx, ny) = NextCorner(x, y);
            return nx < 0.5f ? (ny < 0.5f ? "◤" : "◣") : (ny < 0.5f ? "◥" : "◢");
        }

        /// <summary>The collapsed tab's text: the panel's title and a plus (click to expand).</summary>
        public static string TabText(string title) => (title ?? "").ToUpperInvariant() + "  +";
    }
}

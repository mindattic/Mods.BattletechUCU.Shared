using System;

namespace Mods.BattletechUCU.Shared
{
    /// <summary>
    /// Where a FloatingPanel sits (the battle log, the co-op panel, any mod's floating panel). Pure: no Unity types,
    /// so it is unit-tested. A panel's place is its top-left as a fraction of the screen, where 0 is flush with the left or
    /// top edge and 1 flush with the right or bottom edge whatever the panel's size: a panel in a corner stays in that
    /// corner when it collapses, expands or the screen size changes.
    /// </summary>
    public static class PanelRules
    {
        /// <summary>The panel's left (or top) in pixels for a place fraction, kept fully on screen.</summary>
        public static float Place(float fraction, float screen, float size) =>
            Math.Max(0f, Math.Min(fraction * screen, Math.Max(0f, screen - size)));

        /// <summary>A panel dropped after a drag stays where it was dropped (owner, 2026-12-12: no corner docking): its
        /// top-left (x, y) as fractions of the screen, kept on the screen.</summary>
        public static (float x, float y) Drop(float x, float y) => (Math.Max(0f, Math.Min(1f, x)), Math.Max(0f, Math.Min(1f, y)));

        /// <summary>Which edges of a panel (x, y, w, h in px) a point is on, within band px inside them: a resizable
        /// panel resizes from any edge or corner (owner, 2026-12-12). Bit 1 left, 2 right, 4 top, 8 bottom; 0 for none.</summary>
        public static int EdgesAt(float x, float y, float w, float h, float px, float py, float band)
        {
            if (px < x || px > x + w || py < y || py > y + h) return 0;
            int edges = 0;
            if (px <= x + band) edges |= 1; else if (px >= x + w - band) edges |= 2;
            if (py <= y + band) edges |= 4; else if (py >= y + h - band) edges |= 8;
            return edges;
        }

        /// <summary>A panel resized by dragging its edges (EdgesAt bits) by (dx, dy) px from where the drag started: the
        /// edges not dragged stay put, and it is never smaller than minW by minH.</summary>
        public static (float x, float y, float w, float h) Resize(float x, float y, float w, float h, int edges, float dx, float dy, float minW, float minH)
        {
            float left = x, right = x + w, top = y, bottom = y + h;
            if ((edges & 1) != 0) left = Math.Min(left + dx, right - minW);
            if ((edges & 2) != 0) right = Math.Max(right + dx, left + minW);
            if ((edges & 4) != 0) top = Math.Min(top + dy, bottom - minH);
            if ((edges & 8) != 0) bottom = Math.Max(bottom + dy, top + minH);
            return (left, top, right - left, bottom - top);
        }

        /// <summary>The screen corner nearest a point given as fractions of the screen, as a place (0 = left/top, 1 =
        /// right/bottom): where a collapsed panel docks (owner, 2026-12-12: "always dock the skull to the nearest corner").</summary>
        public static (float x, float y) NearestCorner(float x, float y) => (x < 0.5f ? 0f : 1f, y < 0.5f ? 0f : 1f);

        /// <summary>The collapsed tab's text: the panel's title and a plus (click to expand).</summary>
        public static string TabText(string title) => (title ?? "").ToUpperInvariant() + "  +";
    }
}

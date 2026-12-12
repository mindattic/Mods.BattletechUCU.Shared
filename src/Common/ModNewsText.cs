using System;
using System.Collections.Generic;
using System.Linq;

namespace Mods.BattletechUCU.Shared
{
    /// <summary>
    /// The startup NEWS popup's text, without the game (unit-tested): every loaded BattletechUCU mod's announcement, one
    /// page each in a fixed order, turned with BACK and NEXT (owner, 2026-12-10: the game's popup has no scroll bar, so
    /// the mods don't share one page). Sections are (mod, title, text); mod is the short name, or the section's ("CampaignCoop"
    /// and "CareerCoop" are SeamlessCoop's Campaign and Career pages).
    /// </summary>
    public static class ModNewsText
    {
        /// <summary>The order sections appear in: the co-op modes first, then the battle log, then the Weapons mod; others after, by name.</summary>
        public static readonly string[] Order = { "CampaignCoop", "CareerCoop", "SkirmishCoop", "BattleLog", "Weapons", "BattleMechs" };

        public static List<string[]> Sorted(IEnumerable<string[]> sections) =>
            (sections ?? Enumerable.Empty<string[]>())
                .Where(s => s != null && s.Length == 3 && !string.IsNullOrEmpty(s[0]))
                .GroupBy(s => s[0], StringComparer.Ordinal).Select(g => g.Last()) // a mod's latest section wins
                .OrderBy(s => Array.IndexOf(Order, s[0]) < 0 ? Order.Length : Array.IndexOf(Order, s[0]))
                .ThenBy(s => s[0], StringComparer.Ordinal)
                .ToList();

        /// <summary>The popup's title: "BATTLETECH UCU NEWS".</summary>
        public const string Title = "BATTLETECH UCU NEWS";

        /// <summary>One mod's announcement, the page-th (0-based) of the sorted sections.</summary>
        public sealed class Page
        {
            public string Title, Body;
            public int Index, Count;
            public bool HasBack => Index > 0;
            public bool HasNext => Index < Count - 1;
        }

        /// <summary>
        /// Page <paramref name="index"/> (clamped): the popup title "BATTLETECH UCU NEWS", with "1/4" when there is more
        /// than one, and the mod's title in bold over its text. Null when no mod added anything.
        /// </summary>
        public static Page PageAt(IEnumerable<string[]> sections, int index)
        {
            var sorted = Sorted(sections);
            if (sorted.Count == 0) return null;
            int i = Math.Max(0, Math.Min(index, sorted.Count - 1));
            return new Page
            {
                Index = i,
                Count = sorted.Count,
                Title = sorted.Count > 1 ? Title + "  " + (i + 1) + "/" + sorted.Count : Title,
                Body = "<b>" + sorted[i][1] + "</b>\n" + sorted[i][2],
            };
        }

        /// <summary>What the player has seen: the mods and their titles (titles carry the versions). Text edits within a version don't re-show it.</summary>
        public static string Signature(IEnumerable<string[]> sections) =>
            string.Join(";", Sorted(sections).Select(s => s[0] + "=" + s[1]).ToArray());
    }
}

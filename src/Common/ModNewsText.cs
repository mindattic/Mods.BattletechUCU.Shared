using System;
using System.Collections.Generic;
using System.Linq;

namespace Mods.BattletechUCU.Shared
{
    /// <summary>
    /// The startup NEWS popup's text, without the game (unit-tested): every loaded BattletechUCU mod's own section, in a
    /// fixed order, merged into one page. Sections are (mod, title, text); mod is the short name ("CampaignCoop").
    /// </summary>
    public static class ModNewsText
    {
        /// <summary>The order sections appear in: the co-op modes first, then the battle log, then the Armory; others after, by name.</summary>
        public static readonly string[] Order = { "CampaignCoop", "CareerCoop", "SkirmishCoop", "BattleLog", "Armory" };

        public static List<string[]> Sorted(IEnumerable<string[]> sections) =>
            (sections ?? Enumerable.Empty<string[]>())
                .Where(s => s != null && s.Length == 3 && !string.IsNullOrEmpty(s[0]))
                .GroupBy(s => s[0], StringComparer.Ordinal).Select(g => g.Last()) // a mod's latest section wins
                .OrderBy(s => Array.IndexOf(Order, s[0]) < 0 ? Order.Length : Array.IndexOf(Order, s[0]))
                .ThenBy(s => s[0], StringComparer.Ordinal)
                .ToList();

        /// <summary>The popup's title: "BATTLETECHUCU NEWS".</summary>
        public const string Title = "BATTLETECHUCU NEWS";

        /// <summary>One page: each section's title in bold, its text under it, a blank line between sections.</summary>
        public static string Merge(IEnumerable<string[]> sections) =>
            string.Join("\n\n", Sorted(sections).Select(s => "<b>" + s[1] + "</b>\n" + s[2]).ToArray());

        /// <summary>What the player has seen: the mods and their titles (titles carry the versions). Text edits within a version don't re-show it.</summary>
        public static string Signature(IEnumerable<string[]> sections) =>
            string.Join(";", Sorted(sections).Select(s => s[0] + "=" + s[1]).ToArray());
    }
}

using System;
using System.Collections.Generic;
using System.Linq;

namespace Mods.BattletechUCU.Shared
{
    /// <summary>
    /// The owner's rule (2026-12-10): every shop that sells a weapon also sells its ammo. No buying a cool weapon you can't
    /// load. Pure: weapons and boxes by ammo category, so it is unit-tested; ShopAmmo applies it to the game's shops.
    /// </summary>
    public static class ShopAmmoRules
    {
        /// <summary>The plain game's box for a category, preferred over any mod's.</summary>
        public static string GenericBox(string category) => "Ammo_AmmunitionBox_Generic_" + category;

        /// <summary>
        /// The ammo boxes to add to a shop: one per ammo category that a weapon on sale fires and no box on sale holds.
        /// <paramref name="weaponCategories"/> are the categories of the weapons on sale (NotSet / empty for energy weapons),
        /// <paramref name="boxesOnSale"/> the categories of the boxes on sale, and <paramref name="boxesByCategory"/> every box
        /// the player can buy, by category. A category with no box at all is skipped (nothing to add).
        /// </summary>
        public static List<string> BoxesToAdd(IEnumerable<string> weaponCategories, IEnumerable<string> boxesOnSale, IDictionary<string, List<string>> boxesByCategory)
        {
            var have = new HashSet<string>(boxesOnSale.Where(c => !string.IsNullOrEmpty(c)), StringComparer.OrdinalIgnoreCase);
            var add = new List<string>();
            foreach (var cat in weaponCategories.Where(c => !string.IsNullOrEmpty(c) && c != "NotSet").Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(c => c, StringComparer.OrdinalIgnoreCase))
            {
                if (have.Contains(cat)) continue;
                if (!boxesByCategory.TryGetValue(cat, out var boxes) || boxes == null || boxes.Count == 0) continue;
                string pick = boxes.FirstOrDefault(b => string.Equals(b, GenericBox(cat), StringComparison.OrdinalIgnoreCase))
                              ?? boxes.OrderBy(b => b, StringComparer.Ordinal).First();
                add.Add(pick);
                have.Add(cat);
            }
            return add;
        }
    }
}

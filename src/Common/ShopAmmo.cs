using System;
using System.Collections.Generic;
using System.Linq;
using BattleTech;
using HarmonyLib;

namespace Mods.BattletechUCU.Shared
{
    /// <summary>
    /// Every shop that sells a weapon also sells its ammo (ShopAmmoRules). Every BattletechUCU mod calls Install from its
    /// Init; the first one patches Shop.OnItemsCollected (each shop collection as it lands) and the rest find it done, so
    /// any combination of mods gets it exactly once. Deterministic (no dice), so co-op players' shops agree.
    /// </summary>
    public static class ShopAmmo
    {
        const string PatchedKey = "BattletechUCU.ShopAmmo.Patched";
        static readonly object Gate = typeof(ShopAmmoRules);

        internal static void Install()
        {
            try
            {
                lock (typeof(object))
                {
                    if (AppDomain.CurrentDomain.GetData(PatchedKey) is bool done && done) return;
                    AppDomain.CurrentDomain.SetData(PatchedKey, true);
                }
                var target = AccessTools.Method(typeof(Shop), "OnItemsCollected");
                if (target == null) { Log.Info("shop ammo: Shop.OnItemsCollected not found; shops are left as the game makes them"); return; }
                var h = new Harmony("mindattic.Mods.BattletechUCU.ShopAmmo");
                h.Patch(target, postfix: new HarmonyMethod(typeof(ShopAmmo), nameof(Collected)));
                // A shop in a loaded save comes back as it was saved, not rebuilt: top it up once its collections are in.
                var loaded = AccessTools.Method(typeof(Shop), "OnItemCollectionRetrieved");
                if (loaded != null) h.Patch(loaded, postfix: new HarmonyMethod(typeof(ShopAmmo), nameof(Loaded)));
                else Log.Info("shop ammo: Shop.OnItemCollectionRetrieved not found; saved shops get ammo at their next restock");
                Log.Info("shop ammo: every shop that sells a weapon sells its ammo");
            }
            catch (Exception e) { Log.Error("shop ammo: patch failed; shops are left as the game makes them", e); }
        }

        static void Loaded(Shop __instance)
        {
            try
            {
                var pending = Traverse.Create(__instance).Field("pendingCollection").GetValue<List<string>>();
                if (pending == null || pending.Count == 0) Collected(__instance);
            }
            catch (Exception e) { Log.Error("shop ammo: could not check a loaded shop", e); }
        }

        static void Collected(Shop __instance)
        {
            try
            {
                var sim = Traverse.Create(__instance).Field("Sim").GetValue<SimGameState>();
                var inv = __instance.ActiveInventory;
                if (sim == null || inv == null) return;
                var dm = sim.DataManager;
                var weaponCats = new List<string>();
                var boxCats = new List<string>();
                foreach (var item in inv)
                {
                    if (item.Type == ShopItemType.Weapon && dm.WeaponDefs.TryGet(item.ID, out var w) && w?.AmmoCategoryValue != null && !w.AmmoCategoryValue.UsesInternalAmmo)
                        weaponCats.Add(w.AmmoCategoryValue.Name);
                    else if (item.Type == ShopItemType.AmmunitionBox && dm.AmmoBoxDefs.TryGet(item.ID, out var b) && b?.Ammo?.AmmoCategoryValue != null)
                        boxCats.Add(b.Ammo.AmmoCategoryValue.Name);
                }
                if (weaponCats.Count == 0) return;
                var add = ShopAmmoRules.BoxesToAdd(weaponCats, boxCats, BoxesByCategory(sim));
                foreach (var id in add)
                    sim.ItemCollectionResultGen.InsertShopDefItem(new ShopDefItem(id, ShopItemType.AmmunitionBox, 1f, 0, true, false, 0), inv);
                if (add.Count > 0) Log.Info("shop ammo: " + __instance.ThisShopType + " shop got " + string.Join(", ", add.ToArray()));
            }
            catch (Exception e) { Log.Error("shop ammo: could not add ammo to a shop", e); }
        }

        static Dictionary<string, List<string>> byCategory;
        static int byCategoryCount = -1;

        /// <summary>Every purchasable ammo box the player owns the content for, by category (rebuilt when more defs load).</summary>
        static Dictionary<string, List<string>> BoxesByCategory(SimGameState sim)
        {
            var store = sim.DataManager.AmmoBoxDefs;
            lock (Gate)
            {
                if (byCategory != null && byCategoryCount == store.Count) return byCategory;
                var map = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in store)
                {
                    var box = kv.Value;
                    if (box?.Ammo?.AmmoCategoryValue == null || box.Description == null || !box.Description.Purchasable) continue;
                    if (sim.DataManager.ResourceLocator.EntryByID(kv.Key, BattleTechResourceType.AmmunitionBoxDef, true) == null) continue;
                    string cat = box.Ammo.AmmoCategoryValue.Name;
                    if (!map.TryGetValue(cat, out var l)) map[cat] = l = new List<string>();
                    l.Add(kv.Key);
                }
                if (byCategory == null) Log.Info("shop ammo: " + map.Count + " ammo types can be stocked (" + string.Join(", ", map.Keys.OrderBy(k => k)) + ")");
                byCategory = map;
                byCategoryCount = store.Count;
                return map;
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using BattleTech.UI;
using HarmonyLib;
using UnityEngine;

namespace Mods.BattletechUCU.Shared
{
    /// <summary>
    /// One NEWS popup at startup for every loaded BattletechUCU mod (owner, 2026-12-10): each mod adds its section when
    /// ModTek loads it (Add); when the main menu first appears, by which time every mod has loaded, a game popup shows
    /// them one mod per page with BACK and NEXT (ModNewsText.PageAt), at every startup, so players always see which mods
    /// they're playing with; COOP > OPTIONS > ABOUT > NEWS shows it again (ShowNow).
    ///
    /// Every mod carries this file (Shared's Common), and any combination of them may be installed, so the sections and
    /// the "shown" flag live in the AppDomain, where every mod's copy finds them; the first copy to load patches the main
    /// menu, the others only add their sections. Only a window on this player's screen: nothing in the game changes.
    /// </summary>
    internal static class ModNews
    {
        const string SectionsKey = "BattletechUCU.News.Sections";
        const string PatchedKey = "BattletechUCU.News.Patched";
        const string ShownKey = "BattletechUCU.News.Shown";
        static readonly object Gate = typeof(object); // the same object in every mod's copy of this class

        /// <summary>Adds (or replaces) this mod's section, and makes sure the main menu will show the news.</summary>
        internal static void Add(string mod, string title, string text)
        {
            try
            {
                lock (Gate)
                {
                    var sections = AppDomain.CurrentDomain.GetData(SectionsKey) as List<string[]> ?? new List<string[]>();
                    sections.RemoveAll(s => s[0] == mod);
                    sections.Add(new[] { mod, title, text });
                    AppDomain.CurrentDomain.SetData(SectionsKey, sections);
                    if (AppDomain.CurrentDomain.GetData(PatchedKey) != null) return;
                    AppDomain.CurrentDomain.SetData(PatchedKey, mod);
                }
                var harmony = new Harmony("mindattic.Mods.BattletechUCU.News." + mod);
                harmony.Patch(AccessTools.Method(typeof(MainMenu), "OnAddedToHierarchy"),
                    postfix: new HarmonyMethod(typeof(ModNews), nameof(MainMenuShown)));
            }
            catch (Exception e) { Log.Error("news: could not add " + mod + "'s section", e); }
        }

        static List<string[]> Sections()
        {
            lock (Gate) return new List<string[]>(AppDomain.CurrentDomain.GetData(SectionsKey) as List<string[]> ?? new List<string[]>());
        }

        static void MainMenuShown()
        {
            try
            {
                lock (Gate)
                {
                    if (AppDomain.CurrentDomain.GetData(ShownKey) != null) return; // once per game start
                    AppDomain.CurrentDomain.SetData(ShownKey, true);
                }
                ShowPage(0);
            }
            catch (Exception e) { Log.Error("news: could not show the startup news", e); }
        }

        /// <summary>Shows the news now (the NEWS button), whatever was seen.</summary>
        internal static void ShowNow()
        {
            try { ShowPage(0); }
            catch (Exception e) { Log.Error("news: could not show the news", e); }
        }

        static readonly MethodInfo AddButton = AccessTools.Method(typeof(GenericPopupBuilder), "AddButton");

        /// <summary>One mod's page; BACK and NEXT close it and open the neighbour, the last page closes with OK.</summary>
        static void ShowPage(int index)
        {
            try
            {
                var sections = Sections();
                var page = ModNewsText.PageAt(sections, index);
                if (page == null) return;
                GenericPopupBuilder popup = GenericPopupBuilder.Create(page.Title, "<align=left>" + page.Body + "</align>");
                // AddButton(content, onPress, closeOnPress, hotkey): its last parameter is an InControl type, so by reflection.
                if (page.HasBack) AddButton?.Invoke(popup, new object[] { "BACK", (Action)(() => ShowPage(page.Index - 1)), true, null });
                AddButton?.Invoke(popup, page.HasNext
                    ? new object[] { "NEXT", (Action)(() => ShowPage(page.Index + 1)), true, null }
                    : new object[] { "OK", null, true, null });
                popup.CancelOnEscape().AddFader().Render();
                Log.Info("news: page " + (page.Index + 1) + "/" + page.Count + " (" + ModNewsText.Signature(sections) + ")");
            }
            catch (Exception e) { Log.Error("news: could not show page " + (index + 1), e); }
        }
    }
}

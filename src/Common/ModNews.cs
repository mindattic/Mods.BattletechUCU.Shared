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
    /// ModTek loads it (Add); when the main menu first appears, by which time every mod has loaded, one game popup shows
    /// them all (ModNewsText). It shows only when something is new or changed since the player last saw it (mods or
    /// versions, kept in Unity's PlayerPrefs); COOP > OPTIONS > ABOUT > NEWS shows it again (ShowNow).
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
        const string SeenPref = "Mods.BattletechUCU.News.Seen";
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
                var sections = Sections();
                string signature = ModNewsText.Signature(sections);
                if (sections.Count == 0) return;
                if (PlayerPrefs.GetString(SeenPref, "") == signature) { Log.Info("news: already seen (" + signature + ")"); return; }
                PlayerPrefs.SetString(SeenPref, signature);
                PlayerPrefs.Save();
                Show(sections);
            }
            catch (Exception e) { Log.Error("news: could not show the startup news", e); }
        }

        /// <summary>Shows the news now (the NEWS button), whatever was seen.</summary>
        internal static void ShowNow()
        {
            try { Show(Sections()); }
            catch (Exception e) { Log.Error("news: could not show the news", e); }
        }

        static readonly MethodInfo AddButton = AccessTools.Method(typeof(GenericPopupBuilder), "AddButton");

        static void Show(List<string[]> sections)
        {
            if (sections.Count == 0) return;
            GenericPopupBuilder popup = GenericPopupBuilder.Create(ModNewsText.Title, "<align=left>" + ModNewsText.Merge(sections) + "</align>");
            // AddButton(content, onPress, closeOnPress, hotkey): its last parameter is an InControl type, so by reflection.
            AddButton?.Invoke(popup, new object[] { "OK", null, true, null });
            popup.CancelOnEscape().AddFader().Render();
            Log.Info("news: shown, " + sections.Count + " sections (" + ModNewsText.Signature(sections) + ")");
        }
    }
}

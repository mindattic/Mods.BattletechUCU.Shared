using System;
using System.Reflection;
using HarmonyLib;
using Mods.BattletechUCU.Shared;

namespace Mods.BattletechUCU.Coop.Patches
{
    /// <summary>
    /// Main menu > SKIRMISH: the MULTIPLAYER button reads PVP\COOP (owner, 2026-12-10), since with Skirmish co-op on a
    /// skirmish is played with the party, against each other or together. The button still opens the game's own multiplayer lobby.
    /// Only the label changes; if the button can't be found the menu is left as the game made it.
    /// </summary>
    internal static class SkirmishMenuLabel
    {
        internal const string Label = "PVP\\COOP";
        static bool done;

        internal static void Install(Harmony h)
        {
            var target = AccessTools.Method(typeof(BattleTech.UI.MainMenu), "ShowSubMenu");
            if (target == null) { Log.Info("skirmish menu: MainMenu.ShowSubMenu not found; MULTIPLAYER keeps its name"); return; }
            h.Patch(target, postfix: new HarmonyMethod(typeof(SkirmishMenuLabel), nameof(Shown)));
        }

        static void Shown(BattleTech.UI.MainMenu __instance)
        {
            try
            {
                if (!CoopModes.SkirmishOn) return;
                var menu = Traverse.Create(__instance).Field("_skirmishMenu").GetValue<UnityEngine.GameObject>();
                if (menu == null || !menu.activeInHierarchy) return;
                Type text = AccessTools.TypeByName("BattleTech.UI.TMProWrapper.LocalizableText");
                MethodInfo set = text == null ? null : AccessTools.Method(text, "SetText", new[] { typeof(string), typeof(object[]) });
                if (set == null)
                {
                    if (!done) { done = true; Log.Info("skirmish menu: LocalizableText.SetText not found; MULTIPLAYER keeps its name"); }
                    return;
                }
                bool found = false;
                foreach (UnityEngine.Transform t in menu.GetComponentsInChildren<UnityEngine.Transform>(true))
                {
                    if (t.name.IndexOf("multiplayer", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    foreach (UnityEngine.Component label in t.GetComponentsInChildren(text, true))
                        if (label.name == "button_text") { set.Invoke(label, new object[] { Label, new object[0] }); found = true; }
                }
                if (found && !done) { done = true; Log.Info("skirmish menu: MULTIPLAYER is now " + Label); }
                if (!found && !done)
                {
                    done = true;
                    var names = new System.Collections.Generic.List<string>();
                    foreach (UnityEngine.Transform t in menu.GetComponentsInChildren<UnityEngine.Transform>(true)) if (t.name.StartsWith("button", StringComparison.OrdinalIgnoreCase)) names.Add(t.name);
                    Log.Info("skirmish menu: no MULTIPLAYER button found among " + string.Join(", ", names.ToArray()) + "; the label is unchanged");
                }
            }
            catch (Exception e) { Log.Error("skirmish menu: could not relabel MULTIPLAYER", e); }
        }
    }
}

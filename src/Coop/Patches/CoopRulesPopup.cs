using System;
using UnityEngine;

using Mods.BattletechUCU.Shared;

namespace Mods.BattletechUCU.Coop.Patches
{
    /// <summary>
    /// Each co-op mod explains its own rules in one popup (owner, 2026-12-10: no tutorial text on the COOP pages).
    /// CampaignCoop's popup the first time COOP is opened for Campaign or a Campaign save is hosted, CareerCoop's
    /// likewise for Career; OPTIONS > ABOUT > RULES shows every loaded co-op mod's popup again. "Seen" is kept per mod
    /// in Unity's PlayerPrefs. Only a window on this player's screen: nothing in the game changes.
    /// </summary>
    internal static class CoopRulesPopup
    {
        static string Key(bool career) => "Mods.BattletechUCU." + (career ? "CareerCoop" : "CampaignCoop") + ".RulesSeen";

        /// <summary>The mode's rules, once per install. Nothing when that mode's co-op mod isn't loaded.</summary>
        internal static void ShowOnce(bool career)
        {
            if (!CoopModes.On(career)) return;
            try
            {
                if (PlayerPrefs.GetInt(Key(career), 0) == 1) return;
                PlayerPrefs.SetInt(Key(career), 1);
                PlayerPrefs.Save();
            }
            catch (Exception e)
            {
                Log.Error("rules popup: could not read or keep whether it was seen", e);
                return;
            }
            Show(career);
        }

        internal static void Show(bool career)
        {
            var rules = CoopRules.ModRules(career, CoopCore.ModVersion);
            CoopHelp.Show(rules.title, rules.text);
        }

        /// <summary>OPTIONS > ABOUT > RULES: every loaded co-op mod's popup.</summary>
        internal static void ShowAll()
        {
            if (CoopModes.On(CoopMode.Campaign)) Show(false);
            if (CoopModes.On(CoopMode.Career)) Show(true);
        }
    }
}

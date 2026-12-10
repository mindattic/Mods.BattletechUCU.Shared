using System;
using BattleTech;
using HarmonyLib;
using UnityEngine;

using Mods.BattletechUCU.MechCommander.Shared;

namespace Mods.BattletechUCU.MechCommander.Coop.Patches
{
    /// <summary>
    /// Skip intros (owner, 2026-12-10: on by default, to get into the game faster): the boot logos and the opening video
    /// are skipped. UCU already has the switch, <c>BattleTech.SkipIntro.Enabled</c>, which SplashLauncher (logos) and
    /// IntroCinematicLauncher (video) check; it is normally turned on with the launch option --skip-intro. This turns it
    /// on unless the player turned it off under COOP > OPTIONS > GAME (kept in Unity PlayerPrefs, as the game keeps its
    /// own preferences) or launched with --no-skip-intro. If the mod loads after the logos have started, they finish
    /// early: SplashLauncher checks the switch every frame.
    /// </summary>
    internal static class SkipIntros
    {
        const string Pref = "Mods.BattletechUCU.MechCommander.SeamlessCoop.SkipIntros";

        /// <summary>The player's choice: the checkbox once used, else mod.json's SkipIntros.</summary>
        internal static bool On
        {
            get
            {
                try { if (PlayerPrefs.HasKey(Pref)) return PlayerPrefs.GetInt(Pref) != 0; }
                catch (Exception e) { Log.Error("skip intros: could not read the saved choice", e); }
                return CoopCore.Settings.SkipIntros;
            }
            set
            {
                try { PlayerPrefs.SetInt(Pref, value ? 1 : 0); PlayerPrefs.Save(); }
                catch (Exception e) { Log.Error("skip intros: could not save the choice", e); }
                Log.Info("skip intros " + (value ? "on" : "off") + " (from the next start)");
            }
        }

        static bool? _noSkipFlag;
        /// <summary>The player launched with --no-skip-intro: UCU's own off switch wins.</summary>
        internal static bool NoSkipFlag
        {
            get
            {
                if (_noSkipFlag == null)
                {
                    _noSkipFlag = false;
                    foreach (string a in Environment.GetCommandLineArgs())
                    {
                        string t = a.TrimStart('-');
                        if (string.Equals(t, "no-skip-intro", StringComparison.OrdinalIgnoreCase) ||
                            t.StartsWith("skip-intro=", StringComparison.OrdinalIgnoreCase) && CoopRules.IsOffWord(t.Substring("skip-intro=".Length)))
                            _noSkipFlag = true;
                    }
                }
                return _noSkipFlag.Value;
            }
        }
    }

    [HarmonyPatch(typeof(SkipIntro), nameof(SkipIntro.Enabled), MethodType.Getter)]
    internal static class SkipIntroEnabledPatch
    {
        static bool _logged;

        static void Postfix(ref bool __result)
        {
            try
            {
                if (__result || SkipIntros.NoSkipFlag || !SkipIntros.On) return;
                __result = true;
                if (!_logged) { _logged = true; Log.Info("skip intros: boot logos and opening video skipped (COOP > OPTIONS > GAME to turn off)"); }
            }
            catch (Exception e) { Log.Error("skip intros: left to UCU", e); }
        }
    }
}

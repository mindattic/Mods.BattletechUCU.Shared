using System;
using System.Collections.Generic;
using BattleTech;
using BattleTech.UI;
using UnityEngine;
using static Mods.BattletechUCU.MechCommander.Coop.Patches.CoopPages;

using Mods.BattletechUCU.MechCommander.Shared;

namespace Mods.BattletechUCU.MechCommander.Coop.Patches
{
    /// <summary>
    /// Developer aid, off for everyone else: only when the game is started with the environment variable
    /// SEAMLESSCOOP_DEVSHOTS=1, it opens COOP at the main menu and steps through every tab and sub-tab every few seconds,
    /// logging each step ("DEVSHOT n TAB/SUB"), so the screen can be photographed from outside the game; then it closes
    /// COOP and quits the game. Changes nothing else.
    /// </summary>
    internal static class DevShots
    {
        static readonly bool On = Environment.GetEnvironmentVariable("SEAMLESSCOOP_DEVSHOTS") == "1";
        const float Step = 5f;
        static float _next = -1;
        static int _n;
        static List<(Tab tab, int sub)> _steps;

        internal static void Tick(GameInstance game)
        {
            if (!On || _steps != null && _n > _steps.Count) return;
            try
            {
                if (game.Simulation != null || game.Combat != null) return;
                MainMenu menu = UnityEngine.Object.FindObjectOfType<MainMenu>();
                if (menu == null || Unity.LoadingCurtainUp()) { _next = -1; return; }
                if (_next < 0) { _next = Time.unscaledTime + 8f; Log.Info("DEVSHOT main menu up; starting in 8 s"); return; }
                if (Time.unscaledTime < _next) return;
                _next = Time.unscaledTime + Step;
                if (_steps == null)
                {
                    _steps = new List<(Tab, int)>();
                    foreach (Tab t in Enum.GetValues(typeof(Tab)))
                        if (Shown(t))
                            for (int i = 0; i < Build(t, false).Count; i++) _steps.Add((t, i));
                }
                if (_n == _steps.Count)
                {
                    _n++;
                    Log.Info("DEVSHOT done");
                    Application.Quit();
                    return;
                }
                var (tab, sub) = _steps[_n];
                bool screen = CoopScreen.ShowForDev(tab, sub, menu);
                if (!screen) CoopWindow.OpenIntro(false, menu);
                Log.Info("DEVSHOT " + _n + " " + TabName(tab) + "/" + sub + (screen ? "" : " (COOP screen unavailable: IMGUI window)"));
                _n++;
            }
            catch (Exception e)
            {
                _n = int.MaxValue - 1;
                Log.Error("DEVSHOT failed", e);
            }
        }
    }
}

using System;
using BattleTech;
using HarmonyLib;

using Mods.BattletechUCU.MechCommander.Shared;

namespace Mods.BattletechUCU.MechCommander.Coop.Patches
{
    /// <summary>
    /// Installs UCU's co-op battle-load fixes at the main menu, before any save is loaded.
    ///
    /// With UCU's "mod combat saves" off (no Mods\.port\bta-combat-saves.on), UCU's bootstrap installs those fixes
    /// (Harmony patches) at the first co-op battle of the session: the moment NetworkGameInstance.IsCoopCombat turns on.
    /// Loading a battle save as co-op (BattleSavesAreCoop) turns it on inside GameInstance.CreateCombatFromSave, and one of
    /// those fixes patches CreateCombatFromSave itself while it runs: Harmony hangs and the game stays on a black screen.
    /// So the mod runs UCU's own install step (arm, then disarm) once at the main menu. When the co-op battle starts,
    /// UCU's arm then only switches the fixes on. They check the co-op flag themselves, so single player is unaffected.
    /// </summary>
    [HarmonyPatch(typeof(GameInstance), nameof(GameInstance.Update))]
    internal static class EarlyCoopLoadersPatch
    {
        // UCU's keys (BattleTechPort.CombatSavesRuntimeGate, BattleTechPortBootstrap.dll).
        internal const string CoopKey = "BattleTech.UCU.CoopCombat.v1";
        internal const string ArmKey = "BattleTech.UCU.CoopSaveAdapters.Arm.v1";
        internal const string DisarmKey = "BattleTech.UCU.CoopSaveAdapters.Disarm.v1";

        static bool _done;

        static void Postfix(GameInstance __instance)
        {
            if (_done || __instance.Combat != null) return; // only between battles, never mid-load
            _done = true;
            if (!CoopCore.Settings.BattleSavesAreCoop && !CoopCore.Settings.HostedBattlesAreCoop) return;
            try
            {
                AppDomain domain = AppDomain.CurrentDomain;
                Action arm, disarm;
                lock (domain)
                {
                    if (domain.GetData(CoopKey) as string == "on") return; // already in co-op: UCU has installed them
                    arm = domain.GetData(ArmKey) as Action;
                    disarm = domain.GetData(DisarmKey) as Action;
                }
                if (arm == null)
                {
                    Log.Info("UCU's co-op battle-load fixes were installed at start (UCU's combat saves are on)");
                    return;
                }
                arm();
                disarm?.Invoke();
                Log.Info("UCU's co-op battle-load fixes installed now, so loading a battle save as co-op can't hang");
            }
            catch (Exception e)
            {
                Log.Error("could not install UCU's co-op battle-load fixes early; loading a battle save as co-op may hang", e);
            }
        }
    }
}

using BattleTech;
using HarmonyLib;

using Mods.BattletechUCU.Shared;

namespace Mods.BattletechUCU.Coop.Patches
{
    /// <summary>
    /// Saving always works in co-op (GuestCanSave). UCU refuses every save on a networked game that isn't exactly the
    /// campaign host (GameInstance.CanSave: "campaign client; the host owns campaign state", or "multiplayer session"
    /// while joining, after a dropped connection, or when the host's session isn't UCU's "campaign host" right now).
    /// With GuestCanSave the Save button works for everyone with a Campaign or Career game loaded: on the ship
    /// (Argo/Leopard) and in battle, into this PC's own save folder, with the game's own rules for when saving is allowed
    /// (CoopRules.MaySaveLocally). The guest's game holds a full copy of the host's campaign (UCU's snapshots) and runs
    /// the same battle, so the save loads later on that PC like any save: single player, or co-op with them as host. It
    /// never changes the host's saves. Multiplayer skirmish (no campaign) stays unsaveable.
    /// </summary>
    [HarmonyPatch(typeof(GameInstance), nameof(GameInstance.CanSave))]
    internal static class GuestSavePatch
    {
        static void Postfix(GameInstance __instance, BattleTech.Save.SaveGameStructure.SaveReason reason, bool logDetails, ref bool __result)
        {
            if (__result) return;
            try
            {
                bool saving = __instance.SaveManager == null || __instance.SaveManager.GameInstanceSaves.Saving;
                if (!CoopRules.MaySaveLocally(CoopCore.Settings.GuestCanSave, __instance.IsMultiplayer, __instance.Simulation != null, saving)) return;
                __result = __instance.Combat != null ? __instance.Combat.CanSave(logDetails) : __instance.Simulation.CanSave(reason, logDetails);
            }
            catch (System.Exception e)
            {
                Log.Error("co-op save check failed; UCU's answer stands", e);
            }
        }
    }
}

using BattleTech;
using HarmonyLib;

using Mods.BattletechUCU.MechCommander.Shared;

namespace Mods.BattletechUCU.MechCommander.Coop.Patches
{
    /// <summary>
    /// UCU refuses every save on a guest ("campaign client; the host owns campaign state"). With "GuestCanSave"
    /// the guest's Save button works like the host's: on the ship (Argo/Leopard) and in battle, into the guest's own
    /// local save folder, with the game's normal save and the game's own rules for when saving is allowed. The guest's
    /// game holds a full copy of the host's campaign (UCU's snapshots) and runs the same battle, so the save loads later
    /// on the guest's PC like any save: single player, or co-op with the guest as host (any battle save splits the
    /// lance when a friend joins). It never changes the host's saves.
    /// </summary>
    [HarmonyPatch(typeof(GameInstance), nameof(GameInstance.CanSave))]
    internal static class GuestSavePatch
    {
        static void Postfix(GameInstance __instance, BattleTech.Save.SaveGameStructure.SaveReason reason, bool logDetails, ref bool __result)
        {
            if (__result || !CoopCore.Settings.GuestCanSave) return;
            try
            {
                var net = __instance.NetworkGameInstance;
                if (net == null || !__instance.IsMultiplayer || !net.IsCampaignClient) return;
                if (__instance.SaveManager == null || __instance.SaveManager.GameInstanceSaves.Saving) return;
                if (__instance.Combat != null) __result = __instance.Combat.CanSave(logDetails);
                else if (__instance.Simulation != null) __result = __instance.Simulation.CanSave(reason, logDetails);
            }
            catch (System.Exception e)
            {
                Log.Error("guest save check failed; saving stays off for the guest", e);
            }
        }
    }
}

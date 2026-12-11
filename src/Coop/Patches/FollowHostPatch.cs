using System;
using System.Reflection;
using BattleTech;
using BattleTech.Network;
using BattleTech.Network.Client;
using BattleTech.Save;
using HarmonyLib;

using Mods.BattletechUCU.Shared;

namespace Mods.BattletechUCU.Coop.Patches
{
    /// <summary>
    /// The team follows the host everywhere. UCU's guest applies each campaign snapshot on top of the campaign it has
    /// loaded (CampaignSessionClient.FinishSet → StartApply). When the host has loaded a different save (another
    /// campaign, or Campaign to Career, from the main menu or the ship, on the ship or mid-battle), that would mix two
    /// campaigns; instead the guest loads the host's save fresh, through UCU's own full reload (StartResyncReload,
    /// the path a resync takes). Same campaign: UCU's own apply, unchanged.
    /// </summary>
    [HarmonyPatch(typeof(CampaignSessionClient), "FinishSet")]
    internal static class FollowHostToOtherCampaignPatch
    {
        static readonly MethodInfo Reload = AccessTools.Method(typeof(CampaignSessionClient), "StartResyncReload");
        static readonly AccessTools.FieldRef<CampaignSessionClient, NetworkGameInstance> NetworkRef =
            AccessTools.FieldRefAccess<CampaignSessionClient, NetworkGameInstance>("network");

        static bool Prefix(CampaignSessionClient __instance, GameInstanceSave save, int setVersion)
        {
            try
            {
                if (!CoopCore.Settings.FollowHostAcrossSaves || save == null || !save.HasSimData || Reload == null) return true;
                SimGameState sim = NetworkRef(__instance)?.GameInstance?.Simulation;
                if (sim == null) return true; // first load: UCU loads it fresh anyway
                if (!CoopRules.IsOtherCampaign(sim.InstanceGUID, sim.IsCareerMode(), save.InstanceGUID, save.IsCareer)) return true;
                Log.Info("the host loaded another " + (save.IsCareer ? "Career" : "Campaign") + " save: loading it fresh (was " +
                         (sim.IsCareerMode() ? "Career " : "Campaign ") + sim.InstanceGUID + ", now " + save.InstanceGUID + ")");
                Reload.Invoke(__instance, new object[] { save, setVersion });
                return false;
            }
            catch (Exception e)
            {
                Log.Error("could not reload the host's other campaign; UCU applies it as usual", e);
                return true;
            }
        }
    }

    /// <summary>
    /// The host's Esc > LOAD keeps the party. UCU's options menu asks "END THE SESSION?" and closes the co-op session
    /// before opening the load screen, so every friend was dropped and had to be invited again. Loading never needs that:
    /// the session survives a load (LoadTransitioning never closes it; a battle save reuses the open session in
    /// TryResumeFromSave), AutoHost.KeepTeamOnLoad sends the friends the new campaign and FollowHostToOtherCampaignPatch
    /// loads it on their side. So the load screen opens straight away, as with nobody connected (CoopRules.HostLoadKeepsParty).
    /// QUIT and MAIN MENU still end the session as UCU asks.
    /// </summary>
    [HarmonyPatch(typeof(BattleTech.UI.SimGameOptionsMenu), nameof(BattleTech.UI.SimGameOptionsMenu.ReceiveButtonPress))]
    internal static class HostLoadKeepsPartyPatch
    {
        static readonly MethodInfo LoadButtonPress = AccessTools.Method(typeof(BattleTech.UI.SimGameOptionsMenu), "LoadButtonPress");

        static bool Prefix(BattleTech.UI.SimGameOptionsMenu __instance, string button)
        {
            try
            {
                if (LoadButtonPress == null || !CoopRules.HostLoadKeepsParty(button, BattleTech.Network.Server.CampaignSessionHost.Active != null,
                        CampaignPermissions.IsClient, CoopModes.OnForCurrentGame(), CoopCore.Settings.FollowHostAcrossSaves)) return true;
                Log.Info("load: the party stays connected and follows the save you load");
                LoadButtonPress.Invoke(__instance, null);
                return false;
            }
            catch (Exception e)
            {
                Log.Error("could not keep the party through the load; UCU asks to end the session", e);
                return true;
            }
        }
    }
}

using System;
using System.Reflection;
using BattleTech;
using BattleTech.Network;
using BattleTech.Network.Client;
using BattleTech.Save;
using HarmonyLib;

using Mods.BattletechUCU.MechCommander.Shared;

namespace Mods.BattletechUCU.MechCommander.Coop.Patches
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
}

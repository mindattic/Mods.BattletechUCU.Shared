using System;
using BattleTech;
using BattleTech.Network.Client;
using HarmonyLib;

using Mods.BattletechUCU.Shared;

namespace Mods.BattletechUCU.Coop.Patches
{
    /// <summary>
    /// A skirmish is a co-op battle only with SkirmishCoop installed (pause-and-hide: without a mode's co-op mod, that
    /// mode plays as in the game).
    ///
    /// The skirmish screen launches with Contract.Accept, which publishes ReportContractAcceptedMessage, the message UCU's
    /// NetworkGameInstance.OnReportContractAccepted turns into a co-op battle while the host's campaign session is up
    /// (BeginCoopContract: unit map, MatchLaunchReady and StartGame to every guest). The party's session stays up at the
    /// main menu, so without this gate a skirmish started with friends connected would pull them into it. Without
    /// SkirmishCoop (ModFlags.SkirmishCoop) the handler is skipped for skirmish contracts and the host plays it alone;
    /// campaign and career contracts are untouched.
    /// </summary>
    [HarmonyPatch(typeof(NetworkGameInstance), "OnReportContractAccepted")]
    internal static class SkirmishGatePatch
    {
        static bool Prefix(MessageCenterMessage message)
        {
            try
            {
                var contract = (message as ReportContractAcceptedMessage)?.acceptedContract;
                if (contract == null || !contract.ContractTypeValue.IsSkirmish) return true;
                if (ModFlags.On(ModFlags.SkirmishCoop))
                {
                    Log.Info("skirmish accepted while hosting: co-op battle (SkirmishCoop)");
                    return true;
                }
                Log.Info("skirmish accepted: played alone (SkirmishCoop isn't installed)");
                return false;
            }
            catch (Exception e)
            {
                Log.Error("skirmish gate failed; UCU decides", e);
                return true;
            }
        }
    }
}

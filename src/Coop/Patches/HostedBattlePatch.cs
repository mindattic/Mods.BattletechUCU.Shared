using System;
using BattleTech;
using BattleTech.Network.Server;
using HarmonyLib;

using Mods.BattletechUCU.Shared;

namespace Mods.BattletechUCU.Coop.Patches
{
    /// <summary>
    /// A battle the host launches with nobody connected can still be joined (HostedBattlesAreCoop).
    ///
    /// UCU starts a co-op battle only when a guest is connected at launch (BattleTechServerInstance.HasCoopUnitMapSource
    /// = HasJoinedClients); otherwise the battle is single player and anyone who tries to join is refused ("The host is
    /// on a contract") until it ends. With the mod hosting every loaded campaign (AutoHost), that would block the
    /// common case: start a mission, then invite a friend.
    ///
    /// So while hosting, the battle starts as a co-op battle even alone: UCU's BeginCoopContract needs only the host's
    /// session, gives every slot to the host (ResolveSlotOwners), and writes its co-op record once the lance is bound
    /// (PumpCoopRecord). The Player 2 seat (AnyBattleSavePatch) is opened for it, exactly as for a loaded battle save:
    /// whoever joins is sent the battle and takes Mechs 3-4 between two Mech turns.
    /// Not while Impersonate Player is on: the solo test runs on a single-player battle.
    /// </summary>
    [HarmonyPatch(typeof(BattleTechServerInstance), nameof(BattleTechServerInstance.HasCoopUnitMapSource))]
    internal static class HostedBattleIsCoopPatch
    {
        static void Postfix(ref bool __result)
        {
            if (__result || !CoopModes.OnForCurrentGame()) return; // co-op paused here: this mode's co-op mod isn't installed (CoopModes)
            try
            {
                CampaignSessionHost host = CampaignSessionHost.Active;
                if (!CoopRules.HostedBattleIsCoop(CoopCore.Settings.HostedBattlesAreCoop, host != null,
                        host == null ? 0 : FixedLanceSplitPatch.ClientCount(host), CoopCore.Settings.ImpersonatePlayer)) return;
                __result = true;
                Log.Info("contract launched while hosting with nobody connected: it starts as a co-op battle, so a friend can join mid-battle");
            }
            catch (Exception e)
            {
                Log.Error("hosted-battle check failed; this battle is single player as in UCU", e);
            }
        }
    }

    /// <summary>Opens the Player 2 seat for a co-op battle that starts with nobody connected.</summary>
    [HarmonyPatch(typeof(BattleTechServerInstance), nameof(BattleTechServerInstance.BeginCoopContract))]
    internal static class HostedBattleSeatPatch
    {
        static void Postfix(Contract contract)
        {
            try
            {
                CampaignSessionHost host = CampaignSessionHost.Active;
                Player2Seat.Player2 = null;
                Player2Seat.ContractGuid = null;
                if (host == null || contract == null || FixedLanceSplitPatch.ClientCount(host) > 0) return; // a guest at launch: UCU's normal co-op battle
                Player2Seat.ContractGuid = contract.GUID;
                Log.Info("Player 2 seat open for this battle: whoever joins takes Mechs 3-4 between two Mech turns");
            }
            catch (Exception e)
            {
                Player2Seat.ContractGuid = null;
                Log.Error("could not open the Player 2 seat; a friend can join after this battle", e);
            }
        }
    }
}

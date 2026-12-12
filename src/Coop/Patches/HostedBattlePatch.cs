using System;
using BattleTech;
using BattleTech.Network;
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
    /// (PumpCoopRecord). The battle's join seat (AnyBattleSavePatch) is opened for it, exactly as for a loaded battle
    /// save: whoever joins is sent the battle and takes the Mechs planned for their seat between two Mech turns.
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

    /// <summary>
    /// Opens the battle's join seat for every hosted co-op battle, with or without friends connected at launch. UCU's
    /// contract roster is the host and whoever was connected at launch (RecordContractRoster), and its join gate refuses
    /// anyone else until the contract ends ("The host is on a contract"). With the seat open, a friend invited after
    /// launch (the second or third one too) gets in, up to four players, and takes their seat's Mechs.
    /// </summary>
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
                if (host == null || contract == null) return;
                Player2Seat.ContractGuid = contract.GUID;
                int here = FixedLanceSplitPatch.ClientCount(host);
                Log.Info("battle open to join: " + here + " friend(s) at launch; anyone joining later takes their seat's Mechs between two Mech turns (up to " + LanceSplit.MaxPlayers + " players)");
            }
            catch (Exception e)
            {
                Player2Seat.ContractGuid = null;
                Log.Error("could not open the battle to joining players; friends not here at launch can join after this battle", e);
            }
        }
    }

    /// <summary>
    /// Drop in, drop out at any time (owner, 2026-12-11): every Campaign and Career contract starts through
    /// SimGameState.StartContract, whose Contract.Accept tells UCU to make the battle co-op if a session is hosted. A
    /// contract can start without the ship ever showing (CONTINUE on the game's pre-mission save), so the ship's auto-host
    /// never ran: host here first (CoopRules.ShouldHostBeforeContract), so the battle is co-op and anyone can join it.
    /// </summary>
    [HarmonyPatch(typeof(SimGameState), nameof(SimGameState.StartContract))]
    internal static class HostBeforeContractPatch
    {
        static void Prefix(SimGameState __instance)
        {
            try
            {
                if (__instance == null || !CoopRules.ShouldHostBeforeContract(CoopCore.Settings.AutoHost, CoopModes.On(__instance.IsCareerMode()),
                        CampaignPermissions.IsClient, CampaignSessionHost.Active != null)) return;
                AutoHost.TryHost("contract starting", noWait: true);
            }
            catch (Exception e)
            {
                Log.Error("could not host before the contract; this battle is single player as in UCU", e);
            }
        }
    }
}

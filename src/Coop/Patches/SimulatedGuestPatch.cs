using System;
using System.Collections.Generic;
using System.Linq;
using BattleTech.Network.Server;
using BattleTech.UI;
using HarmonyLib;

using Mods.BattletechUCU.MechCommander.Shared;

namespace Mods.BattletechUCU.MechCommander.Coop.Patches
{
    /// <summary>
    /// Solo test mode (mod.json "ImpersonatePlayer": true). While you host with nobody connected, pretend Players 2, 3
    /// and 4 (ImpersonatedPlayers, 1-3 of them) are treated as connected for the lance screen and the COOP window: like
    /// real new players they start as spectators, and each can be given Mechs in COOP > MECHS; the OWNER buttons show
    /// "OWNER: Player 3 (impersonated)". Nothing else sees them. UCU's launch check, snapshots and combat look at the real
    /// connection list, so the battle itself runs single player and the host plays all four Mechs. The moment a real
    /// friend connects, the fake player is ignored.
    /// </summary>
    internal static class SimulatedGuest
    {
        internal const string PlayerId = "SIMULATED-PLAYER-2";
        internal const string Handle = "Player 2 (impersonated)";
        const string Prefix = "SIMULATED-PLAYER-";

        internal static bool Active(int realClients) => CoopCore.Settings.ImpersonatePlayer && realClients == 0;

        /// <summary>How many pretend players there are (Players 2..Count+1): ImpersonatedPlayers, 1-3.</summary>
        internal static int Count => Math.Max(1, Math.Min(LanceSplit.MaxPlayers - 1, CoopCore.Settings.ImpersonatedPlayers));

        /// <summary>The pretend player in seat n (2-4).</summary>
        internal static string IdOf(int player) => Prefix + player;
        internal static string HandleOf(int player) => "Player " + player + " (impersonated)";

        /// <summary>Every pretend player's id, Player 2 first.</summary>
        internal static List<string> Ids => Enumerable.Range(2, Count).Select(IdOf).ToList();

        internal static bool IsSimulated(string id) => id != null && id.StartsWith(Prefix, StringComparison.Ordinal);

        /// <summary>The seat number (2-4) of a pretend player's id, 0 if it isn't one.</summary>
        internal static int PlayerOf(string id) =>
            IsSimulated(id) && int.TryParse(id.Substring(Prefix.Length), out int n) && n >= 2 && n <= Count + 1 ? n : 0;
    }

    [HarmonyPatch(typeof(CampaignSessionHost), "IsConnected")]
    internal static class SimulatedGuestIsConnectedPatch
    {
        static void Postfix(CampaignSessionHost __instance, string playerId, ref bool __result)
        {
            if (!__result && SimulatedGuest.PlayerOf(playerId) != 0 && SimulatedGuest.Active(FixedLanceSplitPatch.ClientCount(__instance)))
                __result = true;
        }
    }

    [HarmonyPatch(typeof(CampaignSessionHost), "HandleOf")]
    internal static class SimulatedGuestHandlePatch
    {
        static void Postfix(string playerId, ref string __result)
        {
            int n = SimulatedGuest.PlayerOf(playerId);
            if (n != 0) __result = SimulatedGuest.HandleOf(n);
        }
    }

    /// <summary>UCU shows the OWNER buttons only when a real guest is connected; show them for the fake one too.</summary>
    [HarmonyPatch(typeof(CampaignLanceSetup), "Refresh")]
    internal static class SimulatedGuestButtonsPatch
    {
        static readonly System.Reflection.MethodInfo SetButtonsVisible = AccessTools.Method(typeof(CampaignLanceSetup), "SetButtonsVisible");

        static void Postfix(CampaignLanceSetup __instance)
        {
            CampaignSessionHost host = CampaignSessionHost.Active;
            if (host == null || !host.MissionSetupOpen || !SimulatedGuest.Active(FixedLanceSplitPatch.ClientCount(host))) return;
            SetButtonsVisible?.Invoke(__instance, new object[] { true });
        }
    }
}

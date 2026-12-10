using System;
using System.Collections.Generic;
using BattleTech.Network;
using BattleTech.Network.Server;
using BattleTech.Network.Server.Sessions;
using HarmonyLib;

using Mods.BattletechUCU.MechCommander.Shared;

namespace Mods.BattletechUCU.MechCommander.Coop.Patches
{
    /// <summary>
    /// Player 2 gets every ship screen (GuestFullAccess). UCU starts a guest with no permissions: on the Argo/Leopard they
    /// can look at the Mech Bay, Store, Barracks, Engineering, Star Map and contracts but change nothing until the host
    /// ticks boxes in the MULTIPLAYER panel. When a guest connects, the host now grants them everything UCU can grant a
    /// guest (CoopRules.GuestShipGrant), through UCU's own SetPermissions (sent to the guest and kept in UCU's
    /// per-campaign file). What UCU keeps host-only on the ship (spending level, alliances, heraldry) goes to the host as
    /// the mod's own requests (GuestShipRequestPatch). Loading a save and the after-action screens stay the host's.
    /// </summary>
    [HarmonyPatch(typeof(CampaignSessionHost), nameof(CampaignSessionHost.OnClientConnected))]
    internal static class GuestAccessPatch
    {
        static readonly AccessTools.FieldRef<CampaignSessionHost, Dictionary<string, CampaignPermission>> PermissionsRef =
            AccessTools.FieldRefAccess<CampaignSessionHost, Dictionary<string, CampaignPermission>>("permissions");

        static void Postfix(NetworkSession session)
        {
            if (!CoopCore.Settings.GuestFullAccess) return;
            try
            {
                CampaignSessionHost host = CampaignSessionHost.Active;
                string id = session?.PlayerID;
                if (host == null || string.IsNullOrEmpty(id) || id == MechClaimStore.HostId(host)) return;
                if (host.IsBanned(id)) return;
                Dictionary<string, CampaignPermission> permissions = PermissionsRef(host);
                if (permissions == null || !permissions.TryGetValue(id, out CampaignPermission current)) return; // UCU didn't take them
                if (!CoopRules.NeedsGuestGrant((int)current)) return;
                host.SetPermissions(id, (CampaignPermission)CoopRules.GuestShipGrant);
                Log.Info("Player 2 (" + id + ") may use every ship screen: " + (CampaignPermission)CoopRules.GuestShipGrant + " (was " + current + ")");
            }
            catch (Exception e)
            {
                Log.Error("could not give Player 2 the ship screens; the host can tick them in MULTIPLAYER", e);
            }
        }
    }
}

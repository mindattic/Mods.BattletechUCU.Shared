using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BattleTech.Network;
using BattleTech.Network.Server;
using BattleTech.Network.Server.Sessions;
using HarmonyLib;

using Mods.BattletechUCU.Shared;

namespace Mods.BattletechUCU.Coop.Patches
{
    /// <summary>
    /// A player's Steam id (SteamID64) for the PARTY panel (owner, 2026-12-11). UCU knows players by its own profile id,
    /// not by Steam id, so: this player's own from Steamworks (SteamUser.GetSteamID, by reflection: the build has no
    /// Steamworks reference); a friend connected to this host from UCU's Steam socket, whose private link for their
    /// connection is named "steam:&lt;SteamID64&gt;"; on a guest's game the host's is the Steam host they joined. Null when
    /// unknown (joined by IP address, or another guest seen from a guest's game). Found ids are kept for the game's lifetime.
    /// </summary>
    internal static class SteamIds
    {
        static readonly Dictionary<string, string> Known = new Dictionary<string, string>();
        static readonly Type SteamSocket = AccessTools.TypeByName("BattleTech.Network.SteamSocketEndpoint");
        static readonly FieldInfo Links = SteamSocket == null ? null : AccessTools.Field(SteamSocket, "_links");
        static bool _broken;

        internal static string Of(string playerId)
        {
            if (string.IsNullOrEmpty(playerId) || _broken) return null;
            if (Known.TryGetValue(playerId, out string known)) return known;
            try
            {
                string found = playerId == CoopMenu.LocalId ? Mine() : FromHostSocket(playerId) ?? FromJoinedHost(playerId);
                if (found != null) Known[playerId] = found;
                return found;
            }
            catch (Exception e)
            {
                _broken = true; // never spam: the panel just shows "unknown"
                Log.Error("Steam ids: could not read them; the PARTY panel shows them as unknown", e);
                return null;
            }
        }

        static string Mine()
        {
            Type user = Type.GetType("Steamworks.SteamUser, com.rlabrecque.steamworks.net");
            object id = user?.GetMethod("GetSteamID", Type.EmptyTypes)?.Invoke(null, null);
            object raw = id?.GetType().GetField("m_SteamID")?.GetValue(id);
            return raw is ulong n && n != 0 ? n.ToString() : null;
        }

        static string FromHostSocket(string playerId)
        {
            CampaignSessionHost host = CampaignSessionHost.Active;
            if (host == null || Links == null) return null;
            foreach (NetworkSession s in FixedLanceSplitPatch.Clients(host))
            {
                if (s?.PlayerID != playerId || s.Socket == null || !SteamSocket.IsInstanceOfType(s.Socket)) continue;
                if (!(Links.GetValue(s.Socket) is IDictionary links)) return null;
                foreach (object link in links.Values)
                {
                    object connection = AccessTools.Field(link.GetType(), "Connection")?.GetValue(link);
                    if (!ReferenceEquals(connection, s.Connection)) continue;
                    string name = AccessTools.Field(link.GetType(), "RemoteName")?.GetValue(link) as string;
                    return name != null && name.StartsWith("steam:", StringComparison.Ordinal) ? name.Substring("steam:".Length) : null;
                }
            }
            return null;
        }

        static string FromJoinedHost(string playerId) =>
            CampaignPermissions.IsClient && playerId == CoopMenu.KnownHostId && GuestWait.LastHost != 0 ? GuestWait.LastHost.ToString() : null;
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using BattleTech.Network;
using BattleTech.Network.Client;
using BattleTech.Network.Server;
using BattleTech.Network.Server.Sessions;

using Mods.BattletechUCU.Shared;

namespace Mods.BattletechUCU.Coop.Patches
{
    /// <summary>
    /// Players 1-4. Player 1 is the host; Players 2-4 sit in the seats CoopRules.SeatBook gives them the first time
    /// they connect, and keep them for as long as this game runs (through loads, missions and the main menu), so the
    /// lance plan, colours and Mechs follow the same person. The host's book goes to every guest ("ccoop|seats|").
    /// Impersonate Player: the pretend players are Players 2-4 by their ids (SimulatedGuest).
    /// </summary>
    internal static class Seats
    {
        internal static readonly CoopRules.SeatBook Book = new CoopRules.SeatBook();
        static string _lastSent;

        /// <summary>Host: seat whoever is connected now (or the pretend players when alone); tells the guests when it changed.</summary>
        internal static string[] Current(CampaignSessionHost host)
        {
            List<string> ids = host == null ? new List<string>() : FixedLanceSplitPatch.Clients(host).Select(c => c?.PlayerID).Where(id => !string.IsNullOrEmpty(id) && id != CoopMenu.LocalId).ToList();
            string[] seats = CoopRules.SplitSeats(Book, ids, CoopCore.Settings.ImpersonatePlayer, SimulatedGuest.Ids);
            if (host != null && ids.Count > 0) Broadcast(host);
            return seats;
        }

        /// <summary>Host: send the seat book to every guest if it changed since last time (or to everyone when forced).</summary>
        internal static void Broadcast(CampaignSessionHost host, bool force = false)
        {
            try
            {
                string payload = CoopRules.EncodeSeats(Book.All());
                if (!force && payload == _lastSent) return;
                _lastSent = payload;
                foreach (NetworkSession s in FixedLanceSplitPatch.Clients(host)) CoopSync.Send(s, payload);
                SkirmishTeams.Broadcast(); // a guest who just joined gets the Skirmish teams too
                CoopMenu.PlayersChanged();
                Log.Info("players: " + Describe());
            }
            catch (Exception e) { Log.Error("could not send the seats", e); }
        }

        /// <summary>Host: the player ids connected now (the host not included).</summary>
        internal static List<string> ConnectedIds()
        {
            CampaignSessionHost host = CampaignSessionHost.Active;
            return host == null ? new List<string>()
                : FixedLanceSplitPatch.Clients(host).Select(c => c?.PlayerID).Where(id => !string.IsNullOrEmpty(id) && id != CoopMenu.LocalId).Distinct().ToList();
        }

        /// <summary>
        /// Host, COOP > PLAYERS: put a friend in seat 2-4 (swapping with whoever is connected there). They take that
        /// seat's colour and Mechs at once: the lance screen re-applies the plan every push, and in battle BattleSeats
        /// hands the Mechs over between Mech turns. Everyone is sent the new seats.
        /// </summary>
        internal static bool Move(string id, int seat)
        {
            try
            {
                CampaignSessionHost host = CampaignSessionHost.Active;
                if (host == null || CampaignPermissions.IsClient || SimulatedGuest.IsSimulated(id)) return false;
                if (!Book.Move(id, seat, ConnectedIds())) return false;
                Log.Info("seats: " + CoopMenu.NameOf(id) + " moved to Player " + seat + " (" + Describe() + ")");
                Broadcast(host, force: true);
                return true;
            }
            catch (Exception e) { Log.Error("could not move a player to another seat", e); return false; }
        }

        /// <summary>A player's number, 1-4 (1 = the host), or 0 if they have no seat (a 5th player, or unknown).</summary>
        internal static int NumberOf(string id)
        {
            if (string.IsNullOrEmpty(id)) return 0;
            int pretend = SimulatedGuest.PlayerOf(id);
            if (pretend != 0) return pretend;
            bool hosting = CampaignSessionHost.Active != null;
            if (hosting ? id == CoopMenu.LocalId : id == CoopMenu.KnownHostId) return 1;
            return Book.SeatOf(id);
        }

        /// <summary>The player id in seat n (1-4), or null.</summary>
        internal static string IdOf(int number)
        {
            if (number == 1) return CampaignSessionHost.Active != null || !CampaignPermissions.IsClient ? CoopMenu.LocalId : CoopMenu.KnownHostId;
            return Book.All().Where(kv => kv.Value == number).Select(kv => kv.Key).FirstOrDefault();
        }

        static string Describe() =>
            string.Join(", ", Book.All().OrderBy(kv => kv.Value).Select(kv => "Player " + kv.Value + " = " + kv.Key).ToArray());
    }
}

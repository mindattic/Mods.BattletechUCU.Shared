using System;
using BattleTech.Network;
using BattleTech.Network.Server;
using BattleTech.Network.Server.Sessions;

using Mods.BattletechUCU.Shared;

namespace Mods.BattletechUCU.Coop.Patches
{
    /// <summary>
    /// Skirmish teams (SkirmishCoop, owner 2026-12-10): the host puts each seat on Team 1 or Team 2 in COOP > PLAYERS >
    /// TEAMS; everyone is sent the plan ("ccoop|teams|"). Kept for the game's lifetime, like the seats. The plan is the
    /// lobby half of SkirmishCoop's design (docs\design.md, step 1); a skirmish still launches as co-op against the AI
    /// until the battle half (teams in combat) is built, and the page says so.
    /// </summary>
    internal static class SkirmishTeams
    {
        internal static int[] Plan = CoopRules.NewTeamPlan();

        internal static int TeamOf(int seat) => CoopRules.TeamOf(Plan, seat);

        /// <summary>Host: put a seat on a team and tell everyone.</summary>
        internal static void Set(int seat, int team)
        {
            try
            {
                if (CampaignPermissions.IsClient || seat < 1 || seat > LanceSplit.MaxPlayers || team < 1 || team > CoopRules.SkirmishTeams) return;
                Plan[seat] = team;
                Log.Info("skirmish teams: Player " + seat + " on Team " + team);
                Broadcast();
                CoopMenu.PlayersChanged();
            }
            catch (Exception e) { Log.Error("skirmish teams: could not change a team", e); }
        }

        /// <summary>Host: send the plan to every guest.</summary>
        internal static void Broadcast()
        {
            CampaignSessionHost host = CampaignSessionHost.Active;
            if (host == null) return;
            string payload = CoopRules.EncodeTeams(Plan);
            foreach (NetworkSession s in FixedLanceSplitPatch.Clients(host)) CoopSync.Send(s, payload);
        }

        /// <summary>Guest: the host's plan arrived.</summary>
        internal static bool Receive(string payload)
        {
            int[] plan = CoopRules.DecodeTeams(payload);
            if (plan == null) return false;
            Plan = plan;
            CoopMenu.PlayersChanged();
            Log.Info("skirmish teams from the host: " + CoopRules.EncodeTeams(plan));
            return true;
        }
    }
}

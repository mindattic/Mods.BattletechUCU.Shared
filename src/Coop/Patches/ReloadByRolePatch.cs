using System;
using System.Collections.Generic;
using BattleTech.Network.Server;
using HarmonyLib;

using Mods.BattletechUCU.MechCommander.Shared;

namespace Mods.BattletechUCU.MechCommander.Coop.Patches
{
    /// <summary>
    /// Loading a co-op battle save: UCU reopens the session and gives each launch slot back to the player id it had
    /// (CampaignCoopRecord.owners). To make "Mechs 3-4 are the guest's" hold whatever happened before the save
    /// (for example the host reassigned a slot by hand), the owners are rewritten by the lance plan just before UCU
    /// applies them: each Mech goes to the player in its planned seat (Players 2-4, Seats) if they're on the record's
    /// roster, else to the host. Players this game hasn't seated yet (a save from another session) keep UCU's owners.
    /// </summary>
    [HarmonyPatch(typeof(CampaignSessionHost), "ApplyReload")]
    internal static class ReloadByRolePatch
    {
        static void Prefix(CampaignCoopRecord record, string hostId)
        {
            if (!CoopCore.Settings.FixedLanceSplit || record == null || record.LaunchOwners == null || record.Roster == null) return;
            try
            {
                string before = string.Join(",", record.LaunchOwners.ToArray());
                if (!CoopRules.RewriteOwnersBySeat(record.LaunchOwners, record.Roster, hostId, Seats.Book.SeatOf)) return;
                Log.Info("co-op battle save loaded: owners " + before + " -> " + string.Join(",", record.LaunchOwners.ToArray()) + " (" + CoopRules.PlanText() + ")");
            }
            catch (Exception e)
            {
                Log.Error("could not apply the lance split to the loaded battle; UCU's saved owners are used", e);
            }
        }
    }
}

using System;
using System.Linq;
using BattleTech;
using BattleTech.Network;

using Mods.BattletechUCU.Shared;

namespace Mods.BattletechUCU.Coop.Patches
{
    /// <summary>
    /// The seats' Mechs belong to the save. Whatever the plan is when the host saves (after whoever sat in a seat changed
    /// things) is what that save holds, and loading it brings it back for whoever takes those seats next, on any day.
    ///
    /// It is kept as one company tag in the game's own save (CoopRules.PlanTag): SimGameState.CompanyTags is a set of
    /// text labels the save already carries (story flags and so on), so the file format is unchanged and a solo or vanilla
    /// game loads it as usual and ignores the tag. The host writes the tag whenever the plan changes, so every save has
    /// the current plan; the default plan (every Mech the host's) writes no tag. Guests take the plan from the host's message.
    /// </summary>
    internal static class PlanInSave
    {
        static SimGameState _loadedFor;

        /// <summary>Host: the plan changed; put it in the company's tags so the next save holds it.</summary>
        internal static void Store()
        {
            try
            {
                SimGameState sim = UnityGameInstance.BattleTechGame?.Simulation;
                if (sim?.CompanyTags == null || CampaignPermissions.IsClient) return;
                foreach (string old in sim.CompanyTags.Where(CoopRules.IsPlanTag).ToList())
                    sim.CompanyTags.Remove(old);
                string tag = CoopRules.PlanTag(LanceSplit.Plan);
                if (tag != null) sim.CompanyTags.Add(tag);
                // The seats' Mechs and MechWarriors (SeatGear): one tag each, so the next occupant of a seat inherits them.
                // Sold or scrapped Mechs and dismissed or lost MechWarriors are forgotten first.
                var mechs = new System.Collections.Generic.HashSet<string>(sim.ActiveMechs.Values.Where(m => m != null).Select(m => m.GUID));
                var pilots = new System.Collections.Generic.HashSet<string>(sim.PilotRoster.Concat(new[] { sim.Commander })
                    .Where(p => p?.pilotDef?.Description?.Id != null).Select(p => p.pilotDef.Description.Id));
                if (LanceSplit.Gear.Prune(mechs.Contains, pilots.Contains)) CoopSync.SendGear();
                foreach (string old in sim.CompanyTags.Where(SeatGear.IsTag).ToList())
                    sim.CompanyTags.Remove(old);
                foreach (string gear in LanceSplit.Gear.Tags()) sim.CompanyTags.Add(gear);
            }
            catch (Exception e) { Log.Error("could not put the Mech plan in the save; it lasts until the game closes", e); }
        }

        internal static string SeatGearText() =>
            string.Join(", ", Enumerable.Range(1, LanceSplit.MaxPlayers).Select(n =>
                "P" + n + " " + LanceSplit.Gear.Count(n, false) + " Mechs/" + LanceSplit.Gear.Count(n, true) + " MechWarriors").ToArray());

        /// <summary>Host, each frame: a save was loaded (Campaign or Career, ship or battle): take its plan, tell the guests.</summary>
        internal static void Tick(GameInstance game)
        {
            try
            {
                SimGameState sim = game?.Simulation;
                if (sim == null || ReferenceEquals(sim, _loadedFor) || sim.CompanyTags == null || Unity.LoadingCurtainUp()) return;
                if (CampaignPermissions.IsClient) { _loadedFor = sim; return; }
                _loadedFor = sim;
                var plan = CoopRules.ReadPlanTag(sim.CompanyTags);
                if (plan != null) LanceSplit.SetPlan(plan);
                else LanceSplit.UseDefaults(CoopCore.Settings.NewPlayersSpectate);
                LanceSplit.Gear.ReadTags(sim.CompanyTags);
                CoopMenu.PlayersChanged();
                CoopSync.SendPlan();
                CoopSync.SendGear();
                Log.Info("save loaded: Mech plan " + (plan != null ? "from the save: " : "default: ") + CoopRules.PlanText()
                         + " | seats hold " + SeatGearText());
            }
            catch (Exception e) { _loadedFor = game?.Simulation; Log.Error("could not read the Mech plan from the save; the current plan stays", e); }
        }
    }
}

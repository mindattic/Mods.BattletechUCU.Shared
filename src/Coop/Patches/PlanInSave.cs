using System;
using System.Linq;
using BattleTech;
using BattleTech.Network;

using Mods.BattletechUCU.MechCommander.Shared;

namespace Mods.BattletechUCU.MechCommander.Coop.Patches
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
                foreach (string old in sim.CompanyTags.Where(t => t != null && t.StartsWith(CoopRules.PlanTagPrefix, StringComparison.Ordinal)).ToList())
                    sim.CompanyTags.Remove(old);
                string tag = CoopRules.PlanTag(LanceSplit.Plan);
                if (tag != null) sim.CompanyTags.Add(tag);
            }
            catch (Exception e) { Log.Error("could not put the Mech plan in the save; it lasts until the game closes", e); }
        }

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
                CoopMenu.PlayersChanged();
                CoopSync.SendPlan();
                Log.Info("save loaded: Mech plan " + (plan != null ? "from the save: " : "default: ") + CoopRules.PlanText());
            }
            catch (Exception e) { _loadedFor = game?.Simulation; Log.Error("could not read the Mech plan from the save; the current plan stays", e); }
        }
    }
}

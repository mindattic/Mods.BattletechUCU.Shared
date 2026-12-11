using System;
using System.Collections.Generic;
using System.Linq;
using BattleTech;
using BattleTech.Network;

using Mods.BattletechUCU.Shared;

namespace Mods.BattletechUCU.Coop.Patches
{
    /// <summary>
    /// Saves stay the game's own, written exactly as the game writes them (owner, 2026-12-11: "nothing needs to be saved
    /// in game to risk corruption; worst case the players need to be reassigned at the start of every mission"; "all save
    /// games stay as valid save games written exactly the same way"). A save is a regular save in any mode; when the party
    /// loads in, the host assigns the seats. The lance plan and the seats' Mechs and MechWarriors live in memory for as
    /// long as the game runs (through loads and missions) and are never put in a save, nor read from one.
    ///
    /// Earlier versions kept them as company tags ("BattletechUCU_plan_", "BattletechUCU_gear_", "SeamlessCoop_plan_");
    /// such tags in an old save are left as they are and ignored. The class keeps its old name.
    /// </summary>
    internal static class PlanInSave
    {
        static SimGameState _loadedFor;

        /// <summary>Host: the plan or the seats' gear changed. Forgets sold Mechs and dismissed MechWarriors; writes nothing.</summary>
        internal static void Store()
        {
            try
            {
                SimGameState sim = UnityGameInstance.BattleTechGame?.Simulation;
                if (sim == null || CampaignPermissions.IsClient) return;
                Prune(sim);
            }
            catch (Exception e) { Log.Error("could not tidy the seats' Mechs; they last until the game closes", e); }
        }

        static void Prune(SimGameState sim)
        {
            var mechs = new HashSet<string>(sim.ActiveMechs.Values.Where(m => m != null).Select(m => m.GUID));
            var pilots = new HashSet<string>(sim.PilotRoster.Concat(new[] { sim.Commander })
                .Where(p => p?.pilotDef?.Description?.Id != null).Select(p => p.pilotDef.Description.Id));
            if (LanceSplit.Gear.Prune(mechs.Contains, pilots.Contains)) CoopSync.SendGear();
        }

        internal static string SeatGearText() =>
            string.Join(", ", Enumerable.Range(1, LanceSplit.MaxPlayers).Select(n =>
                "P" + n + " " + LanceSplit.Gear.Count(n, false) + " Mechs/" + LanceSplit.Gear.Count(n, true) + " MechWarriors").ToArray());

        /// <summary>
        /// Host, each frame: a save was loaded (any mode, ship or battle). The seats and the plan carry on from memory,
        /// gear that isn't in this save is forgotten, and the guests are told.
        /// </summary>
        internal static void Tick(GameInstance game)
        {
            try
            {
                SimGameState sim = game?.Simulation;
                if (sim == null || ReferenceEquals(sim, _loadedFor) || Unity.LoadingCurtainUp()) return;
                _loadedFor = sim;
                if (CampaignPermissions.IsClient) return;
                Prune(sim);
                CoopMenu.PlayersChanged();
                CoopSync.SendPlan();
                CoopSync.SendGear();
                Log.Info("save loaded: Mech plan " + CoopRules.PlanText() + " | seats hold " + SeatGearText() + " (kept in memory, never in the save)");
            }
            catch (Exception e) { _loadedFor = game?.Simulation; Log.Error("could not carry the Mech plan over to the loaded save; the current plan stays", e); }
        }
    }
}

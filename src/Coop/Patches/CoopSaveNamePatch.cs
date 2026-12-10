using BattleTech;
using BattleTech.Network.Server;
using BattleTech.Save.SaveGameStructure;
using HarmonyLib;

using Mods.BattletechUCU.MechCommander.Shared;

namespace Mods.BattletechUCU.MechCommander.Coop.Patches
{
    /// <summary>
    /// Every Campaign or Career save is named "Campaign Coop: ..." or "Career Coop: ..." (PrefixCoopSaves): this mod is
    /// how both modes are played, so the prefix is always there, whatever name the save was given, and exactly once
    /// (CoopRules.CoopSaveName trims repeats and the old "COOP: "). Still the game's normal save system and format: BattleTech writes each save to a
    /// new file (SaveGameStructure.GetSaveFileID), and the name is only the save's display name (SaveNameOverride).
    /// Covers manual saves and autosaves, on the Argo/Leopard and in battle, on the host and (with GuestCanSave) the guest.
    /// </summary>
    [HarmonyPatch(typeof(SaveGameStructure), nameof(SaveGameStructure.Save))]
    internal static class CoopSaveNamePatch
    {
        static void Prefix(GameInstance gameInstance, SaveReason saveReason, ref string saveNameOverride)
        {
            if (!CoopCore.Settings.PrefixCoopSaves) return;
            SimGameState sim = gameInstance?.Simulation;
            if (sim == null) return; // skirmish: not a co-op save
            try
            {
                string name = CoopRules.CoopSaveName(string.IsNullOrEmpty(saveNameOverride) ? DefaultName(gameInstance, saveReason) : saveNameOverride, sim.IsCareerMode());
                saveNameOverride = name;
                Log.Info("save named \"" + name + "\" (" + saveReason + ")");
            }
            catch (System.Exception e)
            {
                Log.Error("could not name the save; saving with the game's own name", e);
            }
        }

        /// <summary>The same names the load screen shows (SlotModel._GetDisplayText), worked out before the save exists.</summary>
        static string DefaultName(GameInstance game, SaveReason reason)
        {
            CombatGameState combat = game?.Combat;
            SimGameState sim = game?.Simulation;
            string battle = combat != null ? combat.GetMissionName() : null;
            string system = sim?.CurSystem?.Name ?? "";
            switch (reason)
            {
                case SaveReason.MANUAL:
                    return SlotModel.GetManualSaveName(combat, sim);
                case SaveReason.SIM_GAME_QUARTERLY_REPORT:
                    return "Checkpoint: Financial Report";
                case SaveReason.SIM_GAME_CONTRACT_ACCEPTED:
                case SaveReason.SIM_GAME_BREADCRUMB_COMPLETE:
                    return string.IsNullOrEmpty(battle) ? "Auto: Pre-Mission" : "Auto: Pre-Mission, " + battle;
                case SaveReason.SIM_GAME_EVENT_RESOLVED:
                    return "Auto: Event Resolved";
                case SaveReason.SIM_GAME_FIRST_SAVE:
                    return "Checkpoint: Career Start";
                case SaveReason.SIM_GAME_ARRIVED_AT_PLANET:
                    return "Auto: Arrival, " + system;
                case SaveReason.SIM_GAME_COMPLETED_CONTRACT:
                    return string.IsNullOrEmpty(battle) ? "Auto: Post-Mission" : "Auto: Post-Mission, " + battle;
                case SaveReason.COMBAT_SIM_STORY_MISSION_RESTART:
                    return "Auto: " + battle;
                default:
                    return "Autosave";
            }
        }
    }
}

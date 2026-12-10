using System;
using System.Linq;
using BattleTech;
using System.Reflection;
using BattleTech.UI;
using HarmonyLib;

using Mods.BattletechUCU.MechCommander.Shared;

namespace Mods.BattletechUCU.MechCommander.Coop.Patches
{
    /// <summary>
    /// Escape hatch: in battle, COOP > CHEATS > WIN MISSION wins the mission. It does what
    /// the game's own debug "complete all contract objectives" does (CombatDebugHUD.DEBUG_CompleteAllContractObjectives):
    /// every contract objective succeeds, then the normal mission-complete follows: results, pay, salvage, story.
    ///
    /// Co-op: only the host. The host's game decides the campaign and UCU brings the guest back to the ship with the
    /// host's results; a guest ending only their own game would break the lockstep (CoopRules.CanWinMission).
    /// </summary>
    internal static class WinMission
    {
        // BattleTech.Framework.ContractObjectiveGameLogic.SucceedObjective(), looked up by name (a Unity type).
        static readonly MethodInfo Succeed = AccessTools.Method(AccessTools.TypeByName("BattleTech.Framework.ContractObjectiveGameLogic"), "SucceedObjective");

        /// <summary>Whether this player may win the mission here (CoopRules.CanWinMission).</summary>
        internal static bool Allowed(CombatGameState combat)
        {
            var net = combat?.NetworkGameInstance;
            bool coop = net != null && net.IsCoopCombat;
            return CoopRules.CanWinMission(coop, BattleTech.Network.Server.CampaignSessionHost.Active != null);
        }

        /// <summary>Set when the mod wins the mission: the contract then pays the most it can (MaxRewardsPatch).</summary>
        internal static volatile bool WonByMod;

        /// <summary>
        /// Wins the battle: every contract objective succeeds, then the game's own mission-complete. False if there's no battle to win.
        /// </summary>
        /// <summary>
        /// Every enemy still fighting is taken out the way that leaves the most salvage (WinTakesAllSalvage): a Mech's pilot
        /// is taken out, so the Mech counts as fully salvageable, and a vehicle is destroyed. Turrets and buildings aren't
        /// touched. Host only (the mission is ending; the guests follow the host's results).
        /// </summary>
        static int TakeOutEnemies(CombatGameState combat)
        {
            int taken = 0;
            foreach (AbstractActor a in combat.AllEnemies.ToList())
            {
                try
                {
                    if (a == null || a.IsDead || a.IsFlaggedForDeath) continue;
                    if (a.UnitType == UnitType.Mech)
                    {
                        a.GetPilot()?.KillPilot(combat.Constants, "", -1, DamageType.Unknown, null, null);
                        a.FlagForDeath("Win Mission", DeathMethod.PilotKilled, DamageType.Unknown, 1, -1, "", true);
                    }
                    else if (a.UnitType == UnitType.Vehicle)
                        a.FlagForDeath("Win Mission", DeathMethod.VehicleLocationDestroyed, DamageType.Unknown, 1, -1, "", true);
                    else continue;
                    a.HandleDeath("");
                    taken++;
                }
                catch (Exception e)
                {
                    Log.Error("could not take out " + a?.DisplayName + " for salvage; it is left as it is", e);
                }
            }
            return taken;
        }

        internal static bool Win(CombatGameState combat, string how)
        {
            try
            {
                if (combat?.TurnDirector == null || combat.TurnDirector.IsMissionOver) return false;
                if (!Allowed(combat))
                {
                    Log.Info("win mission refused: in a co-op battle only the host can win it");
                    CoopHelp.Show("WIN MISSION", "In a co-op battle only the host can win the mission. Ask them to use Esc > COOP > CHEATS > WIN MISSION; your game follows theirs.");
                    return false;
                }
                int enemies = CoopCore.Settings.WinTakesAllSalvage ? TakeOutEnemies(combat) : 0;
                int done = 0;
                foreach (ITaggedItem item in combat.ItemRegistry.GetObjectsOfType(TaggedObjectType.ContractObjective))
                {
                    if (item == null || Succeed == null || !Succeed.DeclaringType.IsInstanceOfType(item)) continue;
                    Succeed.Invoke(item, null);
                    done++;
                }
                WonByMod = true;
                combat.MessageCenter.PublishMessage(new MissionSucceededMessage());
                Log.Info("mission won (" + how + "): " + enemies + " enemy unit(s) taken out for salvage, " + done + " contract objective(s) completed");
                return true;
            }
            catch (Exception e)
            {
                Log.Error("win mission failed; the battle carries on", e);
                return false;
            }
        }
    }

    /// <summary>
    /// WIN MISSION pays the most the contract can (WinMissionMaxRewards): just before the game works out the results, the
    /// negotiated shares are set to the top of each slider, all at once: 100% of the C-Bills, 100% of the salvage share and
    /// 100% of the reputation, plus every bonus objective (WIN MISSION completes them all). Only for a mission the mod won;
    /// in co-op only the host can win, and the friend's game takes the host's results.
    /// </summary>
    [HarmonyPatch(typeof(Contract), "CompleteContract")]
    internal static class MaxRewardsPatch
    {
        static void Prefix(Contract __instance, MissionResult result)
        {
            if (!WinMission.WonByMod) return;
            WinMission.WonByMod = false;
            if (!CoopCore.Settings.WinMissionMaxRewards || result != MissionResult.Victory || __instance == null || !__instance.SimGameContract) return;
            if (BattleTech.Network.CampaignPermissions.IsClient) return;
            try
            {
                foreach (string share in new[] { "PercentageContractValue", "PercentageContractSalvage", "PercentageContractReputation" })
                    AccessTools.PropertySetter(typeof(Contract), share).Invoke(__instance, new object[] { CoopRules.MaxShare });
                Log.Info("win mission: maximum rewards: full C-Bills, salvage and reputation shares (base value " + __instance.InitialContractValue + ")");
            }
            catch (Exception e) { Log.Error("win mission: could not raise the rewards; the negotiated ones stand", e); }
        }
    }
}

using System;
using BattleTech;
using BattleTech.Network.Server;

using Mods.BattletechUCU.MechCommander.Shared;

namespace Mods.BattletechUCU.MechCommander.Coop.Patches
{
    /// <summary>
    /// CHEATS > REPAIR ALL on the ship: every Mech in the bay gets full structure, full armour and working components,
    /// at once and free. It is the game's own "repair all Mechs" event result (SimGameState.Mech_InstantRepairAll, plus
    /// the armour that it leaves out). Ship only, never in battle. The host does it on the campaign; a guest's click goes to
    /// the host as a ship request ("repairall"), and UCU then sends the guest the repaired ship. Work orders already queued
    /// in the Mech Bay are left as they are (cancel them there for a refund). Not a Mech edit: it claims nothing.
    /// </summary>
    internal static class RepairAll
    {
        static readonly ChassisLocations[] Locations =
        {
            ChassisLocations.Head, ChassisLocations.CenterTorso, ChassisLocations.LeftTorso, ChassisLocations.RightTorso,
            ChassisLocations.LeftArm, ChassisLocations.RightArm, ChassisLocations.LeftLeg, ChassisLocations.RightLeg,
        };

        /// <summary>Repairs every Mech in the bay; returns how many there were.</summary>
        internal static int Apply(SimGameState sim)
        {
            int count = 0;
            foreach (MechDef mech in sim.ActiveMechs.Values)
            {
                if (mech == null) continue;
                sim.Mech_InstantRepairAll(mech); // structure and components, as the game's event does
                foreach (ChassisLocations loc in Locations)
                {
                    LocationLoadoutDef l = mech.GetLocationLoadoutDef(loc);
                    if (l == null) continue;
                    l.CurrentArmor = l.AssignedArmor;
                    l.CurrentRearArmor = l.AssignedRearArmor;
                }
                count++;
            }
            return count;
        }

        /// <summary>The CHEATS button: the host (or a player alone) repairs now; a guest asks the host.</summary>
        internal static void Run()
        {
            try
            {
                GameInstance game = UnityGameInstance.BattleTechGame;
                if (game?.Simulation == null || game.Combat != null) return;
                if (BattleTech.Network.CampaignPermissions.IsClient)
                {
                    GuestShip.Send("REPAIR ALL", "repairall");
                    return;
                }
                int n = Apply(game.Simulation);
                CampaignSessionHost.Active?.MarkDirty(); // the friend gets the repaired ship
                Log.Info("cheat: repaired all " + n + " Mechs");
                CoopHelp.Show("REPAIR ALL", CoopRules.RepairedText(n));
            }
            catch (Exception e)
            {
                Log.Error("REPAIR ALL failed", e);
            }
        }
    }
}

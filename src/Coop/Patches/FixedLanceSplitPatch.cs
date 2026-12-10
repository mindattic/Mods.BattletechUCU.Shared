using System.Collections.Generic;
using System.Linq;
using BattleTech;
using BattleTech.Network;
using BattleTech.Network.Server;
using BattleTech.Network.Server.Sessions;
using HarmonyLib;

using Mods.BattletechUCU.Shared;

namespace Mods.BattletechUCU.Coop.Patches
{
    /// <summary>
    /// Host = Mechs 1-2, guest = Mechs 3-4 (or the host's plan from Esc > COOP > ASSIGN MECHS), with no clicks on the lance screen.
    ///
    /// UCU (CampaignSessionHost) keeps one owner per lance slot in its private list <c>slotOwners</c>: "" means the host,
    /// otherwise a guest's PlayerID. Every change to the mission setup goes through the private <c>PushSetup()</c>, which
    /// turns that list into the rows it sends to the guests. The lance screen calls it every 0.25 s
    /// (CampaignLanceSetup.Refresh → UpdateMissionLance), and it also runs when a guest connects or leaves.
    /// So enforcing the rule just before PushSetup covers: the screen opening, a guest joining after it opened,
    /// a Mech moved between slots, and the host clicking an OWNER button (it's set back on the next push).
    ///
    /// The owners chosen here are what UCU saves into its co-op record at launch (by player id), so a battle save
    /// reloads with the same friend on the same Mechs. Only the two-player case is changed; with more guests
    /// UCU's own manual assignment is left alone.
    /// Up to four players: each slot goes to the player in its planned seat (Seats), or to the host while that
    /// seat is empty. New players' seats have no slots until the host gives them some (they spectate).
    /// </summary>
    [HarmonyPatch(typeof(CampaignSessionHost), "PushSetup")]
    internal static class FixedLanceSplitPatch
    {
        internal static readonly AccessTools.FieldRef<CampaignSessionHost, CampaignSetupState> SetupRef =
            AccessTools.FieldRefAccess<CampaignSessionHost, CampaignSetupState>("setup");
        static readonly AccessTools.FieldRef<CampaignSessionHost, List<string>> SlotOwnersRef =
            AccessTools.FieldRefAccess<CampaignSessionHost, List<string>>("slotOwners");
        static readonly AccessTools.FieldRef<CampaignSessionHost, HashSet<string>> ReadyRef =
            AccessTools.FieldRefAccess<CampaignSessionHost, HashSet<string>>("readyPlayers");
        static readonly AccessTools.FieldRef<CampaignSessionHost, List<NetworkSession>> ClientsRef =
            AccessTools.FieldRefAccess<CampaignSessionHost, List<NetworkSession>>("clients");

        static string _lastLogged;

        internal static int ClientCount(CampaignSessionHost host)
        {
            List<NetworkSession> clients = ClientsRef(host);
            return clients == null ? 0 : clients.Count;
        }

        internal static List<NetworkSession> Clients(CampaignSessionHost host) => ClientsRef(host) ?? new List<NetworkSession>();

        /// <summary>
        /// The lance follows the seats' gear (SeatGear): a slot whose Mech, or else MechWarrior, belongs to a seat goes to
        /// that seat; other slots keep the plan. Each change goes through CoopMenu.SetPlanned (synced, saved, logged).
        /// </summary>
        static void FollowGear(CampaignSetupState setup)
        {
            if (setup.slots == null || LanceSplit.Gear.IsEmpty) return;
            SimGameState sim = UnityGameInstance.BattleTechGame?.Simulation;
            foreach (CampaignSetupSlot slot in setup.slots)
            {
                if (slot == null || slot.slot < 0 || slot.slot >= CoopRules.MinLanceSlots) continue;
                string pilotId = PilotIdOf(sim, slot.pilotGuid);
                int planned = (int)LanceSplit.Planned(slot.slot);
                int want = LanceSplit.Gear.SlotSeat(slot.mechGuid, pilotId, planned);
                if (want >= 1 && want != planned) CoopMenu.SetPlanned(slot.slot, LanceSplit.Seat(want));
            }
        }

        /// <summary>The pilot ID (kept in saves) of the MechWarrior with this Pilot.GUID (which may not be), from the roster.</summary>
        internal static string PilotIdOf(SimGameState sim, string pilotGuid)
        {
            if (sim == null || string.IsNullOrEmpty(pilotGuid)) return null;
            foreach (Pilot p in sim.PilotRoster) if (p?.GUID == pilotGuid) return p.pilotDef?.Description?.Id;
            Pilot commander = sim.Commander;
            return commander?.GUID == pilotGuid ? commander.pilotDef?.Description?.Id : null;
        }

        static void Prefix(CampaignSessionHost __instance)
        {
            if (!CoopCore.Settings.FixedLanceSplit || !CoopModes.OnForCurrentGame()) return; // co-op paused here: this mode's co-op mod isn't installed (CoopModes)
            try
            {
                CampaignSetupState setup = SetupRef(__instance);
                if (setup == null || setup.launching) return; // owners are frozen once launch starts

                if (ClientsRef(__instance) == null) return;
                FollowGear(setup);
                string[] seats = Seats.Current(__instance); // Players 2-4 by seat; the pretend ones when alone

                // Every slot gets an owner, filled or not, so a Mech dropped into slot 3 later is already the guest's.
                int setupSlots = setup.slots == null ? 0 : setup.slots.Count;
                List<string> unready = CoopRules.ApplySplit(SlotOwnersRef(__instance), setupSlots, seats);
                if (unready.Count > 0)
                {
                    // Same bookkeeping as UCU's SetSlotOwner: a changed owner takes back both players' ready.
                    HashSet<string> ready = ReadyRef(__instance);
                    if (ready != null) foreach (string id in unready) ready.Remove(id ?? "");
                    setup.revision++;
                    string text = "lance split applied: " + CoopRules.PlanText() + " | seats=" + string.Join(",", seats.Select(s => s ?? "-").ToArray()) + " | contract=" + setup.contract;
                    if (text != _lastLogged) { Log.Info(text); _lastLogged = text; }
                }
            }
            catch (System.Exception e)
            {
                Log.Error("lance split failed; UCU's own assignment is used", e);
            }
        }
    }
}

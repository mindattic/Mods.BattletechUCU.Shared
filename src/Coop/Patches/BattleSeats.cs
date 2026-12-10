using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using BattleTech;
using BattleTech.Network;
using BattleTech.Network.Client;
using BattleTech.Network.Server;
using BattleTech.Network.Server.Sessions;

using Mods.BattletechUCU.Shared;

namespace Mods.BattletechUCU.Coop.Patches
{
    /// <summary>
    /// Seats own the Mechs in battle too. Once a second the host compares UCU's co-op map with the plan (COOP > MECHS)
    /// and the seats (COOP > PLAYERS): each lance Mech should be commanded by whoever sits in its planned seat, or by
    /// the host while that seat is empty. A Mech that should change hands is handed over with UCU's own rejoin message
    /// (MechOwnership.Assign), which every guest adopts, so all games agree; it waits while any order is resolving and
    /// while that Mech is part-way through its turn. Mechs of a player who disconnected are left to UCU and the
    /// rejoin wait (CoopRules.BattleOwnerFor). Host only, real co-op battles only (the solo test hands over at once).
    /// </summary>
    internal static class BattleSeats
    {
        static readonly Stopwatch Every = Stopwatch.StartNew();
        static bool _failed;

        internal static void Tick(GameInstance game)
        {
            if (_failed || Every.ElapsedMilliseconds < 1000 || !CoopModes.OnForCurrentGame()) return; // co-op paused here: this mode's co-op mod isn't installed (CoopModes)
            Every.Restart();
            try
            {
                CombatGameState combat = game?.Combat;
                CampaignSessionHost host = CampaignSessionHost.Active;
                if (combat == null || host == null || CampaignPermissions.IsClient || CyclePlayers.Active(combat) || Unity.LoadingCurtainUp()) return;
                NetworkGameInstance net = combat.NetworkGameInstance;
                CoopUnitMap map = net?.CoopUnitMap;
                if (net == null || !net.IsCoopCombat || map == null || string.IsNullOrEmpty(map.LocalPlayerId)) return;
                if (combat.StackManager != null && combat.StackManager.IsAnyOrderActive) return;

                string hostId = map.LocalPlayerId;
                var connected = new HashSet<string>(Seats.ConnectedIds(), StringComparer.Ordinal);
                foreach (KeyValuePair<int, string> binding in map.GuidBySlot.ToList())
                {
                    int slot = binding.Key;
                    AbstractActor actor = combat.FindActorByGUID(binding.Value);
                    if (actor == null || actor.IsDead || actor.team != combat.LocalPlayerTeam) continue;
                    if (actor.HasBegunActivation && !actor.HasActivatedThisRound) continue; // mid-turn: next time
                    int planned = (int)LanceSplit.Planned(slot);
                    string occupant = planned >= 2 ? Seats.IdOf(planned) : null;
                    string current = slot < map.SlotOwners.Count ? map.SlotOwners[slot] : null;
                    if (string.IsNullOrEmpty(current)) current = hostId;
                    string want = CoopRules.BattleOwnerFor(occupant, occupant != null && connected.Contains(occupant), hostId, current, connected.Contains(current));
                    if (want != null) MechOwnership.Assign(combat, actor, want);
                }
            }
            catch (Exception e)
            {
                _failed = true;
                Log.Error("seats in battle: turned off for this session; COOP > MECHS still hands Mechs over", e);
            }
        }

        /// <summary>The player who should command a lance slot now (the planned seat's player if here, else the host), for the window.</summary>
        internal static string IntendedOwner(CombatGameState combat, int slot)
        {
            if (CyclePlayers.Active(combat)) return CyclePlayers.IdOf(Math.Max(1, (int)LanceSplit.Planned(slot)));
            string hostId = combat?.NetworkGameInstance?.CoopUnitMap?.LocalPlayerId ?? CoopMenu.LocalId;
            int planned = (int)LanceSplit.Planned(slot);
            string occupant = planned >= 2 ? Seats.IdOf(planned) : null;
            return occupant != null && Seats.ConnectedIds().Contains(occupant) ? occupant : hostId;
        }
    }
}

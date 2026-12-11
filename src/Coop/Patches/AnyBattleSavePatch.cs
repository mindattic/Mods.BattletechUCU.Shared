using System;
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
    /// Any battle save is a co-op battle save (mod.json "BattleSavesAreCoop").
    ///
    /// UCU already reopens a co-op session when the host loads a battle save that has a co-op record
    /// (CampaignCoopRecord, UCU's own .coop.json beside the campaign), and a player who connects during that battle
    /// is sent the battle and given their lance slots back between two Mech activations
    /// (CampaignSessionHost.RestoreRejoinSlots). This mod uses exactly that, and changes three things:
    ///  1. A battle save with no record for this battle (made single player, or by the guest) gets one written on load
    ///     (host owns every Mech), so every battle save reopens co-op.
    ///  2. The host never waits: on load the absent guest's Mechs go to the host at once (UCU would hold the battle
    ///     for 180 s).
    ///  3. Whoever joins (not banned, up to three others) is let in automatically and given the Mechs the lance plan
    ///     has for their seat (Players 2-4, Seats) at UCU's next safe point; a new player with none spectates. Until
    ///     then the host plays them.
    /// The save file itself is unchanged; the battle state is the game's own.
    /// </summary>
    internal static class Player2Seat
    {
        internal static string ContractGuid;       // the loaded battle the seats belong to
        internal static volatile string Player2;   // the first absent player of the loaded battle (for the log)

        internal static readonly AccessTools.FieldRef<CampaignSessionHost, HashSet<string>> RosterRef =
            AccessTools.FieldRefAccess<CampaignSessionHost, HashSet<string>>("contractRoster");
        internal static readonly AccessTools.FieldRef<CampaignSessionHost, Dictionary<string, List<int>>> LaunchSlotsRef =
            AccessTools.FieldRefAccess<CampaignSessionHost, Dictionary<string, List<int>>>("launchSlots");
        internal static readonly AccessTools.FieldRef<CampaignSessionHost, HashSet<string>> ReloadPendingRef =
            AccessTools.FieldRefAccess<CampaignSessionHost, HashSet<string>>("reloadPending");
        internal static readonly AccessTools.FieldRef<CampaignSessionHost, IGameServer> ServerRef =
            AccessTools.FieldRefAccess<CampaignSessionHost, IGameServer>("server");
        internal static readonly AccessTools.FieldRef<CampaignSessionHost, CampaignSidecar> SidecarRef =
            AccessTools.FieldRefAccess<CampaignSessionHost, CampaignSidecar>("sidecar");

        internal static GameInstance Game => UnityGameInstance.BattleTechGame;
        internal static string HostId => Game?.ProfileManager?.ActiveSession?.ID;

        internal static bool IsOpen(CampaignSessionHost host)
        {
            // BattleSavesAreCoop is not checked here: a battle save only sets ContractGuid with it on, and a battle the host
            // launched (HostedBattleSeatPatch) must stay open to joining whatever that setting says.
            if (host == null || !host.ContractRunning || ContractGuid == null) return false;
            GameInstance game = Game;
            return game?.NetworkGameInstance != null && game.NetworkGameInstance.IsCoopCombat
                   && string.Equals(game.Combat?.ActiveContract?.GUID, ContractGuid, StringComparison.Ordinal);
        }

        /// <summary>Keeps UCU's co-op record in step, so loading a later save of this battle knows who Player 2 was.</summary>
        internal static void UpdateRecord(Action<CampaignCoopRecord> change)
        {
            string instance = Game?.Simulation?.InstanceGUID;
            if (instance == null) return;
            CampaignCoopRecord record = CampaignCoopRecord.Load(instance);
            if (record == null || !string.Equals(record.ContractGuid, ContractGuid, StringComparison.Ordinal)) return;
            change(record);
            record.Save(instance);
        }
    }

    /// <summary>1. Write a co-op record for a battle save that has none, before UCU looks for it.</summary>
    [HarmonyPatch(typeof(CampaignSessionHost), nameof(CampaignSessionHost.TryResumeFromSave))]
    internal static class AnyBattleSaveOpensCoopPatch
    {
        static void Prefix(GameInstance gameInstance, CombatGameState combat)
        {
            Player2Seat.ContractGuid = null;
            Player2Seat.Player2 = null;
            if (!CoopCore.Settings.BattleSavesAreCoop || CoopCore.Settings.ImpersonatePlayer) return;
            try
            {
                string instance = gameInstance?.Simulation?.InstanceGUID;
                string hostId = gameInstance?.ProfileManager?.ActiveSession?.ID;
                string contract = combat?.ActiveContract?.GUID;
                if (instance == null || string.IsNullOrEmpty(hostId) || string.IsNullOrEmpty(contract)) return;

                CampaignCoopRecord existing = CampaignCoopRecord.Load(instance);
                Player2Seat.ContractGuid = contract;
                if (!CoopRules.NeedsCoopRecord(existing?.ContractGuid, existing?.HostPlayerId, contract, hostId))
                {
                    int size = CoopRules.SessionSize(CoopCore.Settings.MaxPlayers);
                    if (existing.MaxPlayers < size)
                    {
                        // A save from a two-player session: reopen it for the whole team (UCU sizes the session from the record).
                        existing.MaxPlayers = size;
                        existing.Save(instance);
                        Log.Info("battle save loaded: its co-op record was for fewer players; reopened for " + size);
                    }
                    Log.Info("battle save loaded: it has a co-op record; co-op session reopens, players take their Mechs when they join (" + CoopRules.PlanText() + ")");
                    return;
                }
                var record = new CampaignCoopRecord { ContractGuid = contract, HostPlayerId = hostId, MaxPlayers = CoopRules.SessionSize(CoopCore.Settings.MaxPlayers) };
                record.Roster.Add(hostId);
                record.LaunchOwners.AddRange(CoopRules.HostOwnsAll(hostId, CoopRules.MinLanceSlots));
                record.Save(instance);
                Log.Info("battle save loaded: no co-op record for this battle, wrote one; co-op session opens, you have all Mechs until the others join");
            }
            catch (Exception e)
            {
                Player2Seat.ContractGuid = null;
                Log.Error("could not open co-op for this battle save; it loads as UCU would", e);
            }
        }
    }

    /// <summary>2. The host plays at once: an absent guest's Mechs go to the host until they join.</summary>
    [HarmonyPatch(typeof(CampaignSessionHost), "ApplyReload")]
    internal static class NoWaitOnBattleLoadPatch
    {
        static void Postfix(CampaignSessionHost __instance, bool __result, string hostId)
        {
            if (!__result || Player2Seat.ContractGuid == null) return;
            try
            {
                CoopUnitMap map = Player2Seat.Game?.NetworkGameInstance?.CoopUnitMap;
                HashSet<string> pending = Player2Seat.ReloadPendingRef(__instance);
                foreach (string absent in pending.ToList())
                {
                    int moved = map == null ? 0 : map.ReassignOwner(absent, hostId);
                    if (Player2Seat.Player2 == null) Player2Seat.Player2 = absent;
                    Log.Info("battle loaded: " + absent + " isn't here yet, you control their " + moved + " Mech(s) until they join");
                }
                pending.Clear(); // UCU ends its hold on the next frame ("all-returned"): no waiting
            }
            catch (Exception e)
            {
                Log.Error("could not skip the wait for the guest; UCU's wait applies", e);
            }
        }
    }

    /// <summary>A battle save without a co-op record has no slot-to-Mech bindings: bind the lance in deploy order once the battle is loaded.</summary>
    [HarmonyPatch(typeof(GameInstance), nameof(GameInstance.LaunchContractFromSave))]
    internal static class BindLoadedLancePatch
    {
        static void Postfix(GameInstance __instance)
        {
            if (Player2Seat.ContractGuid == null) return;
            try
            {
                CoopUnitMap map = __instance.NetworkGameInstance?.CoopUnitMap;
                Team team = __instance.Combat?.LocalPlayerTeam;
                string hostId = Player2Seat.HostId;
                if (map == null || team == null || hostId == null || map.GuidBySlot.Count > 0) return;
                for (int i = 0; i < team.units.Count; i++)
                {
                    while (map.SlotOwners.Count <= i) map.SlotOwners.Add(hostId);
                    map.BindSlot(i, team.units[i].GUID);
                }
                var bindings = map.GuidBySlot.Select(b => b.Key.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + b.Value).OrderBy(b => b, StringComparer.Ordinal).ToList();
                Player2Seat.UpdateRecord(r => { r.Bindings.Clear(); r.Bindings.AddRange(bindings); });
                Log.Info("battle loaded: bound " + bindings.Count + " lance slot(s) to your Mechs");
            }
            catch (Exception e)
            {
                Log.Error("could not bind the lance; Player 2 may not get Mechs in this battle", e);
            }
        }
    }

    /// <summary>3a. A player connecting during the loaded battle may join it, up to four players (UCU otherwise refuses anyone not in the battle's roster).</summary>
    [HarmonyPatch(typeof(CampaignSessionHost), nameof(CampaignSessionHost.IsContractRosterMember))]
    internal static class Player2SeatRosterPatch
    {
        static void Postfix(CampaignSessionHost __instance, string playerId, ref bool __result)
        {
            if (__result) return;
            try
            {
                if (!Player2Seat.IsOpen(__instance)) return;
                CampaignSidecar sidecar = Player2Seat.SidecarRef(__instance);
                bool banned = sidecar != null && sidecar.Banned(playerId);
                bool already = FixedLanceSplitPatch.Clients(__instance).Any(c => c?.PlayerID == playerId);
                if (!CoopRules.CanJoinBattle(playerId, Player2Seat.HostId, banned, already, FixedLanceSplitPatch.ClientCount(__instance))) return;
                __result = true;
            }
            catch (Exception e)
            {
                Log.Error("battle join check failed; UCU's roster check applies", e);
            }
        }
    }

    /// <summary>3b. Accept a joining player's request without the host having to answer it mid-battle.</summary>
    [HarmonyPatch(typeof(CampaignSessionHost), "OnRequestArrived")]
    internal static class Player2SeatAcceptPatch
    {
        static void Postfix(CampaignSessionHost __instance, CampaignJoinGate.PendingJoin pending)
        {
            try
            {
                if (pending == null || !Player2Seat.IsOpen(__instance) || !__instance.IsContractRosterMember(pending.PlayerID)) return;
                IGameServer server = Player2Seat.ServerRef(__instance);
                if (server?.JoinGate == null) return;
                server.JoinGate.Accept(pending.PlayerID);
                Log.Info("player joining the battle: " + pending.PlayerHandle + " (" + pending.PlayerID + ")");
            }
            catch (Exception e)
            {
                Log.Error("could not accept the joining player; accept them from UCU's panel", e);
            }
        }
    }

    /// <summary>3c. As a player connects: give them their seat, put them on the battle's roster with their seat's planned Mechs (none: they spectate). UCU then sends them the battle and hands them those Mechs between two activations.</summary>
    [HarmonyPatch(typeof(CampaignSessionHost), nameof(CampaignSessionHost.OnClientConnected))]
    internal static class Player2SeatConnectPatch
    {
        static void Prefix(NetworkSession session)
        {
            try
            {
                CampaignSessionHost host = CampaignSessionHost.Active;
                string id = session?.PlayerID;
                if (id == null || id == CoopMenu.LocalId || !Player2Seat.IsOpen(host)) return;
                CoopUnitMap map = Player2Seat.Game.NetworkGameInstance.CoopUnitMap;
                var ids = FixedLanceSplitPatch.Clients(host).Select(c => c?.PlayerID).Where(p => !string.IsNullOrEmpty(p) && p != CoopMenu.LocalId).ToList();
                if (!ids.Contains(id)) ids.Add(id);
                Seats.Book.Seat(ids);
                int seat = Seats.Book.SeatOf(id);
                List<int> slots = seat == 0 ? new List<int>() : CoopRules.SlotsOf(LanceSplit.Seat(seat), map?.SlotOwners.Count ?? CoopRules.MinLanceSlots);
                string hostId = Player2Seat.HostId;

                Player2Seat.RosterRef(host).Add(id);
                Dictionary<string, List<int>> launch = Player2Seat.LaunchSlotsRef(host);
                // A slot is only one player's: take this player's slots off anyone else's list.
                foreach (var other in launch.Where(kv => kv.Key != id).ToList()) other.Value.RemoveAll(slots.Contains);
                launch[id] = slots;
                Player2Seat.UpdateRecord(r =>
                {
                    if (!r.Roster.Contains(id)) r.Roster.Add(id);
                    foreach (int s in slots) if (s < r.LaunchOwners.Count) r.LaunchOwners[s] = id;
                });
                Log.Info("Player " + (seat == 0 ? "?" : seat.ToString()) + " connected to the battle: " + id + (slots.Count == 0 ? " spectates (no Mechs planned for them)" : " takes Mechs " + string.Join(",", slots.Select(s => (s + 1).ToString()).ToArray()) + " at the next activation"));
            }
            catch (Exception e)
            {
                Log.Error("could not give the joining player their Mechs; they join without any", e);
            }
        }
    }
}

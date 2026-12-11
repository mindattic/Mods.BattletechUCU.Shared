using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using BattleTech;
using BattleTech.Network;
using BattleTech.Network.Client;
using BattleTech.Network.Server;
using BattleTech.Network.Server.Sessions;
using HarmonyLib;

using Mods.BattletechUCU.Shared;

namespace Mods.BattletechUCU.Coop.Patches
{
    /// <summary>
    /// Seats own their gear, and "CHECKED OUT" is shown (owner, 2026-12-11). The host assigns players to seats and gives
    /// each seat Mechs and MechWarriors (COOP > MECHS); each seat's player then changes their own Mechs and MechWarriors,
    /// and nobody else may while that player is here (SeatGear.EditBlocked; the host may when the seat is empty). Unowned
    /// gear stays open to everyone, with the check-outs as before (UCU's Mech Lab lock, the mod's MechWarrior check-out).
    ///
    /// The host's game builds the list of what each player has checked out right now (a Mech open in their Mech Lab, a
    /// MechWarrior they are training) twice a second and sends it to the guests when it changes (CheckOuts,
    /// "ccoop|out|"). The PARTY panel shows it under each player, and COOP > MECHS marks each checked-out row.
    /// Ship only; nothing runs in battle.
    /// </summary>
    internal static class CheckOutSync
    {
        static readonly PropertyInfo LocksProp = AccessTools.Property(typeof(CampaignSessionHost), "MechLabLocks");
        static readonly Stopwatch Every = Stopwatch.StartNew();
        static string _lastSent;
        static bool _failed;

        /// <summary>What everyone has checked out (the host's own list, or the last one the host sent).</summary>
        internal static CheckOuts Current = new CheckOuts();

        /// <summary>Host, each frame (from Invite.Tick): rebuild the list twice a second and send it when it changed.</summary>
        internal static void Tick(GameInstance game)
        {
            if (_failed || Every.ElapsedMilliseconds < 500) return;
            Every.Restart();
            Refresh();
        }

        /// <summary>Host: rebuild the list now and send it when it changed (Tick, and the unattended self test).</summary>
        internal static void Refresh()
        {
            if (_failed) return;
            try
            {
                CampaignSessionHost host = CampaignSessionHost.Active;
                if (host == null) { if (!CampaignPermissions.IsClient) Current = new CheckOuts(); return; }
                var items = new List<(bool pilot, string id, string player)>();
                string hostId = MechClaimStore.HostId(host);
                if (LocksProp?.GetValue(host, null) is Dictionary<string, string> locks)
                    foreach (var kv in locks.ToList()) items.Add((false, kv.Key, Local(kv.Value, hostId)));
                foreach (var kv in PilotCheckout.For(host).All()) items.Add((true, kv.Key, Local(kv.Value, hostId)));
                var now = new CheckOuts(items);
                string payload = now.Encode();
                Current = now;
                if (payload == _lastSent) return;
                _lastSent = payload;
                foreach (NetworkSession s in FixedLanceSplitPatch.Clients(host)) CoopSync.Send(s, payload);
                CoopMenu.PlayersChanged();
            }
            catch (Exception e)
            {
                _failed = true;
                Log.Error("check-out list failed and is off for this session (check-outs themselves still work)", e);
            }
        }

        /// <summary>UCU's lock names the host by its own host id; the party lists the host by the profile id.</summary>
        static string Local(string id, string hostId) => string.Equals(id, hostId, StringComparison.Ordinal) ? CoopMenu.LocalId : id;

        /// <summary>Host: a guest just joined; send them the list now.</summary>
        internal static void Welcome(NetworkSession session) => CoopSync.Send(session, Current.Encode());

        /// <summary>Guest: the host's list arrived.</summary>
        internal static bool Receive(string payload)
        {
            CheckOuts list = CheckOuts.Decode(payload);
            if (list == null) return false;
            Current = list;
            CoopMenu.PlayersChanged();
            return true;
        }

        /// <summary>One player's check-outs as "CHECKED OUT: Atlas, Glitch" (names from this game's ship), or null.</summary>
        internal static string TextFor(string playerId)
        {
            var mine = Current.Of(playerId);
            if (mine.Count == 0) return null;
            SimGameState sim = UnityGameInstance.BattleTechGame?.Simulation;
            return CoopRules.CheckedOutText(mine.Select(i => i.pilot ? PilotName(sim, i.id) : MechName(sim, i.id)));
        }

        /// <summary>"CHECKED OUT (name)" for a COOP > MECHS row, or null.</summary>
        internal static string RowNote(bool pilot, string id)
        {
            string who = Current.HolderOf(pilot, id);
            return who == null ? null : "CHECKED OUT (" + CoopMenu.NameOf(who) + ")";
        }

        static string MechName(SimGameState sim, string guid)
        {
            MechDef mech = sim?.ActiveMechs?.Values.FirstOrDefault(m => m != null && m.GUID == guid);
            return mech == null ? "a Mech" : mech.Description?.UIName ?? mech.Name;
        }

        static string PilotName(SimGameState sim, string pilotId)
        {
            if (sim == null) return "a MechWarrior";
            Pilot p = new[] { sim.Commander }.Concat(sim.PilotRoster).FirstOrDefault(x => x?.pilotDef?.Description?.Id == pilotId);
            return p?.Callsign ?? "a MechWarrior";
        }

        // ---- seats own their gear

        /// <summary>
        /// Host: whether `me` (a player id; the host's own id, or a pretend player's) is kept off a Mech (pilot = false)
        /// or MechWarrior because it belongs to another seat. Returns the refusal text, or null if `me` may change it.
        /// Never while co-op is paused (this mode's co-op mod isn't installed): the seats and COOP > MECHS are hidden then.
        /// </summary>
        internal static string SeatRefusal(CampaignSessionHost host, bool pilot, string id, string me)
        {
            if (host == null || string.IsNullOrEmpty(id) || !CoopModes.OnForCurrentGame()) return null; // co-op paused here: seats step aside
            int owner = LanceSplit.Gear.SeatOf(pilot, id);
            if (owner == 0) return null;
            bool meIsHost = string.IsNullOrEmpty(me) || string.Equals(me, MechClaimStore.HostId(host), StringComparison.Ordinal) || me == CoopMenu.LocalId;
            int mySeat = meIsHost ? 1 : Seats.NumberOf(me);
            string ownerId = OwnerId(host, owner);
            bool present = owner == 1 || (ownerId != null && MechClaimStore.Present(host)(ownerId));
            if (!SeatGear.EditBlocked(owner, mySeat, present)) return null;
            return CoopRules.SeatOwnsText(owner, ownerId == null || !present ? null : CoopMenu.NameOf(ownerId), pilot);
        }

        static string OwnerId(CampaignSessionHost host, int seat)
        {
            if (seat == 1) return CoopMenu.LocalId;
            string id = Seats.IdOf(seat);
            if (id != null) return id;
            return SimulatedGuest.Active(FixedLanceSplitPatch.ClientCount(host)) ? SimulatedGuest.IdOf(seat) : null;
        }
    }
}

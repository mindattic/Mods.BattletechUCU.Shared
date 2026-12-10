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

using Mods.BattletechUCU.MechCommander.Shared;

namespace Mods.BattletechUCU.MechCommander.Coop.Patches
{
    /// <summary>
    /// Each player sees what the others changed on the ship (ShowPartnerChanges): "GunGreenEyes refit Blackjack.",
    /// "Gideonkain hired Medusa.", "GunGreenEyes took from storage: 1x Medium Laser."
    ///
    /// UCU already keeps both games' company in step (the guest's actions are requests the host applies; the host's state
    /// reaches the guest in snapshots), but tells only of refits and contracts. Once a second, on the ship, each game looks
    /// at its company (Mechs and loadouts, pilots and skills, storage: CoopRules.ShipState) and compares it with the last
    /// look (CoopRules.DescribeChanges). Who did it (CoopRules.ChangedBy): on the host, the guest if one of their requests
    /// was just handled; on the guest, the host unless the guest just sent a request. Your own changes aren't announced.
    /// Shown as the ship's event toasts. Nothing runs in battle, nothing is sent: display only.
    /// </summary>
    internal static class PartnerChanges
    {
        static readonly Stopwatch Clock = Stopwatch.StartNew();
        static readonly Stopwatch PartnerRequest = new Stopwatch();
        static readonly Stopwatch OwnRequest = new Stopwatch();
        internal static volatile string PartnerName;
        static CoopRules.ShipState _last;
        static SimGameState _lastSim;
        static long _nextLook;
        static bool _failed;
        static readonly MethodInfo RosterClient = AccessTools.Method(typeof(CampaignSessionHost), "TryGetRosterClient");
        static readonly string[] CompanyKinds = { "MechBay", "Mechwarriors", "Store", "Engineering" };

        /// <summary>Host: a guest's request is being handled.</summary>
        internal static void PartnerRequested(object sender, string kind)
        {
            if (!CompanyKinds.Contains(kind)) return;
            PartnerRequest.Restart();
            try
            {
                CampaignSessionHost host = CampaignSessionHost.Active;
                var args = new object[] { sender, null, null };
                if (host != null && RosterClient != null && (bool)RosterClient.Invoke(host, args) && args[1] is NetworkSession s)
                    PartnerName = CoopMenu.NameOf(s.PlayerID);
            }
            catch (Exception e) { Log.Error("could not name the player behind a request", e); }
        }

        /// <summary>Guest: this game sent a request.</summary>
        internal static void OwnRequested(string kind)
        {
            if (CompanyKinds.Contains(kind)) OwnRequest.Restart();
        }

        internal static void Tick(GameInstance game)
        {
            if (_failed || !CoopCore.Settings.ShowPartnerChanges) return;
            SimGameState sim = game?.Simulation;
            bool host = CampaignSessionHost.Active != null, guest = CampaignPermissions.IsClient;
            bool onShip = sim != null && game.Combat == null && sim.UXAttached && sim.HasSimShipBeenSet;
            if (!onShip || (!host && !guest)) { _last = null; return; } // look afresh after a battle or a load
            if (Clock.ElapsedMilliseconds < _nextLook) return;
            _nextLook = Clock.ElapsedMilliseconds + 1000;
            try
            {
                CoopRules.ShipState now = Look(sim);
                if (_last != null && ReferenceEquals(sim, _lastSim))
                {
                    string partner = guest ? CoopMenu.NameOf(CoopMenu.KnownHostId ?? "") : PartnerName;
                    string who = CoopRules.ChangedBy(host, Seconds(PartnerRequest), Seconds(OwnRequest), partner);
                    if (who != null)
                        foreach (string line in CoopRules.DescribeChanges(_last, now, who)) Toast(sim, line);
                }
                _last = now;
                _lastSim = sim;
            }
            catch (Exception e)
            {
                _failed = true;
                Log.Error("partner-change notices stopped (the games still stay in step)", e);
            }
        }

        static double Seconds(Stopwatch w) => w.IsRunning ? w.Elapsed.TotalSeconds : -1;

        static CoopRules.ShipState Look(SimGameState sim)
        {
            var state = new CoopRules.ShipState();
            foreach (MechDef m in sim.ActiveMechs.Values.Concat(sim.ReadyingMechs.Values))
            {
                if (m == null || string.IsNullOrEmpty(m.GUID)) continue;
                string loadout = string.Join(",", (m.Inventory ?? new MechComponentRef[0])
                    .Select(c => c.ComponentDefID + "@" + c.MountedLocation).OrderBy(x => x, StringComparer.Ordinal).ToArray());
                state.Mechs[m.GUID] = (m.Name, loadout);
            }
            foreach (Pilot p in sim.PilotRoster)
            {
                if (p == null || string.IsNullOrEmpty(p.GUID)) continue;
                state.Pilots[p.GUID] = (p.Callsign, p.Gunnery + "/" + p.Piloting + "/" + p.Guts + "/" + p.Tactics);
            }
            foreach (string key in sim.GetAllInventoryStrings())
            {
                int count = sim.CompanyStats.GetValue<int>(key);
                if (count <= 0) continue;
                string name = ItemName(key);
                state.Items[name] = (state.Items.TryGetValue(name, out int c) ? c : 0) + count;
            }
            return state;
        }

        /// <summary>"Item.WeaponDef.Weapon_Laser_MediumLaser_0-STOCK" (or with ".DAMAGED") to "Laser MediumLaser".</summary>
        static string ItemName(string key)
        {
            string[] parts = key.Split('.');
            string id = parts.Length > 2 ? parts[2] : key;
            string[] bits = id.Split('_');
            return bits.Length >= 3 ? bits[1] + " " + bits[2] : id;
        }

        static void Toast(SimGameState sim, string line)
        {
            Log.Info("partner change: " + line);
            object room = Unity.Get(Unity.Get(sim, "RoomManager"), "ShipRoom");
            if (room != null) Unity.Call(room, "AddEventToast", new Localize.Text("{0}", line));
        }
    }

    [HarmonyPatch(typeof(CampaignRequestRouter), nameof(CampaignRequestRouter.Handle))]
    internal static class PartnerRequestPatch
    {
        static void Prefix(object sender, string payload)
        {
            try
            {
                string[] parts = payload?.Split('|');
                if (parts != null && parts.Length == 4 && parts[0] == "cmp5q") PartnerChanges.PartnerRequested(sender, parts[2]);
            }
            catch (Exception e) { Log.Error("request watch failed", e); }
        }
    }

    [HarmonyPatch(typeof(CampaignSessionClient), nameof(CampaignSessionClient.SendRequest))]
    internal static class OwnRequestPatch
    {
        static void Prefix(string kind) => PartnerChanges.OwnRequested(kind);
    }
}

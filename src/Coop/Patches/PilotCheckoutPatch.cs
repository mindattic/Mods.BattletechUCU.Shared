using System;
using System.Linq;
using System.Reflection;
using BattleTech;
using BattleTech.Network;
using BattleTech.Network.Client;
using BattleTech.Network.Server;
using BattleTech.Network.Server.Sessions;
using BattleTech.UI;
using HarmonyLib;

using Mods.BattletechUCU.Shared;

namespace Mods.BattletechUCU.Coop.Patches
{
    /// <summary>
    /// Pilot check-out in the Barracks (PilotCheckouts holds the rules). UCU already checks out a Mech while someone has
    /// it in the Mech Lab, reserves the storage parts a refit takes, and refreshes the store when the other player buys;
    /// pilots had nothing: both players could train the same MechWarrior and the later confirm overwrote the first.
    ///
    /// The host's game keeps the list. The host checks a MechWarrior out with their first skill click; the guest's first
    /// click sends a check-out request (a refusal resets their training and shows why). Training, dismissing or
    /// customising someone else's checked-out MechWarrior is refused: the host's clicks with a popup, the guest's UCU
    /// requests with UCU's own refusal. Confirm, reset, another MechWarrior or leaving the Barracks checks in.
    /// Ship only; nothing runs in battle.
    /// </summary>
    internal static class PilotCheckout
    {
        static readonly PilotCheckouts Store = new PilotCheckouts();
        static CampaignSessionHost _host;
        static readonly MethodInfo RefuseRequest = AccessTools.Method(typeof(CampaignSessionHost), "RefuseRequest");
        static readonly FieldInfo BasePilot = AccessTools.Field(typeof(SGBarracksAdvancementPanel), "basePilot");
        static readonly FieldInfo CurPilot = AccessTools.Field(typeof(SGBarracksMWDetailPanel), "curPilot");
        static readonly MethodInfo AddButton = AccessTools.Method(typeof(GenericPopupBuilder), "AddButton");
        static readonly MethodInfo ResetPanel = AccessTools.Method(typeof(SGBarracksMWDetailPanel), "OnPilotReset");

        internal static bool On => CampaignSessionHost.Active != null || GuestShip.GuestSends;

        /// <summary>The check-outs for this session (a new session starts empty).</summary>
        internal static PilotCheckouts For(CampaignSessionHost host)
        {
            if (!ReferenceEquals(host, _host)) { Store.Clear(); _host = host; }
            return Store;
        }

        internal static string IdOf(Pilot p) => p?.pilotDef?.Description?.Id;

        // ---- guest side: the one MechWarrior this guest asked for
        static string _guestHolds;
        internal static SGBarracksMWDetailPanel Panel;

        /// <summary>A skill click. False stops it (the host's click on someone else's MechWarrior).</summary>
        internal static bool OnClick(SGBarracksAdvancementPanel advancement)
        {
            string id = IdOf(BasePilot?.GetValue(advancement) as Pilot);
            if (id == null) return true;
            CampaignSessionHost host = CampaignSessionHost.Active;
            if (host != null)
            {
                string seat = CheckOutSync.SeatRefusal(host, true, id, MechClaimStore.Me(host));
                if (seat != null) { Refused(seat); return false; }
                string blocker = For(host).CheckOut(id, MechClaimStore.Me(host), MechClaimStore.Present(host));
                if (blocker == null) return true;
                Refused(CoopRules.PilotBusyText(CoopMenu.NameOf(blocker)));
                return false;
            }
            if (GuestShip.GuestSends && _guestHolds != id)
            {
                _guestHolds = id;
                string asked = id;
                CampaignRequestClient.Begin(CoopRules.ShipRequestKind, CoopRules.EncodeShipRequest("pilot-out", id), "TRAINING LOCKED", (ok, text) =>
                {
                    if (ok || _guestHolds != asked) return;
                    _guestHolds = null;
                    try { if (Panel != null) ResetPanel?.Invoke(Panel, null); } catch (Exception e) { Log.Error("could not reset the refused training", e); }
                });
            }
            return true;
        }

        /// <summary>Confirm, reset, another MechWarrior or leaving the Barracks: give back what this player has out.</summary>
        internal static void CheckIn(string why)
        {
            CampaignSessionHost host = CampaignSessionHost.Active;
            if (host != null)
            {
                PilotCheckouts store = For(host);
                int n = store.CheckInAll(MechClaimStore.HostId(host)) + SimulatedGuest.Ids.Sum(store.CheckInAll);
                if (n > 0) Log.Info("pilot checked in by the host (" + why + ")");
                return;
            }
            if (_guestHolds == null || !GuestShip.GuestSends) { _guestHolds = null; return; }
            string id = _guestHolds;
            _guestHolds = null;
            CampaignRequestClient.Begin(CoopRules.ShipRequestKind, CoopRules.EncodeShipRequest("pilot-in", id), "", null, quiet: true);
        }

        /// <summary>Host: whether `me` may change this MechWarrior; shows why not.</summary>
        internal static bool HostMay(Pilot p)
        {
            CampaignSessionHost host = CampaignSessionHost.Active;
            if (host == null) return true;
            string seat = CheckOutSync.SeatRefusal(host, true, IdOf(p), MechClaimStore.Me(host));
            if (seat != null) { Refused(seat); return false; }
            string blocker = For(host).BlockerFor(IdOf(p), MechClaimStore.Me(host), MechClaimStore.Present(host));
            if (blocker == null) return true;
            Refused(CoopRules.PilotBusyText(CoopMenu.NameOf(blocker)));
            return false;
        }

        /// <summary>Host: a guest's ship request to check a MechWarrior out or in.</summary>
        internal static bool Request(string playerId, string op, string[] f, out string reason)
        {
            reason = "";
            CampaignSessionHost host = CampaignSessionHost.Active;
            if (f.Length < 1 || string.IsNullOrEmpty(f[0])) { reason = "malformed request"; return false; }
            PilotCheckouts store = For(host);
            if (op == "pilot-in") { store.CheckIn(f[0], playerId); return true; }
            string seat = CheckOutSync.SeatRefusal(host, true, f[0], playerId);
            if (seat != null) { reason = seat; return false; }
            string blocker = store.CheckOut(f[0], playerId, MechClaimStore.Present(host));
            if (blocker == null) { Log.Info("pilot " + f[0] + " checked out by " + CoopMenu.NameOf(playerId)); return true; }
            reason = CoopRules.PilotBusyText(CoopMenu.NameOf(blocker));
            return false;
        }

        /// <summary>Host: UCU's Barracks request from a guest. False refuses it (someone else has the MechWarrior).</summary>
        internal static bool GuestRequestAllowed(CampaignSessionHost host, NetworkSession session, string id, string args)
        {
            if (!CoopRules.TryReadPilotRequest(args, out _, out string pilotId)) return true;
            string seat = CheckOutSync.SeatRefusal(host, true, pilotId, session?.PlayerID);
            if (seat != null)
            {
                RefuseRequest.Invoke(host, new object[] { session, id, seat });
                Log.Info("refused " + CoopMenu.NameOf(session?.PlayerID) + "'s Barracks request: the MechWarrior belongs to another seat");
                return false;
            }
            string blocker = For(host).BlockerFor(pilotId, session?.PlayerID, MechClaimStore.Present(host));
            if (blocker == null) return true;
            RefuseRequest.Invoke(host, new object[] { session, id, CoopRules.PilotBusyText(CoopMenu.NameOf(blocker)) });
            Log.Info("refused " + CoopMenu.NameOf(session?.PlayerID) + "'s Barracks request: " + CoopMenu.NameOf(blocker) + " has the MechWarrior");
            return false;
        }

        static void Refused(string text)
        {
            try
            {
                GenericPopupBuilder popup = GenericPopupBuilder.Create("MECHWARRIOR CHECKED OUT", text);
                AddButton?.Invoke(popup, new object[] { "OK", null, true, null }); // its last parameter is an InControl type
                popup.AddFader().Render();
            }
            catch (Exception e) { Log.Error("could not show the check-out refusal", e); }
        }
    }

    [HarmonyPatch(typeof(SGBarracksAdvancementPanel), "OnValueClick")]
    internal static class PilotCheckoutClickPatch
    {
        static bool Prefix(SGBarracksAdvancementPanel __instance)
        {
            try { return !PilotCheckout.On || PilotCheckout.OnClick(__instance); }
            catch (Exception e) { Log.Error("pilot check-out failed; training goes on as UCU has it", e); return true; }
        }
    }

    [HarmonyPatch(typeof(SGBarracksMWDetailPanel), "SetPilot")]
    internal static class PilotCheckinSetPatch
    {
        static void Prefix(SGBarracksMWDetailPanel __instance)
        {
            try { PilotCheckout.Panel = __instance; if (PilotCheckout.On) PilotCheckout.CheckIn("another MechWarrior"); }
            catch (Exception e) { Log.Error("pilot check-in failed", e); }
        }
    }

    [HarmonyPatch(typeof(SGBarracksMWDetailPanel), "OnPilotReset")]
    internal static class PilotCheckinResetPatch
    {
        static void Postfix() { try { if (PilotCheckout.On) PilotCheckout.CheckIn("reset"); } catch (Exception e) { Log.Error("pilot check-in failed", e); } }
    }

    [HarmonyPatch(typeof(SGBarracksMWDetailPanel), "Close")]
    internal static class PilotCheckinClosePatch
    {
        static void Postfix() { try { if (PilotCheckout.On) PilotCheckout.CheckIn("left the Barracks"); } catch (Exception e) { Log.Error("pilot check-in failed", e); } }
    }

    /// <summary>The guest's training reply from the host: done either way, so check in.</summary>
    [HarmonyPatch(typeof(SGBarracksMWDetailPanel), "CMP12OnReply")]
    internal static class PilotCheckinReplyPatch
    {
        static void Postfix() { try { if (PilotCheckout.On) PilotCheckout.CheckIn("training sent"); } catch (Exception e) { Log.Error("pilot check-in failed", e); } }
    }

    /// <summary>The host's own confirm and dismiss: refused if the guest has the MechWarrior out.</summary>
    [HarmonyPatch(typeof(SGBarracksMWDetailPanel), "OnPilotConfirmAccepted")]
    internal static class PilotHostConfirmPatch
    {
        static bool Prefix(SGBarracksMWDetailPanel __instance)
        {
            try { return CampaignSessionHost.Active == null || PilotCheckout.HostMay(AccessTools.Field(typeof(SGBarracksMWDetailPanel), "curPilot").GetValue(__instance) as Pilot); }
            catch (Exception e) { Log.Error("pilot check-out check failed", e); return true; }
        }

        static void Postfix() { try { if (CampaignSessionHost.Active != null) PilotCheckout.CheckIn("confirmed"); } catch (Exception e) { Log.Error("pilot check-in failed", e); } }
    }

    [HarmonyPatch(typeof(SGBarracksMWDetailPanel), "OnDismissPiot")]
    internal static class PilotHostDismissPatch
    {
        static bool Prefix(SGBarracksMWDetailPanel __instance)
        {
            try { return CampaignSessionHost.Active == null || PilotCheckout.HostMay(AccessTools.Field(typeof(SGBarracksMWDetailPanel), "curPilot").GetValue(__instance) as Pilot); }
            catch (Exception e) { Log.Error("pilot check-out check failed", e); return true; }
        }
    }

    /// <summary>Host: the guest's UCU Barracks requests (train, dismiss, customise) respect the check-out.</summary>
    [HarmonyPatch]
    internal static class PilotGuestRequestPatch
    {
        static MethodBase TargetMethod() => AccessTools.Method(AccessTools.TypeByName("BattleTech.Network.Server.CampaignMechwarriorRequests"), "Handle");

        static bool Prefix(CampaignSessionHost host, NetworkSession session, string id, string args)
        {
            try { return host == null || PilotCheckout.GuestRequestAllowed(host, session, id, args); }
            catch (Exception e) { Log.Error("pilot check-out check failed; UCU handles the request", e); return true; }
        }

        static void Postfix(CampaignSessionHost host, NetworkSession session, string args)
        {
            try
            {
                if (host != null && CoopRules.TryReadPilotRequest(args, out string op, out string pilotId) && op != "customize")
                    PilotCheckout.For(host).CheckIn(pilotId, session?.PlayerID);
            }
            catch (Exception e) { Log.Error("pilot check-in failed", e); }
        }
    }
}

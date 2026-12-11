using System;
using System.Linq;
using System.Reflection;
using BattleTech;
using BattleTech.Network;
using BattleTech.Network.Server;
using BattleTech.UI;
using HarmonyLib;

using Mods.BattletechUCU.Shared;

namespace Mods.BattletechUCU.Coop.Patches
{
    /// <summary>
    /// One editor per Mech on the ship (OneEditorPerMech). Both players may use the Mech Bay, but the first one to refit
    /// or repair a Mech claims it for the session: the other player's Mech Lab opens it read-only, and their
    /// repair, scrap, store and bay moves on it are refused with who has it. So two players never change the same
    /// Mech, and there is never a question of whose change counts. Each Mech is repaired by one player alone.
    ///
    /// The host's game decides everything here: the guest's Mech Bay actions are requests the host's game carries out
    /// (UCU's CampaignMechBayRequests / CampaignMechLabHost), and all of them, and the host's own, ask UCU's
    /// CampaignMechLabHost.HeldByOther whether someone else has the Mech. UCU answers only "someone has it open in the
    /// Mech Lab right now"; the mod adds "someone has already worked on it". A claim no longer counts once its player has
    /// left (and, with MechClaimsResetEachContract, when a contract starts). Nothing runs in battle.
    /// </summary>
    internal static class MechClaimStore
    {
        static readonly MechClaims Claims = new MechClaims();
        static CampaignSessionHost _host;
        static readonly PropertyInfo HostIdProp = AccessTools.Property(typeof(CampaignSessionHost), "CMP11HostId");

        /// <summary>Set when HeldByOther refused because of a claim or a seat (not UCU's own lock), so callers can say why.</summary>
        [ThreadStatic] internal static bool LastRefusalWasClaim;

        /// <summary>The words for that refusal.</summary>
        [ThreadStatic] internal static string LastRefusalText;

        /// <summary>The claims for this session; cleared for a new session (and once a contract runs, with MechClaimsResetEachContract).</summary>
        internal static MechClaims For(CampaignSessionHost host)
        {
            if (!ReferenceEquals(host, _host)) { Claims.Clear(); _host = host; }
            if (host != null && CoopCore.Settings.MechClaimsResetEachContract && host.ContractRunning && Claims.Count > 0)
            {
                Log.Info("contract started: " + Claims.Count + " Mech claim(s) cleared; either player may work on any Mech after it");
                Claims.Clear();
            }
            return Claims;
        }

        internal static string HostId(CampaignSessionHost host) => host == null ? null : HostIdProp?.GetValue(host, null) as string;

        /// <summary>Impersonate Player with nobody connected: the pretend Players 2-4 are in the session.</summary>
        static bool Impersonating(CampaignSessionHost host) => host != null && SimulatedGuest.Active(FixedLanceSplitPatch.ClientCount(host));

        /// <summary>
        /// Who the host's own Mech Bay clicks count as: the host, or the pretend player they're acting as while
        /// impersonating (COOP > OPTIONS > ACTING AS), so one player per Mech can be tried alone with up to four.
        /// </summary>
        internal static string Me(CampaignSessionHost host) =>
            Impersonating(host) && CyclePlayers.ActingPlayer >= 2 && CyclePlayers.ActingPlayer <= CyclePlayers.Count ? SimulatedGuest.IdOf(CyclePlayers.ActingPlayer) : HostId(host);

        /// <summary>The host's id stands for whoever the host is acting as (Me); any other id is itself.</summary>
        internal static string AsActing(CampaignSessionHost host, string id) =>
            string.Equals(id, HostId(host), StringComparison.Ordinal) ? Me(host) : id;

        /// <summary>Whether a player is still in the session (the host always is; the pretend Players 2-4 while impersonating).</summary>
        internal static Func<string, bool> Present(CampaignSessionHost host)
        {
            string hostId = HostId(host);
            bool pretend = Impersonating(host);
            return id => string.Equals(id, hostId, StringComparison.Ordinal) ||
                         (pretend && SimulatedGuest.PlayerOf(id) != 0) ||
                         FixedLanceSplitPatch.Clients(host).Any(s => s != null && string.Equals(s.PlayerID, id, StringComparison.Ordinal));
        }

        internal static string Blocker(CampaignSessionHost host, string mechGuid, string me) =>
            host == null || !CoopCore.Settings.OneEditorPerMech ? null : For(host).BlockerFor(mechGuid, me ?? "", Present(host));

        /// <summary>
        /// Why `me` may not change a Mech: it belongs to another seat (CheckOutSync.SeatRefusal), or, for a Mech no seat
        /// holds, someone else claimed it. Null if `me` may change it. A seat's own player is never held back by a claim.
        /// </summary>
        internal static string Refusal(CampaignSessionHost host, string mechGuid, string me, out string blockerName)
        {
            blockerName = null;
            if (host == null) return null;
            string seat = CheckOutSync.SeatRefusal(host, false, mechGuid, me);
            if (seat != null)
            {
                int owner = LanceSplit.Gear.SeatOf(false, mechGuid);
                blockerName = "Player " + owner;
                return seat;
            }
            if (LanceSplit.Gear.SeatOf(false, mechGuid) != 0 && CoopModes.OnForCurrentGame()) return null; // me is its seat's player (or the host of an empty seat)
            string claimant = Blocker(host, mechGuid, me);
            if (claimant == null) return null;
            blockerName = CoopMenu.NameOf(claimant);
            return ClaimedText(host, claimant);
        }

        /// <summary>Records that a player changed a Mech (host side only).</summary>
        internal static void Claim(CampaignSessionHost host, string mechGuid, string playerId, string what)
        {
            if (host == null || !CoopCore.Settings.OneEditorPerMech || string.IsNullOrEmpty(mechGuid) || string.IsNullOrEmpty(playerId)) return;
            MechClaims claims = For(host);
            bool had = claims.ClaimantOf(mechGuid) == playerId;
            if (claims.Claim(mechGuid, playerId, Present(host)) && !had)
                Log.Info("Mech " + mechGuid + " claimed by " + CoopMenu.NameOf(playerId) + " (" + what + "): the other player can't change it");
        }

        internal static void Release(CampaignSessionHost host, string mechGuid) => For(host).Release(mechGuid);

        internal static string ClaimedText(CampaignSessionHost host, string claimant) =>
            CoopRules.ClaimedText(CoopMenu.NameOf(claimant), CoopCore.Settings.MechClaimsResetEachContract);
    }

    /// <summary>UCU's "is someone else on this Mech?" check, for both players' Mech Bay actions: also true for a claim.</summary>
    [HarmonyPatch]
    internal static class MechClaimHeldPatch
    {
        static MethodBase TargetMethod() => AccessTools.Method(AccessTools.TypeByName("BattleTech.Network.Server.CampaignMechLabHost"), "HeldByOther");

        static void Postfix(CampaignSessionHost host, string guid, string me, ref string __result)
        {
            MechClaimStore.LastRefusalWasClaim = false;
            MechClaimStore.LastRefusalText = null;
            if (__result != null) return; // UCU's own lock: someone has it open in the Mech Lab
            try
            {
                string text = MechClaimStore.Refusal(host, guid, MechClaimStore.AsActing(host, me), out string blocker);
                if (text == null) return;
                __result = blocker;
                MechClaimStore.LastRefusalWasClaim = true;
                MechClaimStore.LastRefusalText = text;
            }
            catch (Exception e)
            {
                Log.Error("Mech claim check failed; UCU's own check stands", e);
            }
        }
    }

    /// <summary>Opening a Mech in the Mech Lab (either player): a claimed Mech opens read-only, saying who has it.</summary>
    [HarmonyPatch]
    internal static class MechClaimLabPatch
    {
        static MethodBase TargetMethod() => AccessTools.Method(AccessTools.TypeByName("BattleTech.Network.Server.CampaignMechLabHost"), "TryLock");

        static void Prefix() { MechClaimStore.LastRefusalWasClaim = false; MechClaimStore.LastRefusalText = null; }

        static void Postfix(CampaignSessionHost host, string holder, string guid, ref string reason, bool __result)
        {
            if (__result || !MechClaimStore.LastRefusalWasClaim) return;
            try { reason = MechClaimStore.LastRefusalText ?? MechClaimStore.Refusal(host, guid, MechClaimStore.AsActing(host, holder), out _) ?? reason; }
            catch (Exception e) { Log.Error("could not word a Mech claim refusal", e); }
        }
    }

    /// <summary>The guest's repair, scrap and store requests: refused for a Mech the host has claimed, saying why.</summary>
    [HarmonyPatch]
    internal static class MechClaimGuestRequestPatch
    {
        static MethodBase TargetMethod() => AccessTools.Method(AccessTools.TypeByName("BattleTech.Network.Server.CampaignMechBayRequests"), "FindMechAt");

        static void Prefix() { MechClaimStore.LastRefusalWasClaim = false; MechClaimStore.LastRefusalText = null; }

        static void Postfix(CampaignSessionHost host, string guid, string sender, ref string reason, bool __result)
        {
            if (__result || !MechClaimStore.LastRefusalWasClaim) return;
            try { reason = MechClaimStore.LastRefusalText ?? MechClaimStore.Refusal(host, guid, sender, out _) ?? reason; }
            catch (Exception e) { Log.Error("could not word a Mech claim refusal", e); }
        }
    }

    /// <summary>
    /// The host's own repair, scrap, store and bay moves (UCU asks RefuseHostAction first): refused for a Mech the guest
    /// has claimed, with a popup saying who has it. UCU's own lock (guest in the Mech Lab now) is handled by UCU as before.
    /// </summary>
    [HarmonyPatch]
    internal static class MechClaimHostActionPatch
    {
        static MethodBase TargetMethod() => AccessTools.Method(AccessTools.TypeByName("BattleTech.Network.Server.CampaignMechLabHost"), "RefuseHostAction");

        static bool Prefix(MechDef mech, string action, ref bool __result)
        {
            try
            {
                CampaignSessionHost host = CampaignSessionHost.Active;
                if (host == null || mech == null) return true;
                string text = MechClaimStore.Refusal(host, mech.GUID, MechClaimStore.Me(host), out string blocker);
                if (text == null) return true;
                CoopHelp.Show("MECH CHECKED OUT", text);
                Log.Info("host's " + action + " refused on Mech " + mech.GUID + ": " + blocker + " has it");
                __result = true;
                return false;
            }
            catch (Exception e)
            {
                Log.Error("Mech claim check failed for the host; UCU's own check stands", e);
                return true;
            }
        }
    }

    /// <summary>The guest's refit, carried out on the host: the guest claims that Mech.</summary>
    [HarmonyPatch]
    internal static class MechClaimGuestRefitPatch
    {
        static MethodBase TargetMethod() => AccessTools.Method(AccessTools.TypeByName("BattleTech.Network.Server.CampaignMechLabHost"), "Confirm");

        static void Postfix(CampaignSessionHost host, string sender, string[] f, bool __result)
        {
            if (!__result || f == null || f.Length == 0) return;
            try { MechClaimStore.Claim(host, f[0], sender, "refit"); }
            catch (Exception e) { Log.Error("could not record the guest's refit claim", e); }
        }
    }

    /// <summary>The guest's repair, carried out on the host: the guest claims that Mech.</summary>
    [HarmonyPatch]
    internal static class MechClaimGuestRepairPatch
    {
        static MethodBase TargetMethod() => AccessTools.Method(AccessTools.TypeByName("BattleTech.Network.Server.CampaignMechBayRequests"), "Repair");

        static void Postfix(CampaignSessionHost host, string sender, string guid, bool __result)
        {
            if (!__result) return;
            try { MechClaimStore.Claim(host, guid, sender, "repair"); }
            catch (Exception e) { Log.Error("could not record the guest's repair claim", e); }
        }
    }

    /// <summary>The host confirms a refit in the Mech Lab: the host claims that Mech. MechBayPanel is a Unity type, so it is reached by name.</summary>
    [HarmonyPatch]
    internal static class MechClaimHostRefitPatch
    {
        static MethodBase TargetMethod() => AccessTools.Method(AccessTools.TypeByName("BattleTech.UI.MechBayPanel"), "OnMechLabComplete");

        static void Prefix(object __instance, object entries)
        {
            if (entries == null || CampaignPermissions.IsClient) return;
            try
            {
                CampaignSessionHost host = CampaignSessionHost.Active;
                if (host == null) return;
                object selected = AccessTools.Field(__instance.GetType(), "selectedMech")?.GetValue(__instance);
                var mech = selected == null ? null : AccessTools.Property(selected.GetType(), "MechDef")?.GetValue(selected, null) as MechDef;
                if (mech != null) MechClaimStore.Claim(host, mech.GUID, MechClaimStore.Me(host), "refit");
            }
            catch (Exception e) { Log.Error("could not record the host's refit claim", e); }
        }
    }

    /// <summary>The host accepts a Mech repair in the Mech Bay: the host claims that Mech.</summary>
    [HarmonyPatch]
    internal static class MechClaimHostRepairPatch
    {
        static MethodBase TargetMethod() => AccessTools.Method(AccessTools.TypeByName("BattleTech.UI.MechBayPanel"), "OnRepairAllAccepted");

        static void Prefix(object __instance)
        {
            if (CampaignPermissions.IsClient) return;
            try
            {
                CampaignSessionHost host = CampaignSessionHost.Active;
                if (host == null) return;
                Type t = __instance.GetType();
                if (AccessTools.Field(t, "pendingWorkOrder")?.GetValue(__instance) == null) return;
                string guid = AccessTools.Field(t, "cmp11RepairMechGuid")?.GetValue(__instance) as string;
                MechClaimStore.Claim(host, guid, MechClaimStore.Me(host), "repair");
            }
            catch (Exception e) { Log.Error("could not record the host's repair claim", e); }
        }
    }
}

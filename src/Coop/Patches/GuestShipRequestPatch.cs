using System;
using System.Collections.Generic;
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
    /// The ship actions UCU keeps for the host because it has no guest request for them: the Captain's Quarters
    /// spending level, faction alliances (form, break) and the company's heraldry (name, crest, colours). With
    /// GuestFullAccess the guest's buttons work: the guest's game sends a request (UCU's request channel, kind
    /// CoopRules.ShipRequestKind), the host's game carries it out exactly as for the host, and UCU's next ship snapshot
    /// brings the result to the guest. The guest needs UCU's FullControl grant, which GuestAccessPatch gives. A host
    /// without the mod refuses the request ("unknown request kind"), so nothing changes on either side.
    /// Also: the ship's exit menu works for the guest (UCU disabled every button there, even Quit), Save and Quit
    /// saves into the guest's own folder (GuestCanSave), and the guest may load a save: UCU's own "LEAVE CAMPAIGN"
    /// confirmation runs first, then the save loads on the guest's game alone (the host keeps playing).
    /// </summary>
    internal static class GuestShip
    {
        static readonly MethodInfo BeginScope = AccessTools.Method(typeof(CampaignSessionHost), "BeginRequestScope");
        static readonly MethodInfo EndScope = AccessTools.Method(typeof(CampaignSessionHost), "EndRequestScope");
        static readonly MethodInfo Accept = AccessTools.Method(typeof(CampaignSessionHost), "AcceptRequest");
        static readonly MethodInfo Refuse = AccessTools.Method(typeof(CampaignSessionHost), "RefuseRequest");
        static readonly MethodInfo MarkDirty = AccessTools.Method(typeof(CampaignSessionHost), "MarkRequestDirty");
        static readonly MethodInfo RosterClient = AccessTools.Method(typeof(CampaignSessionHost), "TryGetRosterClient");
        static readonly PropertyInfo ServerProp = AccessTools.Property(typeof(CampaignSessionHost), "Server");
        static readonly MethodInfo GateButton = AccessTools.Method(typeof(CampaignPermissions), "GateButton");

        /// <summary>On the guest, with the full grant on: ship requests replace UCU's host-only refusals.</summary>
        internal static bool GuestSends => CoopCore.Settings.GuestFullAccess && CampaignPermissions.IsClient;

        /// <summary>Guest: sends a ship request to the host. The host's refusal (if any) shows as UCU's refusal popup.</summary>
        internal static void Send(string title, string op, params string[] fields)
        {
            string args = CoopRules.EncodeShipRequest(op, fields);
            bool sent = CampaignRequestClient.Begin(CoopRules.ShipRequestKind, args, title, (ok, text) =>
                Log.Info("ship request " + op + (ok ? " done by the host" : " refused by the host: " + text)));
            Log.Info("ship request " + op + (sent ? " sent" : " not sent (not connected)"));
        }

        /// <summary>Re-gates a ship button UCU gated as host-only, so it follows the guest's FullControl grant instead.</summary>
        internal static void Regate(object instance, string buttonField)
        {
            if (!CoopCore.Settings.GuestFullAccess || instance == null || GateButton == null) return;
            object button = AccessTools.Field(instance.GetType(), buttonField)?.GetValue(instance);
            if (button != null) GateButton.Invoke(null, new object[] { button, CampaignPermission.FullControl });
        }

        /// <summary>Host: UCU's request router hands the mod its own kind; everything else goes on to UCU.</summary>
        internal static bool HandleOnHost(object server, object sender, string payload)
        {
            string[] parts = payload == null ? null : payload.Split('|');
            if (parts == null || parts.Length != 4 || parts[0] != "cmp5q" || parts[2] != CoopRules.ShipRequestKind) return false;
            CampaignSessionHost host = CampaignSessionHost.Active;
            if (host == null || !ReferenceEquals(ServerProp?.GetValue(host, null), server)) return true;
            object[] rosterArgs = { sender, null, null };
            bool onRoster = (bool)RosterClient.Invoke(host, rosterArgs);
            var session = rosterArgs[1] as NetworkSession;
            string id = parts[1];
            if (!onRoster) { Refuse.Invoke(host, new object[] { session, id, "sender is not on the campaign roster" }); return true; }
            if (!CoopRules.MayUseShipRequests((int)(CampaignPermission)rosterArgs[2]))
            {
                Refuse.Invoke(host, new object[] { session, id, "The host has not given you full control." });
                return true;
            }

            bool ok;
            string reason;
            BeginScope.Invoke(host, null);
            try { ok = Apply(session?.PlayerID, parts[3], out reason); }
            catch (Exception e) { Log.Error("ship request failed on the host", e); ok = false; reason = "The host could not complete that request."; }
            finally { EndScope.Invoke(host, null); }
            if (!ok) { Refuse.Invoke(host, new object[] { session, id, reason }); return true; }
            Accept.Invoke(host, new object[] { session, id, "ccoop;ship;" + parts[3] });
            MarkDirty.Invoke(host, new object[] { "ccoop" }); // UCU sends the guest a fresh ship snapshot
            return true;
        }

        /// <summary>Host: carries out one guest ship request on the host's campaign, as the host's own button would.</summary>
        static bool Apply(string playerId, string args, out string reason)
        {
            reason = "";
            SimGameState sim = UnityGameInstance.BattleTechGame?.Simulation;
            if (sim == null || UnityGameInstance.BattleTechGame.Combat != null) { reason = "The host is not on the ship."; return false; }
            if (!CoopRules.TryDecodeShipRequest(args, out string op, out string[] f)) { reason = "malformed request"; return false; }
            string who = CoopMenu.NameOf(playerId);
            switch (op)
            {
                case "expenditure":
                    if (f.Length < 1 || !int.TryParse(f[0], out int level) || !Enum.IsDefined(typeof(EconomyScale), level)) { reason = "malformed request"; return false; }
                    sim.SetExpenditureLevel((EconomyScale)level, updateMorale: true);
                    Log.Info(who + " set the spending level to " + (EconomyScale)level);
                    return true;

                case "ally":
                {
                    FactionValue faction = f.Length < 2 ? null : FactionEnumeration.GetFactionByName(f[1]);
                    if (faction == null || !faction.CanAlly) { reason = "That faction can't be allied."; return false; }
                    if (f[0] == "form")
                    {
                        if (!sim.IsFactionAlly(faction) && !sim.AddAllyFaction(faction)) { reason = "The company can't ally with " + faction.Name + " yet."; return false; }
                    }
                    else if (f[0] == "break")
                    {
                        if (sim.IsFactionAlly(faction)) sim.RemoveAllyFaction(faction);
                    }
                    else { reason = "malformed request"; return false; }
                    Log.Info(who + (f[0] == "form" ? " formed an alliance with " : " broke the alliance with ") + faction.Name);
                    return true;
                }

                case "heraldry":
                {
                    if (f.Length < 5 || string.IsNullOrEmpty(f[0])) { reason = "The company needs a name."; return false; }
                    HeraldryDef old = sim.Player1sMercUnitHeraldryDef;
                    DescriptionDef d = old.Description;
                    var def = new HeraldryDef(new DescriptionDef("customHeraldry_" + f[0], f[0], d.Details, d.Icon, 0, 0f, false, "", "", d.UIName), f[1], f[2], f[3], f[4]);
                    def.DataManager = sim.DataManager;
                    def.Refresh();
                    sim.Player1sMercUnitHeraldryDef = def;
                    Action refresh = () =>
                    {
                        try
                        {
                            sim.RoomManager?.SetHeaderCompanyName(def.Description.Name);
                            sim.RoomManager?.SetHeaderCompanyCrest(def.textureLogoID);
                            sim.CameraController?.SetColors(def);
                        }
                        catch (Exception e) { Log.Error("heraldry: could not refresh the host's view", e); }
                    };
                    // HeraldryDef.RequestResources is internal: by reflection, as the game's own Captain's Quarters calls it.
                    MethodInfo request = AccessTools.Method(typeof(HeraldryDef), "RequestResources");
                    if (request != null) request.Invoke(def, new object[] { sim.DataManager, refresh });
                    else refresh();
                    Log.Info(who + " changed the company heraldry: " + f[0]);
                    return true;
                }

                case "pilot-out":
                case "pilot-in":
                    return PilotCheckout.Request(playerId, op, f, out reason);

                case "gear":
                {
                    // f: kind ("m" Mech / "p" MechWarrior), seat (0-4), id. The asker may only take unowned for their own seat or give back their own.
                    if (f.Length < 3 || (f[0] != "m" && f[0] != "p") || !int.TryParse(f[1], out int seat) || string.IsNullOrEmpty(f[2])) { reason = "malformed request"; return false; }
                    bool pilot = f[0] == "p";
                    int current = LanceSplit.Gear.SeatOf(pilot, f[2]);
                    int mine = Seats.Book.SeatOf(playerId);
                    if (!SeatGear.MayGive(false, mine, current, seat))
                    {
                        reason = current != 0 && current != mine ? "P" + current + " has that one. Ask the host to move it." : "Only the host can give it to another seat.";
                        return false;
                    }
                    LanceSplit.Gear.Give(pilot, f[2], seat);
                    Log.Info(who + (seat == 0 ? " gave back " : " took for Player " + seat + ": ") + (pilot ? "MechWarrior " : "Mech ") + f[2]);
                    CoopMenu.AfterGear();
                    return true;
                }

                case "colour":
                {
                    // f: the palette colour the asker wants for their own seat.
                    int mine = Seats.Book.SeatOf(playerId);
                    if (f.Length < 1 || !int.TryParse(f[0], out int colour) || mine < 1) { reason = "malformed request"; return false; }
                    if (CoopMenu.SetSeatColour(mine, colour, who)) return true;
                    reason = "Another player has that colour.";
                    return false;
                }

                case "repairall":
                {
                    int n = RepairAll.Apply(sim);
                    Log.Info(who + " used REPAIR ALL: " + n + " Mechs repaired");
                    return true;
                }
            }
            reason = "The host's mod doesn't know that request.";
            return false;
        }

        /// <summary>UCU disables every ship button whose handler is in this table and host-only for the guest.</summary>
        internal static void OpenHostOnlyButtons()
        {
            if (!CoopCore.Settings.GuestFullAccess) return;
            try
            {
                var table = AccessTools.Field(typeof(CampaignPermissions), "ButtonMethodFlags")?.GetValue(null) as Dictionary<string, CampaignPermission>;
                if (table == null) { Log.Info("UCU's ship button table not found; host-only ship buttons stay off for the guest"); return; }
                table["HeraldryCreatorPanel|OnSaveClicked"] = CampaignPermission.FullControl;
                table["SGCaptainsQuartersStatusScreen|OnExpenditureLevelConfirmed"] = CampaignPermission.FullControl;
                table["SGFactionReputationWidget|OnFormAlliance"] = CampaignPermission.FullControl;
                table["SGFactionReputationWidget|OnBreakAlliance"] = CampaignPermission.FullControl;
                table.Remove("SimGameExitMenu_Placeholder|ReceiveButtonPress"); // Quit, Cancel, Save and Quit, Load
                table.Remove("SGLoadSavedGameScreen|BeginLoad"); // the guest leaves the session first (GuestLoadPatch)
                Log.Info("guest: spending level, alliances, heraldry, the ship's exit menu and loading saves opened");
            }
            catch (Exception e)
            {
                Log.Error("could not open the host-only ship buttons for the guest", e);
            }
        }
    }

    /// <summary>Host: takes the mod's ship requests out of UCU's request router.</summary>
    [HarmonyPatch(typeof(CampaignRequestRouter), nameof(CampaignRequestRouter.Handle))]
    internal static class GuestShipRequestRouterPatch
    {
        static bool Prefix(object server, object sender, string payload, ref bool __result)
        {
            try
            {
                if (!GuestShip.HandleOnHost(server, sender, payload)) return true;
                __result = true;
                return false;
            }
            catch (Exception e)
            {
                Log.Error("ship request handling failed; UCU handles it", e);
                return true;
            }
        }
    }

    /// <summary>Guest: Captain's Quarters spending level, sent to the host.</summary>
    [HarmonyPatch]
    internal static class GuestExpenditurePatch
    {
        static MethodBase TargetMethod() => AccessTools.Method(AccessTools.TypeByName("BattleTech.UI.SGCaptainsQuartersStatusScreen"), "OnExpenditureLevelConfirmed");

        static bool Prefix(object __instance)
        {
            if (!GuestShip.GuestSends) return true;
            try
            {
                Type t = __instance.GetType();
                var level = (EconomyScale)AccessTools.Field(t, "selectedExpenditureLevel").GetValue(__instance);
                GuestShip.Send("SPENDING NOT CHANGED", "expenditure", ((int)level).ToString());
                AccessTools.Method(t, "Dismiss").Invoke(__instance, null);
                return false;
            }
            catch (Exception e) { Log.Error("could not send the spending level to the host", e); return true; }
        }
    }

    /// <summary>Guest: the Captain's Quarters accept button follows the guest's FullControl grant, not "host only".</summary>
    [HarmonyPatch]
    internal static class GuestExpenditureButtonPatch
    {
        static MethodBase TargetMethod() => AccessTools.Method(AccessTools.TypeByName("BattleTech.UI.SGCaptainsQuartersStatusScreen"), "Init");

        static void Postfix(object __instance)
        {
            if (!GuestShip.GuestSends) return;
            try { GuestShip.Regate(__instance, "AcceptButton"); }
            catch (Exception e) { Log.Error("could not open the spending button for the guest", e); }
        }
    }

    /// <summary>Guest: forming an alliance, sent to the host.</summary>
    [HarmonyPatch]
    internal static class GuestFormAlliancePatch
    {
        static MethodBase TargetMethod() => AccessTools.Method(AccessTools.TypeByName("BattleTech.UI.SGFactionReputationWidget"), "OnFormAlliance");

        static bool Prefix(object __instance) => GuestAlliance.Send(__instance, "form");
    }

    /// <summary>Guest: breaking an alliance, sent to the host.</summary>
    [HarmonyPatch]
    internal static class GuestBreakAlliancePatch
    {
        static MethodBase TargetMethod() => AccessTools.Method(AccessTools.TypeByName("BattleTech.UI.SGFactionReputationWidget"), "OnBreakAlliance");

        static bool Prefix(object __instance) => GuestAlliance.Send(__instance, "break");
    }

    internal static class GuestAlliance
    {
        /// <summary>Returns whether UCU's own handler should run (false: the request went to the host).</summary>
        internal static bool Send(object widget, string what)
        {
            if (!GuestShip.GuestSends) return true;
            try
            {
                var faction = AccessTools.Field(widget.GetType(), "CurrentFaction").GetValue(widget) as FactionValue;
                if (faction == null) return true;
                GuestShip.Send("ALLIANCE NOT CHANGED", "ally", what, faction.Name);
                return false;
            }
            catch (Exception e) { Log.Error("could not send the alliance to the host", e); return true; }
        }
    }

    /// <summary>Guest: the alliance buttons follow the guest's FullControl grant, not "host only".</summary>
    [HarmonyPatch]
    internal static class GuestAllianceButtonsPatch
    {
        static MethodBase TargetMethod() => AccessTools.Method(AccessTools.TypeByName("BattleTech.UI.SGFactionReputationWidget"), "Init");

        static void Postfix(object __instance)
        {
            if (!GuestShip.GuestSends) return;
            try
            {
                GuestShip.Regate(__instance, "MakeAllianceButton");
                GuestShip.Regate(__instance, "BreakAllianceButton");
            }
            catch (Exception e) { Log.Error("could not open the alliance buttons for the guest", e); }
        }
    }

    /// <summary>Guest: new company heraldry (name, crest, colours), sent to the host; the screen closes as usual.</summary>
    [HarmonyPatch]
    internal static class GuestHeraldryPatch
    {
        static MethodBase TargetMethod() => AccessTools.Method(AccessTools.TypeByName("BattleTech.UI.SGRoomController_CptQuarters"), "OnHeraldryClosed");

        static void Prefix(ref HeraldryDef newHeraldryDef)
        {
            if (!GuestShip.GuestSends || newHeraldryDef == null) return;
            try
            {
                SimGameState sim = UnityGameInstance.BattleTechGame?.Simulation;
                if (sim == null || newHeraldryDef == sim.Player1sMercUnitHeraldryDef) return;
                HeraldryDef d = newHeraldryDef;
                GuestShip.Send("HERALDRY NOT CHANGED", "heraldry", d.Description?.Name, d.textureLogoID, d.primaryMechColorID, d.secondaryMechColorID, d.tertiaryMechColorID);
                newHeraldryDef = null; // the host's game changes it; UCU's refusal popup is skipped
            }
            catch (Exception e) { Log.Error("could not send the heraldry to the host", e); }
        }
    }

    /// <summary>
    /// Guest: the ship's exit menu. Save and Quit saves into the guest's own folder (GuestCanSave); Load opens the load
    /// screen (loading itself asks to leave the session first: GuestLoadPatch).
    /// </summary>
    [HarmonyPatch(typeof(CampaignPermissions), nameof(CampaignPermissions.Allow))]
    internal static class GuestSaveAndQuitPatch
    {
        static void Postfix(string site, ref bool __result)
        {
            if (__result || !CampaignPermissions.IsClient) return;
            if (site == "SimGameExitMenu.Save_And_Quit" && CoopCore.Settings.GuestCanSave) __result = true;
            else if (site == "SimGameExitMenu.Load_Campaign" && CoopCore.Settings.GuestFullAccess) __result = true;
        }
    }

    /// <summary>
    /// Guest: loading a save. A save loads on the guest's game alone, so the guest first confirms leaving the host's
    /// campaign with UCU's own LEAVE CAMPAIGN popup (CampaignMultiplayerPanel.ConfirmLeave: leave, reset the network),
    /// then the save loads as for any single player. Cancel keeps them in the session. SGLoadSavedGameScreen is a Unity
    /// type, so it is reached by name.
    /// </summary>
    [HarmonyPatch]
    internal static class GuestLoadPatch
    {
        static MethodBase TargetMethod() => AccessTools.Method(AccessTools.TypeByName("BattleTech.UI.SGLoadSavedGameScreen"), "BeginLoad");

        static bool Prefix(object __instance, object slot)
        {
            if (!CoopCore.Settings.GuestFullAccess || !CampaignPermissions.IsClient || slot == null) return true;
            try
            {
                MethodInfo beginLoad = AccessTools.Method(__instance.GetType(), "BeginLoad");
                BattleTech.UI.CampaignMultiplayerPanel.ConfirmLeave(() =>
                {
                    try
                    {
                        Log.Info("guest left the host's campaign to load a save");
                        beginLoad.Invoke(__instance, new[] { slot }); // no longer a guest: UCU loads it as usual
                    }
                    catch (Exception e) { Log.Error("could not load the save after leaving the session", e); }
                });
                return false;
            }
            catch (Exception e)
            {
                Log.Error("could not offer to leave the session to load a save; UCU's refusal stands", e);
                return true;
            }
        }
    }
}

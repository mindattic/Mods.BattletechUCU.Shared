using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
using NUnit.Framework;

/// <summary>
/// Steam "Invite to Game", step by step, checked against UCU's own code (Assembly-CSharp.dll), plus every UCU member the
/// v1.4 code reaches by name (reflection). Each step names what the mod relies on, so a UCU update that changes it fails
/// here with that step's text instead of silently breaking invites in the game.
///
/// The flow (host = H, friend = F; both run the mod):
///  1. H loads a save (or sits at the main menu): a friends-only Steam lobby opens and Steam rich presence "connect"
///     points to it, which is what Steam's "Invite to Game" sends.
///  2. F accepts: F's game joins the lobby, reads H's SteamID ("ucu_host"), opens Join Campaign and probes H.
///  3. H's join gate raises RequestArrived; the mod accepts it (unless banned).
///  4. F connects: OnClientConnected; H gets "F has connected"; F is in H's roster (GetRoster) as connected.
///  5. If H wasn't hosting yet (main menu), F's probe times out after 5 s; the mod retries until H hosts.
/// </summary>
[TestFixture]
public class InviteFlowTests
{
    [SetUp]
    public void NeedsGameFiles()
    {
        if (GameFiles.Missing != null) Assert.Ignore(GameFiles.Missing);
    }

    static readonly Lazy<(ModuleDefinition mod, ModuleDefinition game)> Modules = new Lazy<(ModuleDefinition, ModuleDefinition)>(() =>
        (ModuleDefinition.ReadModule(GameFiles.ModDll), ModuleDefinition.ReadModule(GameFiles.GameDll)));

    static ModuleDefinition Game => Modules.Value.game;
    static ModuleDefinition Mod => Modules.Value.mod;

    static TypeDefinition T(string name) => Game.GetType(name) ?? throw new AssertionException("UCU has no type " + name);

    static MethodDefinition M(string type, string method, int? parameters = null)
    {
        var found = T(type).Methods.Where(m => m.Name == method && (parameters == null || m.Parameters.Count == parameters)).ToList();
        Assert.That(found.Count, Is.EqualTo(1), type + "." + method + (parameters == null ? "" : "/" + parameters) + " should exist once in UCU");
        return found[0];
    }

    static IEnumerable<Instruction> Body(MethodDefinition m) => m.HasBody ? m.Body.Instructions : Enumerable.Empty<Instruction>();

    /// <summary>The method's own IL and that of the lambdas it creates (compiler-generated methods it loads with ldftn).</summary>
    static IEnumerable<Instruction> Deep(MethodDefinition m, int depth = 3)
    {
        foreach (Instruction i in Body(m))
        {
            yield return i;
            if (depth > 0 && (i.OpCode == OpCodes.Ldftn || i.OpCode == OpCodes.Call || i.OpCode == OpCodes.Callvirt) && i.Operand is MethodReference r
                && r.Name.Contains("<") && r.Resolve() is MethodDefinition inner)
                foreach (Instruction j in Deep(inner, depth - 1)) yield return j;
        }
    }

    static bool Calls(MethodDefinition m, string name, string declaringType = null) =>
        Deep(m).Any(i => i.Operand is MethodReference r && r.Name == name && (declaringType == null || r.DeclaringType.Name == declaringType));

    static bool Loads(MethodDefinition m, string text) => Deep(m).Any(i => i.OpCode == OpCodes.Ldstr && (string)i.Operand == text);

    static bool Touches(MethodDefinition m, string field) => Deep(m).Any(i => i.Operand is FieldReference f && f.Name == field);

    const string Lobby = "BattleTech.Network.SteamLobby";
    const string Host = "BattleTech.Network.Server.CampaignSessionHost";
    const string Browser = "BattleTech.UI.GameBrowser";

    [Test]
    public void Step1_HostingOpensAFriendsOnlySteamLobbyThatInviteToGamePointsAt()
    {
        MethodDefinition open = M(Host, "OpenInternal");
        Assert.That(Calls(open, "HostOpened", "SteamLobby"), "every co-op session (the mod's auto-host too) opens UCU's Steam lobby");
        Assert.That(T(Host).Methods.Any(m => Calls(m, "HostClosed", "SteamLobby")), "closing the session closes the lobby");

        MethodDefinition created = M(Lobby, "HandleLobbyCreated");
        Assert.That(Calls(created, "SetRichPresence") && Loads(created, "connect"), "the lobby is put in Steam rich presence \"connect\": what Invite to Game sends");
        Assert.That(Deep(created).Any(i => i.OpCode == OpCodes.Ldstr && ((string)i.Operand).StartsWith("+connect_lobby")), "the connect string is +connect_lobby <id>");
        Assert.That(Loads(created, "ucu_host"), "the lobby carries the host's SteamID for the friend's game");

        MethodDefinition hostOpened = M(Lobby, "HostOpened", 1);
        Assert.That(Touches(hostOpened, "_hostWanted"), "HostOpened opens one lobby only (the main-menu lobby is kept when the session opens)");
        Assert.That(Calls(M(Lobby, "OpenInviteDialog", 0), "ActivateGameOverlayInviteDialog"), "INVITE FRIEND opens Steam's own invite list for the lobby");
    }

    [Test]
    public void Step2_TheFriendsGameJoinsTheLobbyThenProbesTheHost()
    {
        Assert.That(Calls(M(Lobby, "OnPresenceJoinRequested"), "RequestJoin"), "accepting an invite (rich presence) asks to join");
        Assert.That(Calls(M(Lobby, "OnLobbyJoinRequested"), "RequestJoin"), "accepting an invite (lobby) asks to join");

        MethodDefinition request = M(Lobby, "RequestJoin");
        Assert.That(Calls(request, "get_Active", "CampaignSessionHost"), "a friend who is hosting can't accept: they must be at the main menu");
        Assert.That(Calls(request, "get_IsClient"), "a friend already in a session can't accept (the mod's InviteWhileHostingPatch tells them so)");
        Assert.That(request.Parameters.Select(p => p.Name), Is.EqualTo(new[] { "lobbyText", "source" }));
        Assert.That(Touches(request, "_hostWanted") || Touches(request, "_hostLobby"), Is.False,
            "an open lobby (the mod's main-menu lobby on the friend's PC) must not stop the friend accepting");

        MethodDefinition entered = M(Lobby, "HandleLobbyEntered");
        Assert.That(Loads(entered, "ucu_host") && Touches(entered, "_pendingHost"), "the friend's game reads the host's SteamID and queues the join");

        MethodDefinition pump = M(Lobby, "PumpJoin");
        Assert.That(Calls(pump, "ProbeSteamHost") && Touches(pump, "_pendingHost"), "the queued host is probed (the mod retries by queueing it again)");
        Assert.That(Calls(pump, "EnterCampaignMode"), "from the main menu the friend's game opens Join Campaign by itself");
        Assert.That(Calls(M(Lobby, "Update", 0), "PumpJoin"), "PumpJoin runs every frame");
    }

    [Test]
    public void Step3_TheHostsJoinGateAsksAndTheModAccepts()
    {
        Assert.That(Calls(M(Host, "OpenInternal"), "add_RequestArrived"), "join requests reach CampaignSessionHost.OnRequestArrived");
        MethodDefinition arrived = M(Host, "OnRequestArrived");
        Assert.That(arrived.Parameters.Single().ParameterType.Name, Is.EqualTo("PendingJoin"));
        MethodDefinition accept = M("BattleTech.Network.Server.CampaignJoinGate", "Accept", 1);
        Assert.That(accept.IsPublic && accept.ReturnType.FullName == "System.Boolean");
        Assert.That(M("BattleTech.Network.Server.CampaignSidecar", "Banned", 1).IsPublic, "banned players stay out");
        TypeDefinition pending = T("BattleTech.Network.Server.CampaignJoinGate/PendingJoin");
        Assert.That(pending.Properties.Select(p => p.Name), Does.Contain("PlayerID").And.Contain("PlayerHandle"));
        Assert.That(Calls(accept, "set_Approved"), "Accept approves the waiting request");
    }

    [Test]
    public void Step4_TheConnectedFriendIsAnnouncedAndListed()
    {
        MethodDefinition connected = M(Host, "OnClientConnected");
        Assert.That(connected.IsStatic && connected.IsPublic && connected.Parameters.Single().Name == "session");

        MethodDefinition roster = M(Host, "GetRoster", 0);
        Assert.That(roster.IsPublic && roster.ReturnType.FullName == "BattleTech.Network.Server.CampaignRosterEntry[]");
        Assert.That(Calls(roster, "get_IsHost"), "UCU's roster leaves the host out: the menu adds them (CoopRules.SessionPlayers)");
        Assert.That(Calls(roster, "get_Players"), "UCU's roster also lists players who left: the menu shows only connected ones");
        TypeDefinition entry = T("BattleTech.Network.Server.CampaignRosterEntry");
        Assert.That(entry.Properties.Select(p => p.Name), Is.SupersetOf(new[] { "playerId", "handle", "connected" }));

        Assert.That(M("BattleTech.Network.Client.CampaignSessionClient", "get_Roster").IsStatic, "the guest's menu lists players from CampaignSessionClient.Roster");
        Assert.That(M(Host, "CMP11NameOf", 1).ReturnType.FullName, Is.EqualTo("System.String"), "players are named the way UCU names them");
    }

    [Test]
    public void Step5_AFriendInvitedFromTheMainMenuWaitsForTheHost()
    {
        MethodDefinition probe = M(Browser, "ProbeSteamHost", 1);
        Assert.That(probe.ReturnType.FullName, Is.EqualTo("System.Boolean"));
        Assert.That(probe.Parameters.Single().Name, Is.EqualTo("steamId"));
        MethodDefinition start = M(Browser, "StartProbe");
        Assert.That(Deep(start).Any(i => i.OpCode == OpCodes.Ldftn && i.Operand is MethodReference r && r.Name == "OnProbeTimeout"),
            "a probe that gets no answer ends in OnProbeTimeout, which the mod turns into a retry");
        MethodDefinition timeout = M(Browser, "OnProbeTimeout", 0);
        Assert.That(Touches(timeout, "_probeSteamTarget") && Touches(timeout, "_probePort") && Touches(timeout, "_probeAddresses"),
            "the mod clears the same probe state UCU clears");
        Assert.That(M("BattleTech.Network.Client.CampaignSessionClient", "Attach", 1).IsStatic, "Attach is where the friend's session starts (the mod stops waiting there)");
    }

    [Test]
    public void Step6_AFriendCanJoinABattleTheHostStartedAlone()
    {
        const string Server = "BattleTech.Network.Server.BattleTechServerInstance";
        MethodDefinition source = M(Server, "HasCoopUnitMapSource", 0);
        Assert.That(Calls(source, "get_HasJoinedClients"), "UCU starts a co-op battle only with a guest connected: the mod's HostedBattleIsCoopPatch widens this");

        MethodDefinition accepted = M("BattleTech.Network.Client.NetworkGameInstance", "OnReportContractAccepted", 1);
        Assert.That(Calls(accepted, "HasCoopUnitMapSource") && Calls(accepted, "BeginCoopContract") && Calls(accepted, "set_IsCoopCombat"),
            "a launched contract becomes a co-op battle when HasCoopUnitMapSource says so");
        Assert.That(Calls(accepted, "SetContractRunning"), "and the contract is running (joins are then limited to its roster, which the Player 2 seat extends)");

        MethodDefinition begin = M(Server, "BeginCoopContract", 2);
        Assert.That(begin.Parameters[0].Name, Is.EqualTo("contract"));
        Assert.That(Calls(begin, "ResolveSlotOwners") && Calls(begin, "RecordLaunchSlots"), "slots go to the host when nobody else is connected");
        Assert.That(Calls(M(Host, "ResolveSlotOwners", 2), "get_PlayerID"), "an owner who isn't connected falls back to the host");

        Assert.That(Calls(M(Host, "PumpCoopRecord", 0), "get_IsCoopCombat"), "UCU writes the co-op record for any co-op battle (so later saves of it are co-op too)");

        MethodDefinition connect = M("BattleTech.Network.Server.Sessions.NetworkSessionManager", "GetOrCreateSession");
        Assert.That(Calls(connect, "get_IsCoopCombat") && Calls(connect, "set_CMP9Rejoined"),
            "a player connecting during a co-op battle is a rejoin: UCU sends them the battle");
        Assert.That(Calls(M(Host, "OnClientConnected", 1), "QueueRejoin"), "a rejoin during a running contract is queued (they get Mechs 3-4 at the next safe point)");
    }

    /// <summary>A guest's UCU drops a campaign-channel payload it doesn't know, so the mod's "ccoop|" messages are safe.</summary>
    [Test]
    public void TheGuestsUcuIgnoresMessagesItDoesNotKnow()
    {
        MethodDefinition handle = M("BattleTech.Network.Client.CampaignSessionClient", "HandleMessage", 2);
        Assert.That(handle.Parameters[1].Name, Is.EqualTo("message"));
        // Every UCU payload it acts on is matched by a prefix; none is "ccoop|".
        var prefixes = Body(handle).Where(i => i.OpCode == OpCodes.Ldstr).Select(i => (string)i.Operand).ToList();
        Assert.That(prefixes, Has.Some.StartsWith("cmp"));
        Assert.That(prefixes.Any(p => p.StartsWith("ccoop", StringComparison.Ordinal)), Is.False);
        // What's left is decoded as a tick or snapshot, which refuses text it can't parse.
        Assert.That(Calls(handle, "Decode", "CampaignTickNetworkMessage") && Calls(handle, "Decode", "CampaignSnapshotNetworkMessage"));
    }

    /// <summary>Everything v1.4 reaches by name (Unity-typed or private), with the types the mod assumes.</summary>
    [Test]
    public void EveryMemberTheMenuAndInviteUseByNameExists()
    {
        var problems = new List<string>();
        void Field(string type, string name, string fieldType, bool isStatic = false)
        {
            FieldDefinition f = null;
            for (TypeDefinition t = Game.GetType(type); t != null && f == null; t = t.BaseType == null ? null : Game.GetType(t.BaseType.FullName)) f = t.Fields.SingleOrDefault(x => x.Name == name);
            if (f == null) problems.Add("field " + type + "." + name + " missing");
            else if (f.FieldType.FullName != fieldType) problems.Add("field " + type + "." + name + " is " + f.FieldType.FullName + ", expected " + fieldType);
            else if (f.IsStatic != isStatic) problems.Add("field " + type + "." + name + (isStatic ? " should be static" : " should not be static"));
        }
        void Method(string type, string name, params string[] parameterTypes)
        {
            TypeDefinition t = Game.GetType(type);
            if (t == null || !t.Methods.Any(m => m.Name == name && m.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(parameterTypes)))
                problems.Add("method " + type + "." + name + "(" + string.Join(", ", parameterTypes) + ") missing");
        }

        // Steam lobby (main-menu lobby, invite list, guest retry)
        Field(Lobby, "_pendingHost", "System.UInt64", isStatic: true);
        Method(Lobby, "HostOpened", "System.Int32");
        Method(Lobby, "HostClosed");
        Method(Lobby, "OpenInviteDialog");
        Method(Lobby, "get_HostLobbyReady");
        Method(Lobby, "get_Enabled");
        // COOP > PLAYERS > BLOCKED PLAYERS (UCU 2.4.4-5B: the block list's own window)
        Method("BattleTech.UI.MultiplayerSettingsModule", "Open");
        // COOP > PLAYERS > KICK / BAN (UCU's MULTIPLAYER panel calls the same, CampaignMultiplayerPanel.OnRowAction)
        Method("BattleTech.Network.Server.CampaignJoinGate", "Kick", "System.String");
        Method("BattleTech.Network.Server.CampaignJoinGate", "Ban", "System.String");
        // Join Campaign probe (guest retry)
        Field(Browser, "_probeSteamTarget", "System.String");
        Field(Browser, "_probePort", "System.Int32");
        Field(Browser, "_probeAddresses", "System.String[]");
        Method(Browser, "EnableCampaignDirect");
        Method(Browser, "ReleaseCampaignDirect");
        Method("BattleTech.UI.LoadingCurtain", "Hide", "System.Boolean");
        // Auto-host: what CampaignMultiplayerPanel.OpenSession does
        Method("BattleTech.Network.Server.GameServerConfigurationFactory", "Create", "System.String", "System.String", "BattleTech.Save.PlayerProfile");
        Method("BattleTech.Network.Server.GameServerConfigurationFactory", "SetLocalOnly", "System.Boolean");
        Method("BattleTech.Network.Server.GameServerConfigurationFactory", "SetMaxPlayers", "System.Int32");
        Method("BattleTech.Network.Server.GameServerConfigurationFactory", "SetJoinGate", "System.Boolean");
        Method("BattleTech.Network.Server.GameServerConfigurationFactory", "ToConfiguration");
        Method(Host, "Open", "BattleTech.Common.Models.GameServerConfiguration"); // in BattleTech.Common.dll
        Method("BattleTech.SimGameState", "get_UXAttached");
        Method("BattleTech.SimGameState", "IsTransitionAnimating");
        Method("BattleTech.SimGameState", "get_TravelState");
        Method("BattleTech.SimGameState", "get_CompanyName");
        Method("BattleTech.Save.ProfileManager", "get_Instance");
        Method("BattleTech.Save.ProfileManager", "get_ActiveSession");
        Method("BattleTech.Save.PlayerProfile", "get_ID");
        Method("BattleTech.Save.PlayerProfile", "get_Callsign");
        // The COOPERATIVE button (cloned from SETTINGS, as UCU clones MULTIPLAYER)
        Field("BattleTech.UI.SimGameOptionsMenu", "settings", "BattleTech.UI.HBSDOTweenButton");
        Method("BattleTech.UI.SimGameOptionsMenu", "SetButtonLabel", "BattleTech.UI.HBSDOTweenButton", "System.String");
        Method("BattleTech.UI.SimGameOptionsMenu", "ReceiveButtonPress", "System.String");
        Field("BattleTech.UI.HBSDOTweenButton", "OnClicked", "UnityEngine.Events.UnityEvent");
        // Popups
        Method("BattleTech.UI.GenericPopupBuilder", "AddButton", "System.String", "System.Action", "System.Boolean", "InControl.PlayerAction");
        // The lance list and saving
        Method("BattleTech.Pilot", "get_Callsign");
        Method("BattleTech.Mech", "get_Nickname");
        Method("BattleTech.CombatGameState", "CanSave", "System.Boolean");
        Method("BattleTech.GameInstance", "Update", "System.Single");
        // The mod's host-to-guest messages ride UCU's campaign channel
        Method(Host, "TrySendProtocolPayload", "BattleTech.Network.Server.Sessions.NetworkSession", "System.String");
        Method("BattleTech.Network.Models.Messages.GameCommandNetworkMessage", "get_Payload");

        Assert.That(problems, Is.Empty);
    }

    /// <summary>The menu's "COOPERATIVE" button goes right after UCU's MULTIPLAYER, which UCU puts right after SETTINGS.</summary>
    [Test]
    public void TheCooperativeButtonGoesAfterMultiplayer()
    {
        MethodDefinition refresh = M("BattleTech.UI.SimGameOptionsMenu", "RefreshCampaignButtons", 1);
        var ins = refresh.Body.Instructions;
        int sibling = ins.ToList().FindIndex(i => i.Operand is MethodReference r && r.Name == "SetSiblingIndex");
        Assert.That(sibling, Is.GreaterThan(0));
        Assert.That(ins.Take(sibling).Reverse().Take(3).Any(i => i.OpCode == OpCodes.Ldc_I4_1), "UCU: MULTIPLAYER = SETTINGS + 1, so the mod's button at + 2 sits under it");
        Assert.That(Loads(refresh, "MULTIPLAYER"));
    }

    /// <summary>The mod's main-menu lobby must never leave a guest unable to join: it is closed as soon as the guest is in a session.</summary>
    [Test]
    public void TheModClosesItsMainMenuLobbyWhenNotHosting()
    {
        MethodDefinition tick = Mod.Types.SelectMany(t => new[] { t }.Concat(t.NestedTypes)).Single(t => t.Name == "Invite").Methods.Single(m => m.Name == "MainMenuLobby");
        Assert.That(Calls(tick, "HostOpened", "SteamLobby") && Calls(tick, "HostClosed", "SteamLobby"));
        Assert.That(Calls(tick, "get_IsClient") && Calls(tick, "MenuLobby"), "a guest never keeps a lobby of their own (CoopRules.MenuLobby decides)");
    }
}

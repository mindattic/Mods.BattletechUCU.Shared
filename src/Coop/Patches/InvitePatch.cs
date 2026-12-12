using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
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
    /// Steam "Invite to Game" from anywhere: in Steam, right-click a friend > Invite to Game, at the main menu, on the
    /// Argo/Leopard or in battle. Steam's invite carries the host's lobby (UCU sets it in Steam rich presence when a
    /// lobby is open). UCU opens that lobby only with a co-op session, so:
    ///  - On the ship and in battle the session is already open (AutoHost / a reopened battle save).
    ///  - At the main menu (InviteFromMainMenu) the mod opens the Steam lobby early, with no session yet. The friend's game
    ///    (at its main menu) accepts, opens Join Campaign and probes the host; UCU gives up after 5 seconds, so the mod on
    ///    the friend's side keeps retrying (WaitForHostSeconds) until the host has loaded a save and is hosting.
    ///  - When the friend connects, the host sees "{name} has connected" (a popup on the ship, a chat line in battle).
    /// Both players need the mod for the main-menu case; on the ship or in battle only the host does.
    /// </summary>
    internal static class Invite
    {
        static readonly ConcurrentQueue<string> Connected = new ConcurrentQueue<string>();
        static bool _menuLobby;

        internal static void OnConnected(string name) { CoopMenu.PlayersChanged(); Connected.Enqueue(name); }

        /// <summary>Every frame, on the main thread (GameInstance.Update).</summary>
        internal static void Tick(GameInstance game)
        {
            MainMenuLobby(game);
            if (game.Simulation != null && game.Combat == null) AutoHost.Tick(game.Simulation);
            GuestWait.Tick();
            JoinFromGame.Tick(game);
            PlayersOverlay.Ensure();
            SelfTest.Watch(game);
            CoopSync.TickHostMenu(game);
            CheckOutSync.Tick(game);
            PlanInSave.Tick(game);
            BattleSeats.Tick(game);
            while (Connected.TryDequeue(out string name)) Announce(game, CoopRules.ConnectedText(name, game.Combat != null));
            WatchLeavers(game);
            while (CoopSync.Notices.TryDequeue(out string notice)) CoopHelp.Show("CO-OP", notice);
            PartnerChanges.Tick(game);
            DevShots.Tick(game);
            AutoTest.Tick(game);
            CyclePlayers.TickKeys();
            BattleLogBridge.Tick(game);
        }

        static HashSet<string> _here = new HashSet<string>();
        static readonly Dictionary<string, string> _names = new Dictionary<string, string>();
        static readonly System.Diagnostics.Stopwatch _leftCheck = System.Diagnostics.Stopwatch.StartNew();

        /// <summary>Once a second on the host: anyone who was connected and isn't any more is announced.</summary>
        static void WatchLeavers(GameInstance game)
        {
            if (_leftCheck.ElapsedMilliseconds < 1000) return;
            _leftCheck.Restart();
            CampaignSessionHost host = CampaignSessionHost.Active;
            var now = new HashSet<string>();
            if (host != null)
                foreach (NetworkSession s in FixedLanceSplitPatch.Clients(host))
                    if (!string.IsNullOrEmpty(s?.PlayerID) && s.PlayerID != CoopMenu.LocalId) { now.Add(s.PlayerID); if (!_names.ContainsKey(s.PlayerID)) _names[s.PlayerID] = CoopMenu.NameOf(s.PlayerID); }
            List<string> left = CoopRules.Left(_here, now);
            _here = now;
            if (host == null) return; // the session closed: nothing to say
            foreach (string id in left)
            {
                CoopMenu.PlayersChanged();
                Announce(game, CoopRules.LeftText(_names.TryGetValue(id, out string n) ? n : id, game.Combat != null));
            }
        }

        static void MainMenuLobby(GameInstance game)
        {
            if (!CoopCore.Settings.InviteFromMainMenu || !SteamLobby.Enabled) return;
            switch (CoopRules.MenuLobby(_menuLobby, game.Simulation != null, game.Combat != null, CampaignSessionHost.Active != null,
                        CampaignPermissions.IsClient, CoopCore.Settings.AutoHost))
            {
                case CoopRules.LobbyStep.Open:
                    _menuLobby = true;
                    SteamLobby.HostOpened(CoopRules.SessionSize(CoopCore.Settings.MaxPlayers)); // the same friends-only lobby UCU opens; the session that follows keeps it
                    Log.Info("main menu: Steam lobby open, so Invite to Game works now; the friend waits until you load a save");
                    break;
                case CoopRules.LobbyStep.HandOver:
                    _menuLobby = false; // the co-op session has it now (same lobby, so invites already sent still work)
                    break;
                case CoopRules.LobbyStep.Close:
                    _menuLobby = false;
                    if (CampaignSessionHost.Active == null) SteamLobby.HostClosed();
                    Log.Info("main menu lobby closed (no campaign being hosted)");
                    break;
            }
        }

        static void Announce(GameInstance game, string text)
        {
            CombatGameState combat = game.Combat;
            Log.Info(text);
            if (combat != null)
                combat.MessageCenter.PublishMessage(new ChatMessage(string.Empty, text, localOrigin: false) { LocalOnly = true, SystemMessage = true });
            else
                CoopHelp.Show("CO-OP", text);
        }
    }

    [HarmonyPatch(typeof(GameInstance), nameof(GameInstance.Update))]
    internal static class InviteTickPatch
    {
        static bool _failed;

        static void Postfix(GameInstance __instance)
        {
            if (_failed) return;
            try { Invite.Tick(__instance); }
            catch (Exception e) { _failed = true; Log.Error("invite/host check failed; stopped (UCU's own MULTIPLAYER panel still works)", e); }
        }
    }

    [HarmonyPatch(typeof(CampaignSessionHost), nameof(CampaignSessionHost.OnClientConnected))]
    internal static class AnnounceConnectedPatch
    {
        static void Postfix(NetworkSession session)
        {
            try
            {
                string id = session?.PlayerID;
                if (string.IsNullOrEmpty(id) || id == CoopMenu.LocalId || CampaignSessionHost.Active == null) return;
                Invite.OnConnected(CoopMenu.NameOf(id)); // UCU's own name for them (their handle)
                CoopSync.Welcome(session);
            }
            catch (Exception e) { Log.Error("could not announce a connected player", e); }
        }
    }

    /// <summary>Guest side: keep probing a Steam host who isn't hosting yet, instead of "can't reach".</summary>
    internal static class GuestWait
    {
        static readonly FieldInfo PendingHost = AccessTools.Field(typeof(SteamLobby), "_pendingHost");
        static readonly FieldInfo BrowserOpened = AccessTools.Field(typeof(SteamLobby), "_browserOpened");
        internal static ulong Host;
        internal static DateTime Since;
        static DateTime _retryAt;

        /// <summary>The Steam host this game last joined (kept after joining), for AutoRejoin.</summary>
        internal static ulong LastHost;

        internal static void Started(ulong host)
        {
            if (host != 0) LastHost = host;
            if (host != Host) { Host = host; Since = DateTime.UtcNow; Log.Info("joining Steam host " + host + "; will wait up to " + CoopCore.Settings.WaitForHostSeconds + "s for them to load a save"); }
        }

        /// <summary>
        /// AutoRejoin: the connection to the host dropped. Queue UCU's own Steam join to the same host again, exactly as an
        /// accepted invite does (SteamLobby._pendingHost; PumpJoin opens Join Campaign once the main menu is up and probes
        /// the host), and keep retrying while the host's game comes back (WaitForHostSeconds, STOP WAITING cancels).
        /// </summary>
        internal static void Rejoin(ulong host)
        {
            Joined();
            Started(host);
            BrowserOpened?.SetValue(null, false); // UCU opens Join Campaign once per accepted invite: let it open again
            PendingHost.SetValue(null, host);
            Log.Info("connection to the host lost: rejoining Steam host " + host + " from the main menu");
        }

        internal static bool KeepWaiting(DateTime now) => Host != 0 && CoopRules.KeepWaitingForHost(Since, now, CoopCore.Settings.WaitForHostSeconds);

        static bool _told;

        internal static void RetryLater(DateTime now)
        {
            _retryAt = now.AddSeconds(3);
            if (_told) return;
            _told = true; // once per wait: the popup has STOP WAITING
            CoopMenu.Show("WAITING FOR THE HOST", CoopRules.WaitingText(CoopCore.Settings.WaitForHostSeconds), ("OK", null), ("STOP WAITING", Stop));
        }

        internal static void Tick()
        {
            if (_retryAt == default(DateTime) || DateTime.UtcNow < _retryAt) return;
            _retryAt = default(DateTime);
            if (CampaignPermissions.IsClient || Host == 0) return;
            PendingHost.SetValue(null, Host); // SteamLobby.PumpJoin probes it again on the next frame
        }

        internal static void Joined() { Host = 0; _retryAt = default(DateTime); _told = false; }

        /// <summary>STOP WAITING: forget the host, including a probe SteamLobby has queued.</summary>
        static void Stop()
        {
            Joined();
            try { PendingHost.SetValue(null, 0UL); } catch (Exception e) { Log.Error("could not clear the queued join", e); }
            Log.Info("stopped waiting for the host");
        }
    }

    [HarmonyPatch]
    internal static class GuestWaitStartPatch
    {
        internal static readonly Type Browser = AccessTools.TypeByName("BattleTech.UI.GameBrowser"); // a Unity type: by name
        static MethodBase TargetMethod() => AccessTools.Method(AccessTools.TypeByName("BattleTech.UI.GameBrowser"), "ProbeSteamHost");

        static void Postfix(ulong steamId, bool __result)
        {
            if (__result) GuestWait.Started(steamId);
        }
    }

    [HarmonyPatch]
    internal static class GuestWaitRetryPatch
    {
        static readonly FieldInfo Target = AccessTools.Field(GuestWaitStartPatch.Browser, "_probeSteamTarget");
        static readonly FieldInfo Port = AccessTools.Field(GuestWaitStartPatch.Browser, "_probePort");
        static readonly FieldInfo Addresses = AccessTools.Field(GuestWaitStartPatch.Browser, "_probeAddresses");
        static MethodBase TargetMethod() => AccessTools.Method(AccessTools.TypeByName("BattleTech.UI.GameBrowser"), "OnProbeTimeout");

        static bool Prefix(object __instance)
        {
            try
            {
                string target = Target.GetValue(__instance) as string;
                if (target == null || !target.StartsWith("steam:", StringComparison.Ordinal) || !GuestWait.KeepWaiting(DateTime.UtcNow))
                {
                    GuestWait.Joined();
                    return true; // UCU's "can't reach"
                }
                Target.SetValue(__instance, null);
                Port.SetValue(__instance, 0);
                Addresses.SetValue(__instance, null);
                // UCU's "Looking for the host..." would stay up: hide it, so leaving Join Campaign stops the wait.
                AccessTools.Method(AccessTools.TypeByName("BattleTech.UI.LoadingCurtain"), "Hide")?.Invoke(null, new object[] { true }); // Hide(bool clearFader = true)
                GuestWait.RetryLater(DateTime.UtcNow);
                Log.Info("host isn't hosting yet (still at their main menu?): trying again in 3s");
                return false;
            }
            catch (Exception e)
            {
                Log.Error("waiting for the host failed; showing UCU's message", e);
                return true;
            }
        }
    }

    /// <summary>
    /// A friend who accepts an invite while in a game of their own (their campaign, which the mod hosts, or someone
    /// else's co-op game) is ignored by UCU ("already in a co-op session"). Instead the mod asks once, then takes them
    /// to the main menu and joins the invite from there by itself (JoinFromGame).
    /// </summary>
    [HarmonyPatch(typeof(SteamLobby), "RequestJoin")]
    internal static class InviteWhileHostingPatch
    {
        static void Prefix(string lobbyText, string source)
        {
            try
            {
                if (CampaignSessionHost.Active == null && !CampaignPermissions.IsClient) return;
                Log.Info("invite accepted (" + source + ") while in a game: asking to go to the main menu and join");
                JoinFromGame.Offer(lobbyText, source);
            }
            catch (Exception e) { Log.Error("invite while in a game failed", e); }
        }
    }

    /// <summary>
    /// Joining a Steam invite from inside a game: after the player agrees, close their own session (or leave the host's),
    /// replay UCU's own RequestJoin (it joins the lobby, then opens Join Campaign once the main menu is up) and go to
    /// the main menu. Steam callbacks may arrive off the main thread, so the popup waits for Tick.
    /// </summary>
    internal static class JoinFromGame
    {
        static readonly MethodInfo RequestJoin = AccessTools.Method(typeof(SteamLobby), "RequestJoin");
        static volatile string _lobby;
        static volatile string _source;
        static volatile bool _offer;

        internal static void Offer(string lobby, string source) { _lobby = lobby; _source = source; _offer = true; }

        /// <summary>Every frame, on the main thread.</summary>
        internal static void Tick(GameInstance game)
        {
            if (!_offer) return;
            _offer = false;
            bool guest = CampaignPermissions.IsClient;
            if (CampaignSessionHost.Active == null && !guest) return; // left on their own meanwhile: UCU took the invite
            CoopMenu.Show(CoopRules.JoinInviteTitle, CoopRules.JoinInviteText(guest, game.Combat != null),
                ("JOIN", Join), ("NOT NOW", null));
        }

        static void Join()
        {
            string lobby = _lobby, source = _source;
            try
            {
                if (CampaignPermissions.IsClient)
                {
                    CampaignSessionClient.LeaveRequested = true; // as UCU's LEAVE CAMPAIGN
                    UnityGameInstance.BattleTechGame.NetworkGameInstance.Reset();
                }
                else CampaignMultiplayerPanel.CloseHostSession(); // as UCU's MULTIPLAYER panel's Close
                RequestJoin.Invoke(null, new object[] { lobby, source + " (after leaving a game)" });
                Log.Info("invite: left the game, joining lobby " + lobby + " from the main menu");
                BattleTech.Save.LoadTransitioning.Instance.GoToMainMenu();
            }
            catch (Exception e)
            {
                Log.Error("could not go to the main menu to join the invite", e);
                CoopHelp.Show("CO-OP", CoopRules.InviteIgnoredText(CampaignPermissions.IsClient));
            }
        }
    }

    /// <summary>
    /// Guest, AutoRejoin: UCU ends a dropped co-op game with a popup and the main menu (CampaignSessionClient.GoToMainMenu,
    /// title "CONNECTION LOST" or "REJOIN FAILED"). The mod then joins the same Steam host again by itself, so a dropped
    /// friend comes back without a new invite (CoopRules.ShouldAutoRejoin).
    /// </summary>
    [HarmonyPatch(typeof(CampaignSessionClient), "GoToMainMenu", new[] { typeof(string), typeof(string) })]
    internal static class AutoRejoinPatch
    {
        static readonly AccessTools.FieldRef<CampaignSessionClient, bool> MainMenuTaken =
            AccessTools.FieldRefAccess<CampaignSessionClient, bool>("mainMenuTaken");

        static void Prefix(CampaignSessionClient __instance, string title, ref string body)
        {
            try
            {
                if (MainMenuTaken(__instance)) return; // UCU already handled this drop
                if (!CoopRules.ShouldAutoRejoin(title, GuestWait.LastHost, CoopCore.Settings.AutoRejoin, CampaignSessionClient.LeaveRequested)) return;
                GuestWait.Rejoin(GuestWait.LastHost);
                body = (body ?? "") + "\n\n" + CoopRules.RejoiningText(CoopCore.Settings.WaitForHostSeconds); // UCU's own popup says it
            }
            catch (Exception e) { Log.Error("could not rejoin the host by itself; accept their invite again", e); }
        }
    }

    /// <summary>Guest: once connected, stop waiting.</summary>
    [HarmonyPatch(typeof(CampaignSessionClient), nameof(CampaignSessionClient.Attach))]
    internal static class GuestWaitDonePatch
    {
        static void Postfix() => GuestWait.Joined();
    }
}

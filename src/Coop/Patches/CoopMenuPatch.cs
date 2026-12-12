using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BattleTech;
using BattleTech.Network;
using BattleTech.Network.Client;
using BattleTech.Network.Server;
using BattleTech.Save;
using BattleTech.UI;
using HarmonyLib;

using Mods.BattletechUCU.Shared;

namespace Mods.BattletechUCU.Coop.Patches
{
    /// <summary>
    /// The COOP menu, opened from a button in the game's options menu (Esc; the same menu on the Argo, the
    /// Leopard and in battle). Built from the game's own popup (GenericPopupBuilder). It lists the players with their
    /// colour and Mechs, and offers: Invite Friend (Steam's invite list), the lance (pilot, Mech, owner colour), Colours (click a player to cycle their colour),
    /// Assign Mechs (coloured buttons, one per Mech: on the ship it sets who gets which Mech for the next contract, in battle it hands a Mech over),
    /// Impersonate Player (solo test), and in battle Win Mission (confirmed).
    /// Colours are each player's own view (not sent to the other game).
    /// </summary>
    internal static class CoopMenu
    {
        static readonly MethodInfo HostNameOf = AccessTools.Method(typeof(CampaignSessionHost), "CMP11NameOf");
        static readonly MethodInfo AddButtonMethod = AccessTools.Method(typeof(GenericPopupBuilder), "AddButton");
        // Colours chosen in the menu, by player id. The host's are sent to the guest (CoopSync); replaced whole, never edited
        // in place, because the guest's copy arrives on the network thread.
        static volatile Dictionary<string, int> Colours = new Dictionary<string, int>(StringComparer.Ordinal);

        internal static IDictionary<string, int> ChosenColours => Colours;

        /// <summary>Guest: the host's player id, from the host's hello.</summary>
        internal static volatile string KnownHostId;

        internal static void ReplaceColours(Dictionary<string, int> colours) => Colours = new Dictionary<string, int>(colours, StringComparer.Ordinal);

        internal static string LocalId => UnityGameInstance.BattleTechGame?.ProfileManager?.ActiveSession?.ID ?? "LOCAL";

        static List<CoopRules.SessionPlayer> _players;
        static readonly System.Diagnostics.Stopwatch _playersAge = new System.Diagnostics.Stopwatch();

        /// <summary>
        /// Everyone connected, host first (CoopRules.SessionPlayers over UCU's roster). Alone: just you (plus the simulated
        /// Player 2 when impersonating). Kept for a second: portrait borders ask every frame.
        /// </summary>
        internal static List<CoopRules.SessionPlayer> Players()
        {
            if (_players == null || !_playersAge.IsRunning || _playersAge.ElapsedMilliseconds > 1000)
            {
                _players = BuildPlayers();
                _playersAge.Restart();
            }
            return _players;
        }

        /// <summary>Someone joined or left, or Impersonate Player changed: list again now.</summary>
        internal static void PlayersChanged() => _players = null;

        static List<CoopRules.SessionPlayer> BuildPlayers()
        {
            CampaignSessionHost host = CampaignSessionHost.Active;
            if (CampaignPermissions.IsClient && host == null)
            {
                // Guest: UCU's roster has everyone but the host; the host's id is the owner in the battle map that isn't in the roster.
                var roster = CampaignSessionClient.Roster.Where(r => r != null).Select(r => new CoopRules.RosterRow(r.playerId, r.handle, r.connected)).ToList();
                string hostId = KnownHostId; // from the host's hello (CoopSync)
                var map = UnityGameInstance.BattleTechGame?.NetworkGameInstance?.CoopUnitMap;
                if (hostId == null && map != null) hostId = map.SlotOwners.FirstOrDefault(o => !string.IsNullOrEmpty(o) && roster.All(r => r.Id != o));
                return CoopRules.InSeatOrder(CoopRules.SessionPlayers(hostId, CampaignSessionClient.NameOfPlayer(hostId ?? ""), roster), Seats.Book.SeatOf);
            }
            var rows = host == null ? new List<CoopRules.RosterRow>()
                : host.GetRoster().Where(r => r != null).Select(r => new CoopRules.RosterRow(r.playerId, r.handle, r.connected)).ToList();
            bool simulate = CoopCore.Settings.ImpersonatePlayer;
            var pretend = simulate ? Enumerable.Range(2, SimulatedGuest.Count).Select(n => (SimulatedGuest.IdOf(n), SimulatedGuest.HandleOf(n))).ToList() : null;
            return CoopRules.InSeatOrder(CoopRules.SessionPlayers(LocalId, NameOf(LocalId), rows, pretend), Seats.NumberOf);
        }

        internal static string NameOf(string id)
        {
            int pretendNumber = SimulatedGuest.PlayerOf(id);
            if (pretendNumber != 0) return SimulatedGuest.HandleOf(pretendNumber);
            try
            {
                CampaignSessionHost host = CampaignSessionHost.Active;
                if (host != null && HostNameOf != null) return HostNameOf.Invoke(host, new object[] { id }) as string ?? id;
                if (CampaignPermissions.IsClient) return CampaignSessionClient.NameOfPlayer(id) ?? id;
                return UnityGameInstance.BattleTechGame?.ProfileManager?.ActiveSession?.Callsign ?? "Player 1";
            }
            catch { return id; }
        }

        /// <summary>A player's colour: their seat's (picked, else P1 blue, P2 orange, P3 red, P4 green), else their place in the list.</summary>
        internal static int ColourOf(string id, int fallback)
        {
            if (id == null) return SeatColour(fallback + 1);
            int seat = Seats.NumberOf(id);
            if (seat > 0) return SeatColour(seat);
            int index = Players().FindIndex(p => p.Id == id);
            return CoopRules.DefaultColour(index >= 0 ? index : fallback);
        }

        const string ColourPrefs = "Mods.BattletechUCU.Coop.SeatColours";
        static bool _coloursLoaded;

        /// <summary>A seat's colour (1-4). The host's picks are kept in Unity PlayerPrefs, never in a save.</summary>
        internal static int SeatColour(int seat)
        {
            LoadColours();
            return seat >= 1 && seat <= LanceSplit.MaxPlayers ? CoopRules.SeatColour(Colours, seat) : CoopRules.DefaultColour(seat - 1);
        }

        static void LoadColours()
        {
            if (_coloursLoaded || CampaignPermissions.IsClient) return;
            _coloursLoaded = true;
            try
            {
                string saved = UnityEngine.PlayerPrefs.GetString(ColourPrefs, "");
                var picked = CoopRules.DecodeColours(CoopRules.SyncPrefix + "colours|v1|" + saved);
                if (picked != null && picked.Count > 0) Colours = picked;
            }
            catch (Exception e) { Log.Error("could not read the seat colours; the defaults stay", e); }
        }

        /// <summary>
        /// COOP > PLAYERS colour button: gives a seat the next palette colour no other seat has. The host may change any
        /// seat; a friend only their own (sent to the host as ship request "colour").
        /// </summary>
        internal static void NextSeatColour(int seat)
        {
            int now = SeatColour(seat);
            int next = CoopRules.NextColour(now, CoopRules.OtherSeatColours(Colours, seat));
            if (CampaignPermissions.IsClient) { GuestShip.Send("COLOUR", "colour", next.ToString()); return; }
            SetSeatColour(seat, next, "the host");
        }

        /// <summary>Host: sets a seat's colour if no other seat has it; saves it, tells the guests, redraws. False if taken.</summary>
        internal static bool SetSeatColour(int seat, int colour, string who)
        {
            LoadColours();
            if (seat < 1 || seat > LanceSplit.MaxPlayers || colour < 0 || colour >= CoopRules.ColourHex.Length) return false;
            if (CoopRules.OtherSeatColours(Colours, seat).Contains(colour)) return false;
            var picked = new Dictionary<string, int>(Colours, StringComparer.Ordinal) { [CoopRules.SeatColourKey(seat)] = colour };
            Colours = picked;
            try
            {
                string all = CoopRules.EncodeColours(picked);
                UnityEngine.PlayerPrefs.SetString(ColourPrefs, all.Substring(all.IndexOf("v1|", StringComparison.Ordinal) + 3));
                UnityEngine.PlayerPrefs.Save();
            }
            catch (Exception e) { Log.Error("could not keep the seat colours", e); }
            Log.Info("P" + seat + " colour: " + CoopRules.ColourNames[colour] + " (" + who + ")");
            CoopSync.SendColours();
            PlayersChanged();
            return true;
        }

        internal static List<int> MechsOf(string id)
        {
            CombatGameState combat = UnityGameInstance.BattleTechGame?.Combat;
            Team team = combat?.LocalPlayerTeam;
            if (combat == null || team == null)
            {
                // On the ship: the lance plan for the players here (COOP > MECHS changes it); new players have none.
                var players = Players();
                CoopRules.SessionPlayer me = players.FirstOrDefault(p => p.Id == id);
                if (players.Count < 2 || me == null) return players.Count < 2 ? new List<int> { 0, 1, 2, 3 } : new List<int>();
                return CoopRules.ShipSlotsOf(me.Seat, players.Select(p => p.Seat).ToList());
            }
            var mine = new List<int>();
            for (int slot = 0; slot < team.units.Count; slot++)
            {
                AbstractActor a = MechOwnership.ActorInSlot(combat, slot);
                if (a != null && MechOwnership.OwnerIdOf(combat, a) == id) mine.Add(slot);
            }
            return mine;
        }

        static string PlayerList()
        {
            var lines = Players().Select((p, i) => CoopRules.PlayerRow(p.Name, ColourOf(p.Id, i), p.Host, MechsOf(p.Id))).ToList();
            if (lines.Count < 2) lines.Add("Nobody has joined yet. Use INVITE FRIEND, or invite them from your Steam friends list.");
            return string.Join("\n", lines.ToArray());
        }

        static GenericPopupBuilder Button(GenericPopupBuilder popup, string text, Action onPress, bool close = true)
        {
            AddButtonMethod.Invoke(popup, new object[] { text, onPress, close, null }); // last parameter is an InControl type
            return popup;
        }

        internal static void Show(string title, string body, params (string text, Action onPress)[] buttons)
        {
            try
            {
                GenericPopupBuilder popup = GenericPopupBuilder.Create(title, CoopRules.LeftAligned(body));
                foreach (var b in buttons) Button(popup, b.text, b.onPress);
                object shown = popup.AddFader().Render();
                InOrder(shown);
            }
            catch (Exception e)
            {
                Log.Error("Cooperative menu: could not show " + title, e);
            }
        }

        static readonly FieldInfo PopupButtons = AccessTools.Field(AccessTools.TypeByName("BattleTech.UI.GenericPopup"), "buttons");

        /// <summary>
        /// The game's popup fills its three ready-made buttons first, and they sit 1st, 3rd, 2nd in the row (more buttons
        /// go after them), so five buttons showed as 1, 3, 2, 4, 5. Put them back in the order they were added.
        /// </summary>
        static void InOrder(object popup)
        {
            try
            {
                if (popup == null || !(PopupButtons?.GetValue(popup) is System.Collections.IList list) || list.Count < 3) return;
                var transforms = list.Cast<object>().Select(b => Unity.Get(b, "transform")).ToList();
                object parent = Unity.Get(transforms[0], "parent");
                if (transforms.Any(t => !Equals(Unity.Get(t, "parent"), parent))) return; // not one row: leave it
                var slots = transforms.Select(t => (int)Unity.Call(t, "GetSiblingIndex")).OrderBy(i => i).ToList();
                for (int i = 0; i < transforms.Count; i++) Unity.Call(transforms[i], "SetSiblingIndex", slots[i]);
            }
            catch (Exception e) { Log.Error("could not order the popup's buttons; they show in the game's order", e); }
        }

        /// <summary>The lance, one row per Mech with its pilot, Mech and the colour of the player controlling it. Battle only.</summary>
        static string LanceList(CombatGameState combat, List<CoopRules.SessionPlayer> players)
        {
            var lines = new List<string>();
            for (int slot = 0; slot < LanceSize(combat); slot++)
            {
                AbstractActor a = MechOwnership.ActorInSlot(combat, slot);
                if (a == null) continue;
                string owner = MechOwnership.OwnerIdOf(combat, a);
                int index = players.FindIndex(p => p.Id == owner);
                lines.Add(CoopRules.LanceRow(slot, a.GetPilot()?.Callsign, a.Nickname, owner == null ? null : NameOf(owner), ColourOf(owner, index < 0 ? 0 : index)));
            }
            return lines.Count == 0 ? "(no lance Mechs)" : string.Join("\n", lines.ToArray());
        }

        internal static int LanceSize(CombatGameState combat) => Math.Min(combat?.LocalPlayerTeam?.units.Count ?? 0, 8);

        /// <summary>
        /// The main COOPERATIVE popup: a summary of the players and the lance, and one button per tab (the popup has a
        /// single row of at most five buttons): PLAYERS, MECHS, CHEATS, OPTIONS (host), CLOSE. Every tab has BACK.
        /// </summary>
        internal static void Open()
        {
            if (CoopWindow.Open()) return; // the tabbed COOP window; the popups below are its fallback
            CombatGameState combat = UnityGameInstance.BattleTechGame?.Combat;
            var players = Players();
            string body = "PLAYERS\n" + PlayerList();
            if (combat != null) body += "\n\nLANCE\n" + LanceList(combat, players);
            else body += "\n\nLANCE (next contract)\n" + PlanList(players);
            if (CampaignSessionHost.Active == null && !CampaignPermissions.IsClient)
                body += "\n\nNot hosting yet: it starts by itself on the Argo/Leopard. In Steam, right-click a friend > Invite to Game.";

            var buttons = new List<(string, Action)>
            {
                ("PLAYERS", OpenPlayers),
                ("MECHS", OpenMechs),
                ("CHEATS", OpenCheats),
            };
            if (!CampaignPermissions.IsClient) buttons.Add(("OPTIONS", OpenOptions));
            buttons.Add(("CLOSE", null));
            Show("COOP", body, buttons.ToArray());
        }

        /// <summary>PLAYERS tab: who is here and their colours; the host invites friends and picks colours here.</summary>
        static void OpenPlayers()
        {
            bool host = !CampaignPermissions.IsClient;
            string body = PlayerList();
            if (CampaignSessionHost.Active == null && host)
                body += "\n\nNot hosting yet: it starts by itself on the Argo/Leopard.";
            if (host) body += "\n\nINVITE FRIEND opens Steam's invite list (or in Steam, right-click a friend > Invite to Game).";
            var buttons = new List<(string, Action)>();
            if (host) buttons.Add(("INVITE FRIEND", InviteFriend));
            buttons.Add(("BACK", Open));
            Show("PLAYERS", body, buttons.ToArray());
        }

        /// <summary>MECHS tab: who has which Mech. On the ship the host sets the plan for the next contract; in battle Mechs are handed over.</summary>
        static void OpenMechs()
        {
            CombatGameState combat = UnityGameInstance.BattleTechGame?.Combat;
            bool host = !CampaignPermissions.IsClient;
            if (combat == null)
            {
                if (host) { OpenPlan(); return; }
                Show("MECHS", "Who gets which Mech on the next contract (the host sets this):\n\n" + PlanList(Players()), ("BACK", Open));
                return;
            }
            if (CampaignSessionHost.Active != null || CyclePlayers.Active(combat)) { OpenAssign(); return; }
            Show("MECHS", "Who controls which Mech (the host hands them over here):\n\n" + LanceList(combat, Players()), ("BACK", Open));
        }

        /// <summary>CHEATS tab: on the ship REPAIR ALL (host, or the guest with full access); in battle WIN MISSION
        /// (the host, or alone).</summary>
        static void OpenCheats()
        {
            CombatGameState combat = UnityGameInstance.BattleTechGame?.Combat;
            if (combat == null)
            {
                bool may = !CampaignPermissions.IsClient || GuestShip.GuestSends;
                string ship = CoopRules.ShipCheatsText(may, CampaignPermissions.IsClient);
                if (!may) { Show("CHEATS", ship, ("BACK", Open)); return; }
                Show("CHEATS", ship, ("REPAIR ALL", ConfirmRepairAll), ("BACK", Open));
                return;
            }
            bool allowed = WinMission.Allowed(combat);
            string body = CoopRules.CheatsText(true, allowed);
            if (!allowed) { Show("CHEATS", body, ("BACK", Open)); return; }
            Show("CHEATS", body, ("WIN MISSION", ConfirmWin), ("BACK", Open));
        }

        static void ConfirmRepairAll() =>
            Show("REPAIR ALL?", CoopRules.RepairAllConfirmText, ("REPAIR ALL", RepairAll.Run), ("CANCEL", OpenCheats));

        /// <summary>The ship's lance plan, one row per slot with the colour and name of the player who gets it.</summary>
        static string PlanList(List<CoopRules.SessionPlayer> players)
        {
            var pilots = PlannedPilots();
            var lines = new List<string>();
            for (int slot = 0; slot < CoopRules.MinLanceSlots; slot++)
            {
                int seat = (int)LanceSplit.Planned(slot);
                CoopRules.SessionPlayer p = players.FirstOrDefault(x => x.Seat == seat);
                pilots.TryGetValue(slot, out var pm);
                lines.Add(CoopRules.LanceRow(slot, pm.pilot, pm.mech, p != null ? p.Name : "Player " + seat + " (when they join)", ColourOf(p?.Id, seat - 1)));
            }
            return string.Join("\n", lines.ToArray());
        }

        /// <summary>Pilots and Mechs on the lance screen, when it is open (UCU's mission setup), by slot.</summary>
        internal static Dictionary<int, (string pilot, string mech)> PlannedPilots()
        {
            var result = new Dictionary<int, (string, string)>();
            try
            {
                CampaignSessionHost host = CampaignSessionHost.Active;
                CampaignSetupState setup = host == null ? null : FixedLanceSplitPatch.SetupRef(host);
                if (setup?.slots != null)
                    foreach (CampaignSetupSlot s in setup.slots)
                        if (s != null && (!string.IsNullOrEmpty(s.pilot) || !string.IsNullOrEmpty(s.mech))) result[s.slot] = (s.pilot, s.mech);
            }
            catch (Exception e) { Log.Error("could not read the lance screen", e); }
            return result;
        }

        /// <summary>
        /// ASSIGN MECHS on the ship: one button per lance slot, marked with the colour of the player who will get it.
        /// Clicking hands the slot to the other player for the next contract (the lance screen follows at once).
        /// </summary>
        static void OpenPlan()
        {
            var players = Players();
            var pilots = PlannedPilots();
            var buttons = new List<(string, Action)>();
            for (int slot = 0; slot < CoopRules.MinLanceSlots; slot++)
            {
                int s = slot;
                int seat = (int)LanceSplit.Planned(slot);
                CoopRules.SessionPlayer p = players.FirstOrDefault(x => x.Seat == seat);
                pilots.TryGetValue(slot, out var pm);
                buttons.Add((CoopRules.PlanButton(slot, pm.pilot, ColourOf(p?.Id, seat - 1)), () =>
                {
                    SetPlanned(s, CoopRules.NextSeat(LanceSplit.Planned(s), Players().Select(x => x.Seat).ToList()));
                    OpenPlan();
                }));
            }
            buttons.Add(("BACK", Open));
            Show("ASSIGN MECHS", "Click a Mech to give it to the next player. Its colour shows who gets it on the lance screen and in battle. " +
                 "In battle, change it here too.\n\n" + PlanList(players) + "\n\n" + PlayerList(), buttons.ToArray());
        }

        /// <summary>OPTIONS tab (host): the solo test. Colours are under PLAYERS.</summary>
        static void OpenOptions()
        {
            string body = "IMPERSONATE PLAYER: play every player yourself to try co-op alone. Pretend Players 2-4 start as spectators (give them Mechs under MECHS); in battle PLAY AS under the players list switches which player you are. " +
                          "Now " + (CoopCore.Settings.ImpersonatePlayer ? "ON" : "OFF") + "; turn it on before taking a contract.";
            var buttons = new List<(string, Action)> { (CoopCore.Settings.ImpersonatePlayer ? "IMPERSONATE PLAYER: ON" : "IMPERSONATE PLAYER: OFF", ToggleImpersonate) };
            if (CoopCore.Settings.ImpersonatePlayer)
            {
                body += "\n\n" + CoopRules.ActingAsText(CyclePlayers.ActingPlayer);
                buttons.Add(("ACT AS PLAYER " + CoopRules.NextPlayer(CyclePlayers.ActingPlayer, CyclePlayers.Count), ToggleActing));
            }
            buttons.Add(("BACK", Open));
            Show("OPTIONS", body, buttons.ToArray());
        }

        /// <summary>"Impersonate Player" (ImpersonatePlayer) for this game session; mod.json keeps the default.</summary>
        static void ToggleImpersonate()
        {
            CoopCore.Settings.ImpersonatePlayer = !CoopCore.Settings.ImpersonatePlayer;
            PlayersChanged();
            CyclePlayers.ActingPlayer = 1;
            CyclePlayers.HandedOver.Clear();
            Log.Info("Impersonate Player " + (CoopCore.Settings.ImpersonatePlayer ? "on: PLAY AS switches players in battle" : "off"));
            OpenOptions();
        }

        /// <summary>On the ship while impersonating: whose Mech Bay clicks yours count as (one player per Mech, solo).</summary>
        static void ToggleActing()
        {
            CyclePlayers.ActingPlayer = CoopRules.NextPlayer(CyclePlayers.ActingPlayer, CyclePlayers.Count);
            PlayersChanged();
            Log.Info("ship: now acting as " + CyclePlayers.NameOf(CyclePlayers.ActingPlayer) + " (one player per Mech applies between them)");
            OpenOptions();
        }

        /// <summary>Steam's in-game overlay is up (SteamUtils.IsOverlayEnabled, by reflection: the build has no Steamworks
        /// reference). Unknown counts as on, so UCU's own invite list is tried.</summary>
        static bool SteamOverlayOn()
        {
            try
            {
                var utils = Type.GetType("Steamworks.SteamUtils, com.rlabrecque.steamworks.net");
                var on = utils?.GetMethod("IsOverlayEnabled", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);
                return on == null || (bool)on.Invoke(null, null);
            }
            catch { return true; }
        }

        internal static void InviteFriend()
        {
            try
            {
                if (CampaignSessionHost.Active == null && !AutoHost.TryHost("invite button") && !SteamLobby.HostLobbyReady)
                {
                    Show("COOP", "Hosting couldn't start here. Try again on the Argo/Leopard once it has stopped moving.", ("OK", null));
                    return;
                }
                if (!SteamLobby.HostLobbyReady)
                {
                    Show("COOP", "Steam is still setting up the lobby. Try again in a moment, or in Steam right-click a friend > Invite to Game.", ("OK", null));
                    return;
                }
                if (!SteamOverlayOn())
                {
                    // Steam draws its invite list in the game's overlay, which exists only when the game was started
                    // through Steam (or the overlay is switched off). Open the friends list in Steam itself instead.
                    UnityEngine.Application.OpenURL("steam://open/friends");
                    Log.Info("invite: Steam overlay unavailable; opened the friends list in Steam");
                    Show("COOP", CoopRules.InviteWithoutOverlayText, ("OK", null));
                    return;
                }
                SteamLobby.OpenInviteDialog();
                Log.Info("invite: Steam invite list opened");
            }
            catch (Exception e)
            {
                Log.Error("invite failed", e);
            }
        }

        /// <summary>UCU 2.4.4-5B's Blocked Players window (public static MultiplayerSettingsModule.Open). UCU opens it from the
        /// game browser and the campaign MULTIPLAYER panel, which this mod hides, so COOP > PLAYERS offers it instead.</summary>
        internal static readonly MethodInfo BlockedPlayersOpen =
            AccessTools.Method(AccessTools.TypeByName("BattleTech.UI.MultiplayerSettingsModule"), "Open", Type.EmptyTypes);

        /// <summary>
        /// Host, COOP > PLAYERS: kick a friend out of the party (they may come back on a new invite), or ban them (UCU's
        /// ban: they can't rejoin this campaign; unban in UCU's list). UCU's own CampaignJoinGate.Kick / Ban, which its
        /// MULTIPLAYER panel calls and this mod hides. A kicked or banned friend doesn't rejoin by themselves (AutoRejoin
        /// skips a kick); their seat waits, AWAY, like anyone who left.
        /// </summary>
        internal static bool Kick(string id, bool ban)
        {
            try
            {
                CampaignSessionHost host = CampaignSessionHost.Active;
                if (host == null || CampaignPermissions.IsClient || string.IsNullOrEmpty(id) || id == LocalId || SimulatedGuest.IsSimulated(id)) return false;
                var gate = Player2Seat.ServerRef(host)?.JoinGate;
                if (gate == null) { Log.Info("kick: no join gate; nothing done"); return false; }
                string name = NameOf(id);
                bool done = ban ? gate.Ban(id) : gate.Kick(id);
                Log.Info((ban ? "banned " : "kicked ") + name + " (" + id + "): " + (done ? "done" : "UCU refused (not connected, or the host)"));
                PlayersChanged();
                return done;
            }
            catch (Exception e)
            {
                Log.Error("could not " + (ban ? "ban" : "kick") + " a player", e);
                return false;
            }
        }

        internal static bool OpenBlockedPlayers()
        {
            try
            {
                if (BlockedPlayersOpen == null) return false;
                BlockedPlayersOpen.Invoke(null, null);
                Log.Info("blocked players: UCU's window opened");
                return true;
            }
            catch (Exception e)
            {
                Log.Error("could not open UCU's Blocked Players window", e);
                return false;
            }
        }

        /// <summary>Impersonate Player on or off for this game session.</summary>
        internal static void SetImpersonate(bool on)
        {
            if (CoopCore.Settings.ImpersonatePlayer == on) return;
            CoopCore.Settings.ImpersonatePlayer = on;
            PlayersChanged();
            CyclePlayers.ActingPlayer = 1;
            CyclePlayers.HandedOver.Clear();
            Log.Info("Impersonate Player " + (on ? "on: PLAY AS switches players in battle" : "off"));
        }

        /// <summary>On the ship while impersonating: whose Mech Bay work yours counts as.</summary>
        internal static void SetActing(int player)
        {
            CyclePlayers.ActingPlayer = player >= 2 && player <= CyclePlayers.Count ? player : 1;
            PlayersChanged();
            Log.Info("ship: now acting as " + CyclePlayers.NameOf(CyclePlayers.ActingPlayer));
        }

        /// <summary>On the ship: who gets a lance slot in the next contract (the lance screen and the guest follow).</summary>
        internal static void SetPlanned(int slot, SlotOwner who)
        {
            if (!LanceSplit.SetPlanned(slot, who)) return;
            Log.Info("lance plan: Mech " + (slot + 1) + " goes to Player " + (int)who + " (" + CoopRules.PlanText() + ")");
            CoopSync.SendPlan();
            PlanInSave.Store();
            PlayersChanged();
        }

        /// <summary>
        /// Gives a bay Mech (pilot = false, id = MechDef.GUID) or a MechWarrior (pilot = true, id = pilot ID) to seat 1-4,
        /// or to no seat (0). The host does it at once; a guest asks the host (ship request "gear"), which checks
        /// SeatGear.MayGive: a player may only take an unowned one for their own seat or give back their own.
        /// </summary>
        internal static void GiveGear(bool pilot, string id, int seat, string label)
        {
            if (CampaignPermissions.IsClient)
            {
                GuestShip.Send("SEAT", "gear", pilot ? "p" : "m", seat.ToString(), id);
                return;
            }
            if (!LanceSplit.Gear.Give(pilot, id, seat)) return;
            Log.Info((pilot ? "MechWarrior " : "Mech ") + label + (seat == 0 ? " belongs to no seat now" : " belongs to Player " + seat));
            AfterGear();
        }

        /// <summary>Host: the gear changed; tell the guests, put it in the save, redraw.</summary>
        internal static void AfterGear()
        {
            CoopSync.SendGear();
            PlanInSave.Store();
            PlayersChanged();
        }

        /// <summary>Host: replace the whole plan (SHARE EVENLY, ALL TO PLAYER 1, a seat to spectator). Same follow-up as SetPlanned.</summary>
        internal static void SetPlan(SlotOwner[] plan, string why)
        {
            string before = CoopRules.PlanLetters(LanceSplit.Plan);
            LanceSplit.SetPlan(plan);
            if (CoopRules.PlanLetters(LanceSplit.Plan) == before) return;
            Log.Info("lance plan (" + why + "): " + CoopRules.PlanText());
            CoopSync.SendPlan();
            PlanInSave.Store();
            PlayersChanged();
        }

        /// <summary>One button per lance Mech: each click gives it to the next player (their colour shows in the row and on the portrait).</summary>
        static void OpenAssign()
        {
            CombatGameState combat = UnityGameInstance.BattleTechGame?.Combat;
            if (combat == null) { Open(); return; }
            var players = Players();
            var ids = players.Select(p => p.Id).ToList();
            var buttons = new List<(string, Action)>();
            for (int slot = 0; slot < LanceSize(combat); slot++)
            {
                AbstractActor a = MechOwnership.ActorInSlot(combat, slot);
                if (a == null) continue;
                string owner = MechOwnership.OwnerIdOf(combat, a);
                int index = players.FindIndex(p => p.Id == owner);
                int s = slot;
                buttons.Add((CoopRules.PlanButton(slot, a.GetPilot()?.Callsign, ColourOf(owner, index < 0 ? 0 : index)), () =>
                {
                    // Seats own the Mechs: change the plan (never to a spectator), then hand over now if it can (else BattleSeats does, between turns).
                    int next = CoopRules.NextSeat((int)LanceSplit.Planned(s), players.Select(p => p.Seat));
                    if (next != 0)
                    {
                        SetPlanned(s, LanceSplit.Seat(next));
                        MechOwnership.Assign(combat, a, BattleSeats.IntendedOwner(combat, s));
                    }
                    OpenAssign();
                }));
            }
            buttons.Add(("BACK", Open));
            string body = ids.Count < 2 ? "Nobody else is here yet: invite a friend, or turn on IMPERSONATE PLAYER.\n\n" : "Click a Mech to give it to the next player.\n\n";
            Show("ASSIGN MECHS", body + LanceList(combat, players) + "\n\n" + PlayerList(), buttons.ToArray());
        }

        static void ConfirmWin()
        {
            Show("WIN MISSION?",
                "Every contract objective completes and the mission ends as a victory: results, pay, salvage and the story carry on as normal. Use it if something is stuck.\n\nIn co-op your friend's game follows yours back to the ship.",
                ("WIN MISSION", () => WinMission.Win(UnityGameInstance.BattleTechGame?.Combat, "Cooperative menu")), ("CANCEL", OpenCheats));
        }
    }

    /// <summary>
    /// Adds a COOP button to the options menu (Esc), the way UCU adds MULTIPLAYER, and hides UCU's MULTIPLAYER button in
    /// the campaign (HideMultiplayerButton): the mod replaces how campaign co-op is run, so two co-op buttons would only
    /// confuse. COOP takes MULTIPLAYER's place in the list.
    /// </summary>
    [HarmonyPatch(typeof(SimGameOptionsMenu), "RefreshCampaignButtons")]
    internal static class CoopMenuButtonPatch
    {
        static readonly FieldInfo SettingsField = AccessTools.Field(typeof(SimGameOptionsMenu), "settings");
        static readonly FieldInfo MultiplayerField = AccessTools.Field(typeof(SimGameOptionsMenu), "multiplayer");

        /// <summary>For the self test: the COOP button was added, and UCU's MULTIPLAYER button hidden, at least once.</summary>
        internal static bool Added, HidMultiplayer;
        static readonly MethodInfo SetLabel = AccessTools.Method(typeof(SimGameOptionsMenu), "SetButtonLabel");
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SimGameOptionsMenu, object> Buttons =
            new System.Runtime.CompilerServices.ConditionalWeakTable<SimGameOptionsMenu, object>();
        static bool _failed;

        static void Postfix(SimGameOptionsMenu __instance, GameInstance game)
        {
            if (!CoopCore.Settings.ShowCoopMenu || _failed || game?.Simulation == null || !CoopModes.On(game.Simulation.IsCareerMode())) return;
            try
            {
                if (!Buttons.TryGetValue(__instance, out object button) || !Unity.Alive(button))
                {
                    Buttons.Remove(__instance);
                    object settings = SettingsField.GetValue(__instance);
                    object source = Unity.Get(settings, "gameObject");
                    object parent = Unity.Get(Unity.Get(settings, "transform"), "parent");
                    object copy = Unity.Instantiate(source, parent);
                    Unity.Set(copy, "name", "uixPrfBttn_BASE_textActionButton-cooperative");
                    object t = Unity.Get(copy, "transform");
                    int after = (int)Unity.Call(Unity.Get(settings, "transform"), "GetSiblingIndex");
                    Unity.Call(t, "SetSiblingIndex", after + 2); // below MULTIPLAYER
                    button = Unity.Call(copy, "GetComponent", AccessTools.TypeByName("BattleTech.UI.HBSDOTweenButton"));
                    object menu = __instance;
                    Unity.OnClick(button, () =>
                    {
                        try { Unity.Call(menu, "ReceiveButtonPress", "Cancel"); } catch { } // closes the options menu
                        CoopMenu.Open();
                    });
                    SetLabel.Invoke(null, new object[] { button, "COOP" });
                    Buttons.Add(__instance, button);
                    Log.Info("COOP button added to the options menu");
                }
                Unity.Call(Unity.Get(button, "gameObject"), "SetActive", true);
                Added = true;
                if (CoopCore.Settings.HideMultiplayerButton)
                {
                    // UCU shows it again on every refresh (RefreshCampaignButtons), so hide it after each one.
                    object mp = MultiplayerField?.GetValue(__instance);
                    if (Unity.Alive(mp)) { Unity.Call(Unity.Get(mp, "gameObject"), "SetActive", false); HidMultiplayer = true; }
                }
            }
            catch (Exception e)
            {
                _failed = true;
                Log.Error("could not add the COOP button; click the players list to open COOP", e);
            }
        }
    }

    /// <summary>
    /// Load a save and you're hosting (AutoHost): on the ship, once a campaign is loaded, the mod opens the co-op
    /// session exactly as the MULTIPLAYER panel's Open would (a friends-only Steam lobby, so "Invite to Game" in
    /// Steam works). Once per loaded campaign; closing the session yourself isn't undone. A battle save reopens it
    /// by itself (AnyBattleSavePatch).
    /// </summary>
    internal static class AutoHost
    {
        static SimGameState _triedFor;

        /// <param name="noWait">A contract is starting (HostBeforeContractPatch): host now or never. No callsign
        /// popup (the Steam name is used, as UCU suggests) and no waiting for the ship to stop moving.</param>
        internal static bool TryHost(string why, bool noWait = false)
        {
            GameInstance game = UnityGameInstance.BattleTechGame;
            SimGameState sim = game?.Simulation;
            if (sim == null || game.Combat != null || CampaignSessionHost.Active != null || CampaignPermissions.IsClient) return CampaignSessionHost.Active != null;
            if (!CoopModes.On(sim.IsCareerMode())) return false; // that mode's co-op mod (CampaignCoop / CareerCoop) isn't installed
            if (!noWait && (sim.TravelState == SimGameTravelStatus.TRANSITION_ANIMATING || sim.IsTransitionAnimating())) return false;
            if (!ProfileReady(why, noWait)) return false;
            try
            {
                // As CampaignMultiplayerPanel.OpenSession: a local-only (Steam/direct) server, up to MaxPlayers (4), join requests gated.
                object factory = GameServerConfigurationFactory.Create(sim.CompanyName, Guid.NewGuid().ToString(), ProfileManager.Instance.ActiveSession);
                factory = Unity.Call(factory, "SetLocalOnly", true);
                factory = Unity.Call(factory, "SetMaxPlayers", CoopRules.SessionSize(CoopCore.Settings.MaxPlayers));
                factory = Unity.Call(factory, "SetJoinGate", true);
                object config = Unity.Call(factory, "ToConfiguration");
                CampaignDirect("EnableCampaignDirect");
                Unity.CallStatic(typeof(CampaignSessionHost), "Open", config);
                Log.Info("hosting started (" + why + "): friends can be invited from Steam or join by Direct Address");
                return true;
            }
            catch (Exception e)
            {
                CampaignDirect("ReleaseCampaignDirect");
                Log.Error("could not start hosting (" + why + ")", e);
                return false;
            }
        }

        static readonly Type CampaignProfileType = AccessTools.TypeByName("BattleTech.UI.CampaignProfile");
        static bool _askedForCallsign;

        /// <summary>
        /// UCU's server needs a multiplayer profile (a callsign), which UCU only asks for when its MULTIPLAYER panel opens,
        /// and COOP replaces that panel: with no profile yet, hosting failed (found by the unattended self test,
        /// 2026-12-11). So ask the way UCU does (CampaignProfile.Ensure: its CHOOSE A CALLSIGN popup), once, and host as
        /// soon as it is chosen. The unattended self test takes UCU's default callsign instead of waiting for a click.
        /// </summary>
        static bool ProfileReady(string why, bool noWait = false)
        {
            if (CampaignProfileType == null) return true; // an older UCU: let it try
            if ((bool)AccessTools.Property(CampaignProfileType, "Ready").GetValue(null, null)) return true;
            if (AutoTest.Running || noWait)
            {
                string callsign = AccessTools.Method(CampaignProfileType, "DefaultCallsign")?.Invoke(null, null) as string;
                ProfileManager.Instance.CreateLocalProfile(string.IsNullOrEmpty(callsign) ? "Commander" : callsign);
                Log.Info("no multiplayer profile: made one with UCU's default callsign (your Steam name) " + (noWait ? "so the starting battle is joinable" : "for the unattended self test"));
                return (bool)AccessTools.Property(CampaignProfileType, "Ready").GetValue(null, null);
            }
            if (_askedForCallsign) return false;
            _askedForCallsign = true;
            Log.Info("no multiplayer profile yet: asking for a callsign (UCU's own popup), then hosting");
            Action after = () => { _askedForCallsign = false; TryHost(why + ", callsign chosen"); };
            AccessTools.Method(CampaignProfileType, "Ensure").Invoke(null, new object[] { after });
            return false;
        }

        // BattleTech.UI.GameBrowser is a Unity type: its static calls go by name.
        static void CampaignDirect(string method) => AccessTools.Method(AccessTools.TypeByName("BattleTech.UI.GameBrowser"), method).Invoke(null, null);

        static SimGameState _sentFor;

        internal static void Tick(SimGameState sim)
        {
            GameInstance game = UnityGameInstance.BattleTechGame;
            bool moving = sim.TravelState == SimGameTravelStatus.TRANSITION_ANIMATING || sim.IsTransitionAnimating();
            KeepTeamOnLoad(sim, moving);
            if (!CoopModes.On(sim.IsCareerMode())) return;
            if (!CoopRules.ShouldAutoHost(CoopCore.Settings.AutoHost, ReferenceEquals(sim, _triedFor), sim.UXAttached, game?.Combat != null,
                    CampaignPermissions.IsClient, CampaignSessionHost.Active != null, moving)) return;
            _triedFor = sim;
            TryHost("campaign loaded");
        }

        /// <summary>
        /// The host loaded another save while the friend is connected: UCU keeps the session (loading never closes it)
        /// but only sends the guest the campaign when something on the ship changes. Send it as soon as the new
        /// campaign is up, so the friend follows the load at once.
        /// </summary>
        static void KeepTeamOnLoad(SimGameState sim, bool moving)
        {
            try
            {
                CampaignSessionHost host = CampaignSessionHost.Active;
                bool connected = host != null && host.GetRoster().Any(r => r != null && r.connected);
                if (!CoopRules.ShouldResendCampaign(host != null, connected, _sentFor != null, ReferenceEquals(sim, _sentFor), sim.UXAttached, moving))
                {
                    if (host != null && sim.UXAttached && !moving) _sentFor = sim;
                    return;
                }
                _sentFor = sim;
                host.MarkDirty();
                Log.Info("another save was loaded with a friend connected: sending them the new campaign");
            }
            catch (Exception e)
            {
                _sentFor = sim;
                Log.Error("could not send the newly loaded campaign to the guest", e);
            }
        }
    }

    /// <summary>
    /// Friends you invite are let in without the MULTIPLAYER panel's approval (AutoAcceptJoins): any join request that
    /// isn't from a banned player is accepted. UCU still refuses joins mid-battle unless the player may rejoin or take
    /// the Player 2 seat (AnyBattleSavePatch).
    /// </summary>
    [HarmonyPatch(typeof(CampaignSessionHost), "OnRequestArrived")]
    internal static class AutoAcceptJoinPatch
    {
        static void Postfix(CampaignSessionHost __instance, CampaignJoinGate.PendingJoin pending)
        {
            if (pending == null) return;
            try
            {
                CampaignSidecar sidecar = Player2Seat.SidecarRef(__instance);
                if (!CoopRules.ShouldAutoAccept(CoopCore.Settings.AutoAcceptJoins, pending.PlayerID, sidecar != null && sidecar.Banned(pending.PlayerID))) return;
                IGameServer server = Player2Seat.ServerRef(__instance);
                if (server?.JoinGate == null) return;
                server.JoinGate.Accept(pending.PlayerID);
                Log.Info("join accepted: " + pending.PlayerHandle + " (" + pending.PlayerID + ")");
            }
            catch (Exception e)
            {
                Log.Error("could not accept a join request", e);
            }
        }
    }
}

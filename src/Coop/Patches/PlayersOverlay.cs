using System;
using System.Collections.Generic;
using System.Linq;
using BattleTech;
using BattleTech.Network;
using BattleTech.Network.Server;
using UnityEngine;

using Mods.BattletechUCU.Shared;

namespace Mods.BattletechUCU.Coop.Patches
{
    /// <summary>
    /// The PARTY panel while you play co-op (ShowPlayersOverlay): each player's colour, name and Mechs, at the main menu
    /// (while the party waits there), on the ship and in battle, for host and guest. It is a FloatingPanel (src/Common,
    /// the same code as BattleLog's window): transparent until you point at it, then a white outline and a header; drag
    /// the header to move it (it snaps to an edge or corner), the corner button sends it to the next corner, the dash
    /// collapses it to a PARTY tab (click the tab to open it again). The main menu, the ship and battle each remember
    /// their own place and whether it is collapsed (Unity PlayerPrefs). Under the list: COOP opens the COOP window, and in
    /// the solo test's battles PLAY AS PLAYER n switches which pretend player you command. Everything by mouse; no keys.
    /// Only reads game state; never touches the battle. Any error switches it off for the session (logged).
    /// </summary>
    internal sealed class PlayersOverlay : MonoBehaviour
    {
        static PlayersOverlay _instance;
        internal static bool Exists => _instance != null;
        static bool _failed;

        /// <summary>Every frame from Invite.Tick: create the overlay once.</summary>
        internal static void Ensure()
        {
            if (_instance != null || _failed || !CoopCore.Settings.ShowPlayersOverlay) return;
            try
            {
                var go = new GameObject("BattletechUCU.Coop.PlayersOverlay");
                DontDestroyOnLoad(go);
                _instance = go.AddComponent<PlayersOverlay>();
                Log.Info("players overlay ready (PARTY: point at it to move, send to a corner or collapse it; ShowPlayersOverlay)");
            }
            catch (Exception e)
            {
                _failed = true;
                Log.Error("could not create the players overlay; the Cooperative menu still lists players", e);
            }
        }

        // The place before the player moves it: mod.json PlayersOverlayLeftPercent/TopPercent, or the single place an
        // older version saved (Mods.BattletechUCU.Coop.PlayersX/Y) on every screen.
        const string OldPrefX = "Mods.BattletechUCU.Coop.PlayersX", OldPrefY = "Mods.BattletechUCU.Coop.PlayersY";
        FloatingPanel _panel;

        FloatingPanel Panel()
        {
            if (_panel != null) return _panel;
            Vector2 at = new Vector2(Mathf.Clamp(CoopCore.Settings.PlayersOverlayLeftPercent, 0, 100) / 100f, Mathf.Clamp(CoopCore.Settings.PlayersOverlayTopPercent, 0, 100) / 100f);
            try { if (PlayerPrefs.HasKey(OldPrefX)) at = new Vector2(PlayerPrefs.GetFloat(OldPrefX), PlayerPrefs.GetFloat(OldPrefY)); }
            catch (Exception e) { Log.Error("players list: could not read its old saved place", e); }
            _panel = new FloatingPanel("Mods.BattletechUCU.Coop.Party", "PARTY", at);
            return _panel;
        }

        GUIStyle _style, _button;
        List<(int colour, string text)> _rows = new List<(int colour, string text)>();
        bool _show;
        float _refreshAt;

        void Refresh()
        {
            GameInstance game = UnityGameInstance.BattleTechGame;
            bool inSession = CampaignSessionHost.Active != null || CampaignPermissions.IsClient;
            bool inGame = game != null && (game.Simulation != null || game.Combat != null);
            bool loading = Unity.LoadingCurtainUp();
            var players = inSession && !loading ? CoopMenu.Players() : new List<CoopRules.SessionPlayer>(); // the main menu too: the party waits there
            _show = CoopRules.ShowPlayersOverlay(CoopCore.Settings.ShowPlayersOverlay, inSession, inGame, loading, players.Count);
            if (!_show) return;
            _rows = CoopRules.PartyRows(Enumerable.Range(1, LanceSplit.MaxPlayers).Select(n => Seat(n, players, game)).ToList());
        }

        /// <summary>One seat of the PARTY panel (owner, 2026-12-11): P1-P4, Steam id, the Mechs they pilot, in its colour.</summary>
        static CoopRules.PartySeat Seat(int n, List<CoopRules.SessionPlayer> players, GameInstance game)
        {
            CoopPages.SeatInfo info = CoopPages.SeatAt(n, players);
            string id = info.Id;
            string name = info.Name;
            if (n == 1 && id == null)
            {
                // Not hosting yet: P1 is this player.
                id = CoopMenu.LocalId;
                name = game?.ProfileManager?.ActiveSession?.Callsign ?? "You";
            }
            return new CoopRules.PartySeat
            {
                Seat = n,
                Colour = CoopMenu.SeatColour(n),
                Name = name,
                SteamId = info.Pretend ? null : SteamIds.Of(id),
                Host = n == 1,
                You = id != null && id == CyclePlayers.ActingId,
                Away = name != null && n >= 2 && !info.Here,
                Pretend = info.Pretend,
                Mechs = name == null ? new List<string>() : MechsOf(n, game),
                Busy = id == null ? null : CheckOutSync.TextFor(id),
            };
        }

        /// <summary>The Mechs a seat pilots: in battle the lance Mechs its player commands (with their MechWarriors); on the
        /// ship the bay Mechs COOP > MECHS gave the seat.</summary>
        static List<string> MechsOf(int seat, GameInstance game)
        {
            var mechs = new List<string>();
            CombatGameState combat = game?.Combat;
            if (combat != null)
            {
                for (int slot = 0; slot < CoopMenu.LanceSize(combat); slot++)
                {
                    AbstractActor a = MechOwnership.ActorInSlot(combat, slot);
                    if (a == null) continue;
                    int owner = MechOwnership.PlayerOf(combat, a);
                    if ((owner == 0 ? 1 : owner) != seat) continue; // nobody's Mech is the host's
                    string pilot = a.GetPilot()?.Callsign;
                    mechs.Add((a.Nickname ?? a.DisplayName) + (string.IsNullOrEmpty(pilot) ? "" : " (" + pilot + ")"));
                }
                return mechs;
            }
            SimGameState sim = game?.Simulation;
            if (sim == null) return mechs;
            foreach (var kv in sim.ActiveMechs.OrderBy(k => k.Key))
            {
                MechDef m = kv.Value;
                if (m == null || string.IsNullOrEmpty(m.GUID) || LanceSplit.Gear.SeatOf(false, m.GUID) != seat) continue;
                mechs.Add(m.Description?.UIName ?? m.Name);
            }
            return mechs;
        }

        void OnGUI()
        {
            FloatingPanel panel = Panel();
            if (!CoopModes.OnForCurrentGame()) { panel.Hide(); return; }
            try
            {
                if (Time.unscaledTime >= _refreshAt)
                {
                    _refreshAt = Time.unscaledTime + 0.5f;
                    Refresh();
                }
                if (!_show || CoopWindow.IsOpen) { panel.Hide(); return; }
                GameInstance game = UnityGameInstance.BattleTechGame;
                CombatGameState combat = game?.Combat;
                panel.Screen = CoopRules.OverlayScreenKey(combat != null, game?.Simulation != null);

                // The COOP window's look (CoopLook: the game's palette and font), at the list's smaller size.
                CoopLook.Begin();
                int font = Mathf.Clamp(UnityEngine.Screen.height / 75, 12, 22);
                if (_style == null || _style.font != CoopLook.Label.font || _style.fontSize != font)
                {
                    _style = new GUIStyle(CoopLook.Label) { alignment = TextAnchor.MiddleLeft, fontSize = font, padding = new RectOffset(0, 0, 0, 0), wordWrap = false };
                    _button = new GUIStyle(CoopLook.Button) { fontSize = Mathf.RoundToInt(font * 0.85f) };
                }

                bool switcher = combat != null && CyclePlayers.Active(combat);
                // Each row: a player's badge (CoopLook.Badge: an M-wide square, 1 px white border) in its own space, then
                // the text, so the badge never sits on the letters.
                float rowH = Mathf.Ceil(_style.CalcSize(new GUIContent("M")).y);
                float badgeW = CoopRules.BadgeSide(CoopLook.MWidth(_style)) + CoopRules.BadgeGap(CoopLook.MWidth(_style));
                const float padX = 10, padY = 6, gap = 4f;
                float textW = 0;
                foreach (var r in _rows) textW = Mathf.Max(textW, (r.colour >= 0 ? badgeW : 0) + _style.CalcSize(new GUIContent(r.text)).x);
                float buttonH = font * 1.9f;
                float width = Mathf.Max(Mathf.Ceil(textW) + 2 * padX, font * (switcher ? 17f : 8f));
                float listH = _rows.Count * rowH + 2 * padY;

                Rect? content = panel.Draw(new Vector2(width, listH + gap + buttonH + padY), font);
                if (content == null) return; // collapsed to its PARTY tab
                Rect area = content.Value;

                float y = area.y + padY;
                foreach (var r in _rows)
                {
                    float x = area.x + padX;
                    var line = new Rect(x, y, area.xMax - padX - x, rowH);
                    if (r.colour >= 0) x += CoopLook.Badge(line, x, r.colour, _style);
                    GUI.Label(new Rect(x, y, area.xMax - padX - x, rowH), r.text, _style);
                    y += rowH;
                }

                // The buttons: COOP opens the window; in the solo test's battles, switch who you command.
                var buttons = new Rect(area.x + padX, area.y + listH + gap, area.width - 2 * padX, buttonH);
                float bw = switcher ? (buttons.width - gap) * 0.38f : buttons.width;
                if (CoopLook.Btn(new Rect(buttons.x, buttons.y, bw, buttons.height), "COOP", true, true, _button)) CoopMenu.Open();
                if (switcher)
                {
                    string other = "P" + CoopRules.NextPlayer(CyclePlayers.ActingPlayer, CyclePlayers.Count);
                    if (CoopLook.Btn(new Rect(buttons.x + bw + gap, buttons.y, buttons.width - bw - gap, buttons.height), "PLAY AS " + other, true, false, _button)) CyclePlayers.Switch();
                }
            }
            catch (Exception e)
            {
                _failed = true;
                enabled = false;
                panel.Off();
                Log.Error("the players overlay failed and is off for this session", e);
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using BattleTech;
using BattleTech.Network;
using BattleTech.Network.Server;
using UnityEngine;
using UnityEngine.UI;

using Mods.BattletechUCU.Shared;

namespace Mods.BattletechUCU.Coop.Patches
{
    /// <summary>
    /// The players on screen while you play co-op (ShowPlayersOverlay; left edge, halfway down at first): each player's
    /// colour, name and Mechs, on the ship and in battle, for host and guest. Drag the handle bar on top to move it
    /// anywhere (on the Argo/Leopard it may cover something); the spot is remembered in the game's own preferences
    /// (Unity PlayerPrefs) for the next time. Under the list: COOP opens the COOP window, and in the solo test's battles
    /// PLAY AS PLAYER 2 / 1 switches which pretend player you command. Everything by mouse; no keys. Drawn with Unity's
    /// immediate-mode GUI on its own object that survives scene loads, so it needs no game screen to hang off. Only reads
    /// game state; never touches the battle. Any error switches it off for the session (logged), the game is unaffected.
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
                Log.Info("players overlay ready (in co-op; drag its handle to move it; ShowPlayersOverlay)");
            }
            catch (Exception e)
            {
                _failed = true;
                Log.Error("could not create the players overlay; the Cooperative menu still lists players", e);
            }
        }

        GUIStyle _style;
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
            string me = CyclePlayers.ActingId;
            var rows = players.Select((p, i) => (p.Name, CoopMenu.ColourOf(p.Id, i), p.Host, p.Id == me, (IList<int>)CoopMenu.MechsOf(p.Id))).ToList();
            _rows = CoopRules.PlayersOverlayRows(rows);
        }

        const string PrefX = "Mods.BattletechUCU.Coop.PlayersX", PrefY = "Mods.BattletechUCU.Coop.PlayersY";
        Vector2? _at;               // top-left, as a fraction of the screen (remembered between game sessions)
        Vector2 _grab;              // mouse offset inside the handle while dragging
        bool _dragging;
        GUIStyle _handle, _button;

        Vector2 Home()
        {
            if (_at != null) return _at.Value;
            Vector2 at = new Vector2(Mathf.Clamp(CoopCore.Settings.PlayersOverlayLeftPercent, 0, 95) / 100f, Mathf.Clamp(CoopCore.Settings.PlayersOverlayTopPercent, 0, 95) / 100f);
            try { if (PlayerPrefs.HasKey(PrefX)) at = new Vector2(PlayerPrefs.GetFloat(PrefX), PlayerPrefs.GetFloat(PrefY)); }
            catch (Exception e) { Log.Error("players list: could not read its saved position", e); }
            _at = at;
            return at;
        }

        void Remember(Vector2 at)
        {
            _at = at;
            try { PlayerPrefs.SetFloat(PrefX, at.x); PlayerPrefs.SetFloat(PrefY, at.y); PlayerPrefs.Save(); }
            catch (Exception e) { Log.Error("players list: could not save its position", e); }
        }

        GameObject _catcher;
        RectTransform _catchRect;

        /// <summary>
        /// An invisible uGUI image under the list and its buttons: IMGUI doesn't stop clicks, so without it a click on
        /// PLAY AS could also reach the battlefield or a ship button underneath.
        /// </summary>
        void Catch(Rect r, bool on)
        {
            if (_catcher == null && on)
            {
                _catcher = new GameObject("BattletechUCU.Coop.PlayersClickCatcher");
                DontDestroyOnLoad(_catcher);
                Canvas canvas = _catcher.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 31999;
                _catcher.AddComponent<GraphicRaycaster>();
                var img = new GameObject("Area");
                img.transform.SetParent(_catcher.transform, false);
                Image image = img.AddComponent<Image>();
                image.color = new Color(0, 0, 0, 0);
                image.raycastTarget = true;
                _catchRect = image.rectTransform;
                _catchRect.anchorMin = _catchRect.anchorMax = _catchRect.pivot = Vector2.zero;
            }
            if (_catcher == null) return;
            if (_catcher.activeSelf != on) _catcher.SetActive(on);
            if (!on) return;
            _catchRect.anchoredPosition = new Vector2(r.x, Screen.height - r.yMax);
            _catchRect.sizeDelta = new Vector2(r.width, r.height);
        }

        void OnGUI()
        {
            if (!CoopModes.OnForCurrentGame()) return;
            try
            {
                if (Time.unscaledTime >= _refreshAt)
                {
                    _refreshAt = Time.unscaledTime + 0.5f;
                    Refresh();
                }
                if (!_show || CoopWindow.IsOpen) { _dragging = false; if (Event.current.type == EventType.Repaint) Catch(default(Rect), false); return; }
                // The COOP window's look (CoopLook: the game's palette and font), at the list's smaller size.
                CoopLook.Begin();
                int font = Mathf.Clamp(Screen.height / 75, 12, 22);
                if (_style == null || _style.font != CoopLook.Label.font || _style.fontSize != font)
                {
                    _style = new GUIStyle(CoopLook.Label) { alignment = TextAnchor.MiddleLeft, fontSize = font, padding = new RectOffset(0, 0, 0, 0), wordWrap = false };
                    _handle = new GUIStyle(CoopLook.MutedLine) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(font * 0.8f) };
                    _button = new GUIStyle(CoopLook.Button) { fontSize = Mathf.RoundToInt(font * 0.85f) };
                }

                CombatGameState combat = UnityGameInstance.BattleTechGame?.Combat;
                bool switcher = combat != null && CyclePlayers.Active(combat);
                // Each row: a player's badge (CoopLook.Badge: an M-wide square, 1 px white border) in its own space, then
                // the text, so the badge never sits on the letters.
                float rowH = Mathf.Ceil(_style.CalcSize(new GUIContent("M")).y);
                float badgeW = CoopRules.BadgeSide(CoopLook.MWidth(_style)) + CoopRules.BadgeGap(CoopLook.MWidth(_style));
                const float padX = 10, padY = 6;
                float textW = 0;
                foreach (var r in _rows) textW = Mathf.Max(textW, (r.colour >= 0 ? badgeW : 0) + _style.CalcSize(new GUIContent(r.text)).x);
                Vector2 size = new Vector2(Mathf.Ceil(textW) + 2 * padX, _rows.Count * rowH + 2 * padY);
                float handleH = font * 1.3f, buttonH = font * 1.9f, gap = 4f;
                float width = Mathf.Max(size.x, font * (switcher ? 17f : 8f));
                float height = handleH + size.y + gap + buttonH;

                Vector2 frac = Home();
                var at = new Vector2(Mathf.Clamp(frac.x * Screen.width, 0, Mathf.Max(0, Screen.width - width)),
                                     Mathf.Clamp(frac.y * Screen.height, 0, Mathf.Max(0, Screen.height - height)));
                var handle = new Rect(at.x, at.y, width, handleH);
                var list = new Rect(at.x, handle.yMax, width, size.y);
                var buttons = new Rect(at.x, list.yMax + gap, width, buttonH);
                if (Event.current.type == EventType.Repaint) Catch(new Rect(at.x, at.y, width, height), true);

                // The handle: drag it to move the list. Shown as a grip bar.
                Event e = Event.current;
                if (e.type == EventType.MouseDown && e.button == 0 && handle.Contains(e.mousePosition)) { _dragging = true; _grab = e.mousePosition - at; e.Use(); }
                else if (e.type == EventType.MouseDrag && _dragging)
                {
                    Vector2 to = e.mousePosition - _grab;
                    _at = new Vector2(to.x / Mathf.Max(1, Screen.width), to.y / Mathf.Max(1, Screen.height));
                    e.Use();
                }
                else if ((e.type == EventType.MouseUp || e.rawType == EventType.MouseUp) && _dragging) { _dragging = false; Remember(_at ?? frac); e.Use(); }
                CoopLook.Box(handle, CoopLook.Band);
                CoopLook.Outline(handle, CoopLook.Line, 1);
                GUI.Label(handle, "\u2261  \u2261  \u2261", _handle);

                CoopLook.Box(list, CoopLook.Panel);
                CoopLook.Outline(list, CoopLook.Line, 1);
                float y = list.y + padY;
                foreach (var r in _rows)
                {
                    float x = list.x + padX;
                    var line = new Rect(x, y, list.xMax - padX - x, rowH);
                    if (r.colour >= 0) x += CoopLook.Badge(line, x, r.colour, _style);
                    GUI.Label(new Rect(x, y, list.xMax - padX - x, rowH), r.text, _style);
                    y += rowH;
                }

                // The buttons: COOP opens the window; in the solo test's battles, switch who you command.
                float bw = switcher ? (width - gap) * 0.38f : width;
                if (CoopLook.Btn(new Rect(buttons.x, buttons.y, bw, buttons.height), "COOP", true, true, _button)) CoopMenu.Open();
                if (switcher)
                {
                    string other = "PLAYER " + CoopRules.NextPlayer(CyclePlayers.ActingPlayer, CyclePlayers.Count);
                    if (CoopLook.Btn(new Rect(buttons.x + bw + gap, buttons.y, width - bw - gap, buttons.height), "PLAY AS " + other, true, false, _button)) CyclePlayers.Switch();
                }
            }
            catch (Exception e)
            {
                _failed = true;
                enabled = false;
                if (_catcher != null) _catcher.SetActive(false);
                Log.Error("the players overlay failed and is off for this session", e);
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using BattleTech;
using BattleTech.UI;
using BattleTech.UI.TMProWrapper;
using HBS;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static Mods.BattletechUCU.Coop.Patches.CoopPages;

using Mods.BattletechUCU.Shared;

namespace Mods.BattletechUCU.Coop.Patches
{
    /// <summary>
    /// The COOP screen, built from the game's own Settings menu so it looks and works like it: the Settings frame
    /// (uixPrfPanl_settingsMenu: the left column of tab buttons under its header, the right panel's title, the bottom bar
    /// and its buttons), the Video page's sub-tab bar (uixPrfPanl_STG_videoModule's tabBar, as BASIC / ADVANCED), and the
    /// Game page's scroll area, section titles, checkboxes and rows (uixPrfPanl_STG_gameModule). The prefabs are loaded
    /// from the game's Resources and copied; the copies have the game's menu behaviours removed, and every button is
    /// wired to COOP's own actions (CoopPages), so nothing in the game's Settings is touched.
    ///
    /// The content is rebuilt from CoopPages whenever it changes (checked a few times a second). Text that doesn't fit
    /// scrolls (Marquee). If any of it can't be built, COOP uses the IMGUI CoopWindow, which shows the same pages.
    /// </summary>
    internal sealed class CoopScreen : MonoBehaviour
    {
        const string ShellPrefab = "UIModules/Global/uixPrfPanl_settingsMenu";
        const string GamePrefab = "UIModules/SettingsMenus/uixPrfPanl_STG_gameModule";
        const string VideoPrefab = "UIModules/SettingsMenus/uixPrfPanl_STG_videoModule";

        static CoopScreen _instance;
        static bool _failed;

        internal static bool IsOpen => _instance != null && _instance._open;

        /// <summary>Opens the screen on a tab. False if it can't be built (the caller uses the IMGUI window).</summary>
        internal static bool Open(Tab tab, bool career, MainMenu menu)
        {
            if (_failed) return false;
            try
            {
                if (_instance == null)
                {
                    var go = new GameObject("BattletechUCU.Coop.CoopScreen");
                    DontDestroyOnLoad(go);
                    _instance = go.AddComponent<CoopScreen>();
                    _instance.Build();
                }
                _instance.Show(tab, career, menu);
                return true;
            }
            catch (Exception e)
            {
                _failed = true;
                Log.Error("could not build the COOP screen from the game's Settings menu; using the COOP window", e);
                if (_instance != null) { Destroy(_instance.gameObject); _instance = null; }
                return false;
            }
        }

        /// <summary>DevShots only: open on a tab and sub-tab.</summary>
        /// <summary>Closes the COOP screen (the unattended self test, after its screenshot).</summary>
        internal static void CloseForDev() { if (_instance != null && _instance._open) _instance.Hide(); }

        internal static bool ShowForDev(Tab tab, int sub, MainMenu menu)
        {
            if (!Open(tab, false, menu)) return false;
            _instance.Pick(tab, sub, force: true);
            return true;
        }

        bool _open, _career;
        MainMenu _mainMenu;
        Tab _tab;
        int _sub;
        string _confirm, _shown;
        float _refreshAt;
        List<Page> _pages = new List<Page>();

        // ---------------------------------------------------------------- the game's pieces

        GameObject _root;               // our canvas
        RectTransform _shell;           // the Settings frame
        HBSRadioSet _nav, _subBar;
        HBSButton _navTemplate, _subTemplate, _buttonTemplate;
        GameObject _sectionTemplate, _toggleTemplate;
        LocalizableText _textTemplate, _rightTitle, _status;
        RectTransform _subBarRect, _scrollRect, _content, _bottomBar;
        ScrollRect _scroll;
        readonly Dictionary<Tab, HBSButton> _tabButtons = new Dictionary<Tab, HBSButton>();
        readonly List<HBSButton> _subButtons = new List<HBSButton>();
        readonly List<GameObject> _footer = new List<GameObject>();

        void Build()
        {
            GameObject shellPrefab = Resources.Load<GameObject>(ShellPrefab), gamePrefab = Resources.Load<GameObject>(GamePrefab), videoPrefab = Resources.Load<GameObject>(VideoPrefab);
            if (shellPrefab == null || gamePrefab == null || videoPrefab == null)
                throw new InvalidOperationException("a Settings prefab is missing (" + ShellPrefab + ": " + (shellPrefab != null) + ", " + GamePrefab + ": " + (gamePrefab != null) + ", " + VideoPrefab + ": " + (videoPrefab != null) + ")");

            // Our own top-most canvas, scaled like the game's UI.
            _root = new GameObject("Canvas");
            _root.transform.SetParent(transform, false);
            Canvas canvas = _root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 31000;
            CopyScaler(_root.AddComponent<CanvasScaler>());
            _root.AddComponent<GraphicRaycaster>();

            // Copies are made under an inactive holder, so the game's menu behaviours never wake up; they're removed first.
            var holder = new GameObject("Holder");
            holder.SetActive(false);
            holder.transform.SetParent(_root.transform, false);
            GameObject shell = Instantiate(shellPrefab, holder.transform, false);
            GameObject game = Instantiate(gamePrefab, holder.transform, false);
            GameObject video = Instantiate(videoPrefab, holder.transform, false);
            foreach (GameObject g in new[] { shell, game, video })
            {
                foreach (UIModule m in g.GetComponentsInChildren<UIModule>(true)) DestroyImmediate(m);
                StripTweens(g);
            }

            // The frame: full screen, the game's dim overlay catches clicks behind it.
            _shell = (RectTransform)shell.transform;
            _shell.SetParent(_root.transform, false);
            Stretch(_shell);
            var group = shell.GetComponent<CanvasGroup>();
            if (group != null) { group.alpha = 1; group.interactable = true; group.blocksRaycasts = true; }

            Transform panel = Need(_shell, "OBJ_settingsPanel");
            Text(Need(panel, "headerTitleText"), "COOP");
            Text(Need(panel, "OBJ_LeftPanel").Find("headerBG/headerTitle"), "MENU");
            // Settings-only controls: language, date format, privacy policy.
            foreach (string gone in new[] { "languageSelectDropdown", "dateFormatSelectDropdown", "PrivacyPolicyLink" })
            {
                Transform t = Deep(_shell, gone);
                if (t != null) DestroyImmediate(t.gameObject);
            }
            // The back arrow closes COOP, as it closes Settings.
            Transform back = Deep(panel, "OBJ_closeButton (1)");
            if (back != null)
            {
                foreach (Graphic g in back.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = true;
                back.gameObject.AddComponent<Button>().onClick.AddListener(Hide);
            }
            _rightTitle = Need(Need(panel, "OBJ_RightPanel"), "headerTitle-ChangeWithSelection").GetComponent<LocalizableText>();

            // The tab column: one of the game's tab buttons is the template for ours.
            Transform menuButtons = Need(panel, "menuButtons");
            _nav = menuButtons.GetComponent<HBSRadioSet>();
            _nav.HaveInitialButtonSet = false;
            _nav.ClearRadioButtons();
            var tabs = menuButtons.Cast<Transform>().Where(t => t.name.StartsWith("uixPrfBttn_BASE_TabMedium", StringComparison.Ordinal)).ToList();
            _navTemplate = (tabs.FirstOrDefault(t => t.name.EndsWith("-game", StringComparison.Ordinal)) ?? tabs.First()).GetComponent<HBSButton>();
            foreach (Transform t in tabs) if (t != _navTemplate.transform) DestroyImmediate(t.gameObject);
            _navTemplate.gameObject.SetActive(false);
            foreach (Tab tab in Enum.GetValues(typeof(Tab)))
            {
                Tab chosen = tab;
                HBSButton b = Instantiate(_navTemplate.gameObject, menuButtons, false).GetComponent<HBSButton>();
                b.gameObject.name = "coop-tab-" + tab;
                SetButtonText(b, TabName(tab));
                b.OnClicked.AddListener(() => Pick(chosen, 0));
                if (b is HBSToggle toggle) toggle.SetParent(_nav);
                _tabButtons[tab] = b;
            }

            // The page under the right panel's header: the Game page's place, its scroll area, and the Video sub-tab bar.
            RectTransform page = (RectTransform)game.transform;
            page.SetParent(Need(_shell, "Representation"), false);
            page.gameObject.name = "coop-page";
            Transform rep = Need(page, "Representation");
            _scroll = Need(rep, "gameplay_scroll").GetComponent<ScrollRect>();
            _scrollRect = (RectTransform)_scroll.transform;
            _content = _scroll.content;

            // Templates from the Game page: a section title, a checkbox row, and the label text in it.
            Transform columnA = Need(_content, "ColumnA");
            var templates = new GameObject("Templates");
            templates.SetActive(false);
            templates.transform.SetParent(_root.transform, false);
            _sectionTemplate = Need(columnA, "txt_CinOptionsTitle (1)").gameObject;
            _sectionTemplate.transform.SetParent(templates.transform, false);
            _toggleTemplate = Need(columnA, "zoomNewContactsToggle").gameObject;
            _toggleTemplate.transform.SetParent(templates.transform, false);
            _textTemplate = Need(columnA, "zoomNewContactsTitleText").GetComponent<LocalizableText>();
            _textTemplate.transform.SetParent(templates.transform, false);
            foreach (Transform t in _content.Cast<Transform>().ToList()) DestroyImmediate(t.gameObject);
            // The rows take the scroll area's width (the Game page sized it to its widest row) and grow down.
            var fitter = _content.GetComponent<ContentSizeFitter>();
            if (fitter != null) { fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained; fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize; }
            _content.anchorMin = new Vector2(0, 1);
            _content.anchorMax = new Vector2(1, 1);
            _content.pivot = new Vector2(0.5f, 1);
            _content.offsetMin = new Vector2(0, _content.offsetMin.y);
            _content.offsetMax = new Vector2(0, _content.offsetMax.y);
            var layout = _content.GetComponent<VerticalLayoutGroup>();
            layout.childControlWidth = true;
            layout.childForceExpandWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandHeight = false;
            layout.spacing = 8;
            layout.padding = new RectOffset(18, 24, 8, 16);

            Transform bar = Need(video.transform, "tabBar");
            _subBarRect = (RectTransform)bar;
            _subBarRect.SetParent(rep, false);
            _subBar = bar.GetComponent<HBSRadioSet>();
            _subBar.HaveInitialButtonSet = false;
            _subBar.ClearRadioButtons();
            var subs = bar.Cast<Transform>().Where(t => t.GetComponent<HBSButton>() != null).ToList();
            _subTemplate = subs.First().GetComponent<HBSButton>();
            foreach (Transform t in subs) if (t != _subTemplate.transform) DestroyImmediate(t.gameObject);
            _subTemplate.gameObject.SetActive(false);

            // The bottom bar: one of its buttons is the template for every button COOP needs.
            _bottomBar = (RectTransform)Need(panel, "bottomBarButtons");
            _buttonTemplate = Need(_bottomBar, "uixPrfBttn_BASE_button2").GetComponent<HBSButton>();
            _buttonTemplate.transform.SetParent(templates.transform, false);
            foreach (Transform t in _bottomBar.Cast<Transform>().ToList())
                if (t.name != "bottomBar_BG") DestroyImmediate(t.gameObject);

            // The status line, right-aligned in the right panel's header.
            _status = Instantiate(_rightTitle.gameObject, _rightTitle.transform.parent, false).GetComponent<LocalizableText>();
            _status.gameObject.name = "coop-status";
            _status.alignment = TextAlignmentOptions.MidlineRight;
            _status.fontSize = _rightTitle.fontSize * 0.55f;
            Plain(_status, CoopLook.Grey);

            Destroy(holder);
            _root.SetActive(false);
            Log.Info("COOP screen built from the game's Settings menu (scaler " + Describe(_root.GetComponent<CanvasScaler>()) + ")");
        }

        /// <summary>The game's UI scaling, so the copied pieces come out the size they are in the game.</summary>
        static void CopyScaler(CanvasScaler mine)
        {
            CanvasScaler game = LazySingletonBehavior<UIManager>.HasInstance
                ? LazySingletonBehavior<UIManager>.Instance.GetComponentsInChildren<CanvasScaler>(true).FirstOrDefault(c => c.uiScaleMode == CanvasScaler.ScaleMode.ScaleWithScreenSize)
                : null;
            mine.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            mine.referenceResolution = game != null ? game.referenceResolution : new Vector2(1920, 1080);
            mine.screenMatchMode = game != null ? game.screenMatchMode : CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            mine.matchWidthOrHeight = game != null ? game.matchWidthOrHeight : 1f;
        }

        static string Describe(CanvasScaler c) => c.referenceResolution.x + "x" + c.referenceResolution.y + " " + c.screenMatchMode + " " + c.matchWidthOrHeight;

        /// <summary>DOTween animations on the copies would fade or move them on their own; the button states keep theirs.</summary>
        static void StripTweens(GameObject g)
        {
            foreach (MonoBehaviour m in g.GetComponents<MonoBehaviour>())
                if (m != null && m.GetType().Name == "DOTweenAnimation") DestroyImmediate(m);
            Transform rep = g.transform.Find("Representation");
            if (rep != null)
                foreach (MonoBehaviour m in rep.GetComponents<MonoBehaviour>())
                    if (m != null && m.GetType().Name == "DOTweenAnimation") DestroyImmediate(m);
        }

        static Transform Need(Transform root, string name)
        {
            Transform t = Deep(root, name);
            if (t == null) throw new InvalidOperationException("the game's Settings menu has no '" + name + "' under " + root.name);
            return t;
        }

        static Transform Deep(Transform root, string name)
        {
            if (root.name == name) return root;
            foreach (Transform c in root)
            {
                Transform t = Deep(c, name);
                if (t != null) return t;
            }
            return null;
        }

        static void Stretch(RectTransform r)
        {
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = Vector2.zero;
            r.offsetMax = Vector2.zero;
        }

        static void Text(Transform t, string text)
        {
            if (t == null) return;
            foreach (LocalizableText l in t.GetComponentsInChildren<LocalizableText>(true)) Set(l, text);
        }

        /// <summary>Our text, shown as written (the game would look it up in its translations).</summary>
        static void Set(LocalizableText t, string text)
        {
            t.SetAutoLocalize(false);
            t.SetText(text ?? "");
        }

        /// <summary>A copied text that keeps the colour we give it (the game's colour tracker would repaint it).</summary>
        static void Plain(LocalizableText t, Color colour)
        {
            foreach (MonoBehaviour m in t.GetComponents<MonoBehaviour>())
                if (m != null && (m is UIColorRefTracker || m.GetType().Name == "DOTweenAnimation")) DestroyImmediate(m);
            t.color = colour;
        }

        static void SetButtonText(HBSButton b, string text)
        {
            foreach (LocalizableText l in b.GetComponentsInChildren<LocalizableText>(true))
            {
                Set(l, text);
                var group = l.transform.parent.GetComponent<LayoutGroup>();
                if (group != null)
                {
                    group.enabled = false;
                    foreach (LayoutElement le in l.GetComponents<LayoutElement>()) DestroyImmediate(le);
                    Stretch(l.rectTransform);
                }
                l.textWrappingMode = TextWrappingModes.NoWrap;
                l.overflowMode = TextOverflowModes.Overflow;
                Marquee.Attach(l);
            }
        }

        // ---------------------------------------------------------------- showing

        void Show(Tab tab, bool career, MainMenu menu)
        {
            _career = career;
            _mainMenu = menu;
            _open = true;
            _root.SetActive(true);
            _shown = null;
            Pick(tab, 0, force: true);
        }

        void Hide()
        {
            _open = false;
            _confirm = null;
            if (_root != null) _root.SetActive(false);
        }

        void Pick(Tab tab, int sub, bool force = false)
        {
            if (!force && tab == _tab && sub == _sub) return;
            _tab = tab;
            _sub = sub;
            _confirm = null;
            _shown = null;
            _scroll.verticalNormalizedPosition = 1;
            Refresh();
        }

        void Update()
        {
            if (!_open) return;
            try
            {
                if (Unity.LoadingCurtainUp()) { Hide(); return; }
                if (Time.unscaledTime >= _refreshAt) Refresh();
            }
            catch (Exception e)
            {
                _failed = true;
                Hide();
                Log.Error("the COOP screen failed and is off for this session; COOP uses the COOP window", e);
            }
        }

        /// <summary>Esc closes COOP (read through IMGUI: the mod doesn't reference Unity's input module).</summary>
        void OnGUI()
        {
            if (!_open) return;
            Event e = Event.current;
            if (e != null && e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape) { Hide(); e.Use(); }
        }

        /// <summary>Rebuilds what changed: the tab column, the sub-tabs, the rows and the bottom bar.</summary>
        void Refresh()
        {
            _refreshAt = Time.unscaledTime + 0.4f;
            foreach (var pair in _tabButtons) if (pair.Value.gameObject.activeSelf) Mark(pair.Value, pair.Key == _tab);
            for (int i = 0; i < _subButtons.Count; i++) if (_subButtons[i] != null) Mark(_subButtons[i], i == _sub);
            if (!Shown(_tab)) { _tab = Tab.Players; _sub = 0; _shown = null; }
            _pages = CoopPages.Build(_tab, _career);
            if (_sub >= _pages.Count) _sub = 0;
            string signature = _tab + "/" + _sub + "/" + _confirm + "/" + InGame + "/" + (_mainMenu != null) + "\n" + Signature(_pages);
            Set(_status, Status());
            if (signature == _shown) return;
            bool samePage = _shown != null && _shown.StartsWith(_tab + "/" + _sub + "/", StringComparison.Ordinal);
            float keep = _scroll.verticalNormalizedPosition;
            _shown = signature;

            foreach (var pair in _tabButtons) pair.Value.gameObject.SetActive(Shown(pair.Key));
            _nav.OnRadioButtonSelected(_tabButtons[_tab], force: true);
            foreach (var pair in _tabButtons) Mark(pair.Value, pair.Key == _tab);
            Set(_rightTitle, TabName(_tab));

            BuildSubTabs();
            BuildRows(_pages.Count == 0 ? null : _pages[_sub]);
            BuildFooter();
            if (samePage) _scroll.verticalNormalizedPosition = keep;
        }

        void BuildSubTabs()
        {
            foreach (HBSButton b in _subButtons) if (b != null) { b.gameObject.SetActive(false); Destroy(b.gameObject); }
            _subButtons.Clear();
            _subBar.ClearRadioButtons();
            bool many = _pages.Count > 1;
            _subBarRect.gameObject.SetActive(many);
            // The scroll area takes the room under the sub-tab bar, or all of it when there is one sub-tab.
            _scrollRect.anchorMin = Vector2.zero;
            _scrollRect.anchorMax = Vector2.one;
            _scrollRect.pivot = new Vector2(0.5f, 0.5f);
            _scrollRect.offsetMin = new Vector2(4, 8);
            _scrollRect.offsetMax = new Vector2(-4, many ? -86 : -16);
            if (!many) return;
            for (int i = 0; i < _pages.Count; i++)
            {
                int index = i;
                HBSButton b = Instantiate(_subTemplate.gameObject, _subBarRect, false).GetComponent<HBSButton>();
                b.gameObject.name = "coop-sub-" + _pages[i].Title;
                b.gameObject.SetActive(true);
                b.transform.SetSiblingIndex(i);
                SetButtonText(b, _pages[i].Title);
                b.OnClicked.AddListener(() => Pick(_tab, index));
                if (b is HBSToggle toggle) toggle.SetParent(_subBar);
                _subButtons.Add(b);
            }
            _subBar.OnRadioButtonSelected(_subButtons[_sub], force: true);
            for (int i = 0; i < _subButtons.Count; i++) Mark(_subButtons[i], i == _sub);
        }

        /// <summary>A tab button shows selected or not (set outright: a copy may wake up in its template's state).</summary>
        static void Mark(HBSButton b, bool on)
        {
            // Only the selection is corrected; hover and press stay the button's own.
            if (on && b.State != ButtonState.Selected) b.SetState(ButtonState.Selected, forced: true);
            else if (!on && b.State == ButtonState.Selected) b.SetState(ButtonState.Enabled, forced: true);
        }

        // ---------------------------------------------------------------- rows

        void BuildRows(Page page)
        {
            foreach (Transform t in _content.Cast<Transform>().ToList()) { t.gameObject.SetActive(false); Destroy(t.gameObject); }
            if (page == null) return;
            foreach (Item item in page.Items)
            {
                switch (item.Kind)
                {
                    case ItemKind.Section: Section(item); break;
                    case ItemKind.Note: Paragraph(_content, item.Text, CoopLook.Grey); break;
                    case ItemKind.Banner: Banner(item); break;
                    default: Row(item); break;
                }
            }
        }

        static RectTransform Box(Transform parent, string name, float height = -1)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            if (height >= 0) go.AddComponent<LayoutElement>().preferredHeight = height;
            return (RectTransform)go.transform;
        }

        static RectTransform Place(RectTransform r, float xMin, float xMax, float left, float right)
        {
            r.anchorMin = new Vector2(xMin, 0);
            r.anchorMax = new Vector2(xMax, 1);
            r.offsetMin = new Vector2(left, 0);
            r.offsetMax = new Vector2(right, 0);
            return r;
        }

        void Section(Item item)
        {
            RectTransform wrapper = Box(_content, "coop-section", 44);
            GameObject s = Instantiate(_sectionTemplate, wrapper, false);
            s.SetActive(true);
            foreach (LayoutElement le in s.GetComponents<LayoutElement>()) DestroyImmediate(le);
            var r = (RectTransform)s.transform;
            Stretch(r);
            foreach (Transform under in r.Cast<Transform>().ToList()) under.SetParent(wrapper, false); // the underline stays put
            LocalizableText t = s.GetComponent<LocalizableText>();
            Set(t, item.Title + (item.Text == null ? "" : "   <size=70%><color=#" + ColorUtility.ToHtmlStringRGB(CoopLook.Grey) + ">" + item.Text + "</color></size>"));
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Overflow;
            Marquee.Wrap(t);
        }

        /// <summary>A paragraph: flows onto as many lines as it needs (the only text that wraps).</summary>
        LocalizableText Paragraph(Transform parent, string text, Color colour)
        {
            LocalizableText t = Instantiate(_textTemplate.gameObject, parent, false).GetComponent<LocalizableText>();
            t.gameObject.SetActive(true);
            Plain(t, colour);
            Set(t, text);
            t.textWrappingMode = TextWrappingModes.Normal;
            t.overflowMode = TextOverflowModes.Overflow;
            t.alignment = TextAlignmentOptions.TopLeft;
            t.fontSize = _textTemplate.fontSize * 0.85f;
            foreach (LayoutElement le in t.GetComponents<LayoutElement>()) DestroyImmediate(le);
            return t;
        }

        void Banner(Item item)
        {
            RectTransform box = Box(_content, "coop-next");
            box.gameObject.AddComponent<Image>().color = CoopLook.Band;
            var v = box.gameObject.AddComponent<VerticalLayoutGroup>();
            v.padding = new RectOffset(26, 16, 10, 12);
            v.spacing = 4;
            v.childControlWidth = v.childForceExpandWidth = v.childControlHeight = true;
            v.childForceExpandHeight = false;
            var accent = Box(box, "accent");
            accent.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            accent.anchorMin = Vector2.zero;
            accent.anchorMax = new Vector2(0, 1);
            accent.offsetMin = Vector2.zero;
            accent.offsetMax = new Vector2(6, 0);
            accent.gameObject.AddComponent<Image>().color = CoopLook.Amber;
            LocalizableText title = Paragraph(box, "<color=#" + ColorUtility.ToHtmlStringRGB(CoopLook.Amber) + ">NEXT</color>   " + item.Title, CoopLook.Text);
            title.fontSize = _textTemplate.fontSize;
            title.textWrappingMode = TextWrappingModes.NoWrap;
            Paragraph(box, item.Text, CoopLook.Grey);
        }

        void Row(Item item)
        {
            RectTransform row = Box(_content, "coop-row", 44);
            float left = 4;
            if (item.Colour >= 0)
            {
                // The badge (CoopRules.BadgeSide): a square the width of an M in the row's text, with a white border of
                // one screen pixel (canvas units divided by the canvas scale), then half an M before the text.
                float[] c = CoopRules.Rgb(item.Colour);
                float m = _textTemplate.GetPreferredValues("M").x;
                if (m <= 0) m = _textTemplate.fontSize * 0.8f;
                Canvas canvas = row.GetComponentInParent<Canvas>();
                float px = 1f / Mathf.Max(0.01f, canvas != null ? canvas.scaleFactor : 1f);
                float side = Mathf.Round(CoopRules.BadgeSide(m / px)) * px;
                RectTransform sq = Box(row, "colour");
                sq.anchorMin = sq.anchorMax = new Vector2(0, 0.5f);
                sq.pivot = new Vector2(0, 0.5f);
                sq.sizeDelta = new Vector2(side, side);
                sq.anchoredPosition = new Vector2(left, 0);
                sq.gameObject.AddComponent<Image>().color = Color.white;
                RectTransform fill = Box(sq, "fill");
                fill.anchorMin = Vector2.zero;
                fill.anchorMax = Vector2.one;
                fill.offsetMin = new Vector2(px, px);
                fill.offsetMax = new Vector2(-px, -px);
                fill.gameObject.AddComponent<Image>().color = new Color(c[0], c[1], c[2], 1);
                left += side + CoopRules.BadgeGap(m / px) * px;
            }

            // Controls from the right edge, each a fixed width (a seat choice takes its share of the row).
            float right = 0;
            float rowWidth = Mathf.Max(400, _content.rect.width > 1 ? _content.rect.width : 860);
            for (int k = item.Controls.Count - 1; k >= 0; k--)
            {
                Control c = item.Controls[k];
                float w = c.Kind == ControlKind.Check ? 40 : c.Kind == ControlKind.Button ? 210 : rowWidth * item.ChoiceShare;
                RectTransform cell = Box(row, "control");
                cell.anchorMin = new Vector2(1, 0);
                cell.anchorMax = new Vector2(1, 1);
                cell.pivot = new Vector2(1, 0.5f);
                cell.offsetMin = new Vector2(-right - w, 4);
                cell.offsetMax = new Vector2(-right, -4);
                if (c.Kind == ControlKind.Check) CheckBox(cell, c);
                else if (c.Kind == ControlKind.Button) RowButton(cell, c, c.ConfirmId != null && _confirm == c.ConfirmId);
                else Choices(cell, c);
                right += w + 12;
            }

            // Title and detail share what's left.
            bool detail = !string.IsNullOrEmpty(item.Text);
            RectTransform text = Box(row, "text");
            text.anchorMin = new Vector2(0, 0);
            text.anchorMax = new Vector2(1, 1);
            text.offsetMin = new Vector2(left, 0);
            text.offsetMax = new Vector2(-right - 8, 0);
            Line(Place(Box(text, "title"), 0, detail ? 0.55f : 1, 0, 0), item.Title, CoopLook.Text, 1f, TextAlignmentOptions.MidlineLeft);
            if (detail) Line(Place(Box(text, "detail"), 0.57f, 1, 0, 0), item.Text, CoopLook.Grey, 0.85f, TextAlignmentOptions.MidlineLeft);
        }

        /// <summary>One line of text in r, in the game's font; scrolls if it doesn't fit.</summary>
        LocalizableText Line(RectTransform r, string text, Color colour, float size, TextAlignmentOptions align)
        {
            LocalizableText t = Instantiate(_textTemplate.gameObject, r, false).GetComponent<LocalizableText>();
            t.gameObject.SetActive(true);
            foreach (LayoutElement le in t.GetComponents<LayoutElement>()) DestroyImmediate(le);
            Plain(t, colour);
            Set(t, text);
            t.fontSize = _textTemplate.fontSize * size;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Overflow;
            t.alignment = align;
            Stretch(t.rectTransform);
            Marquee.Wrap(t);
            return t;
        }

        void CheckBox(RectTransform cell, Control c)
        {
            GameObject g = Instantiate(_toggleTemplate, cell, false);
            g.SetActive(true);
            var r = (RectTransform)g.transform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
            r.anchoredPosition = Vector2.zero;
            HBSButton b = g.GetComponent<HBSButton>() ?? g.GetComponentInChildren<HBSButton>(true);
            if (b == null) throw new InvalidOperationException("the Settings checkbox has no button");
            if (b is HBSToggle t) t.SetToggled(c.On);
            if (!c.Enabled) b.SetState(ButtonState.Disabled, forced: true);
            b.OnClicked.AddListener(() => Act(c));
        }

        void RowButton(RectTransform cell, Control c, bool asking)
        {
            HBSButton b = NewButton(cell, asking ? "CONFIRM" : c.Text);
            if (!c.Enabled) b.SetState(ButtonState.Disabled, forced: true);
            else if (asking || c.Primary) b.SetState(ButtonState.Selected, forced: true);
            b.OnClicked.AddListener(() => Act(c));
        }

        /// <summary>A copy of the Settings bottom-bar button, filling r, with our text.</summary>
        HBSButton NewButton(RectTransform r, string text)
        {
            GameObject g = Instantiate(_buttonTemplate.gameObject, r, false);
            g.SetActive(true);
            foreach (LayoutElement le in g.GetComponents<LayoutElement>()) DestroyImmediate(le);
            Stretch((RectTransform)g.transform);
            HBSButton b = g.GetComponent<HBSButton>();
            SetButtonText(b, text);
            return b;
        }

        /// <summary>Seat choices: one of the game's sub-tab buttons per seat, the chosen one selected and marked in its colour.</summary>
        void Choices(RectTransform cell, Control c)
        {
            int n = c.Choices.Length;
            float gap = 8;
            int shown = c.Enabled ? n : 1;
            int slot = 0;
            for (int i = 0; i < n; i++)
            {
                if (!c.Enabled && i != c.Chosen) continue; // read-only: only the chosen one shows
                int index = i;
                RectTransform r = Box(cell, "choice");
                r.anchorMin = new Vector2((float)slot / shown, 0);
                r.anchorMax = new Vector2((float)(slot + 1) / shown, 1);
                r.offsetMin = new Vector2(slot == 0 ? 0 : gap / 2, 0);
                r.offsetMax = new Vector2(slot == shown - 1 ? 0 : -gap / 2, 0);
                slot++;
                HBSButton b = Instantiate(_subTemplate.gameObject, r, false).GetComponent<HBSButton>();
                b.gameObject.SetActive(true);
                foreach (LayoutElement le in b.GetComponents<LayoutElement>()) DestroyImmediate(le);
                Stretch((RectTransform)b.transform);
                float[] rgb = CoopRules.Rgb(c.ColourOf == null ? 0 : c.ColourOf(i));
                SetButtonText(b, c.Choices[i].ToUpperInvariant());
                foreach (LocalizableText label in b.GetComponentsInChildren<LocalizableText>(true)) InlineBadge(label, rgb);
                if (i == c.Chosen)
                {
                    if (b is HBSToggle t) t.SetToggled(true);
                    // The chosen seat also gets its colour along the bottom, like the portrait borders in battle.
                    RectTransform stripe = Box(b.transform, "seat-colour");
                    stripe.anchorMin = Vector2.zero;
                    stripe.anchorMax = new Vector2(1, 0);
                    stripe.offsetMin = new Vector2(4, 2);
                    stripe.offsetMax = new Vector2(-4, 6);
                    stripe.gameObject.AddComponent<Image>().color = new Color(rgb[0], rgb[1], rgb[2], 1);
                }
                if (!c.Enabled) { var g = b.gameObject.AddComponent<CanvasGroup>(); g.interactable = false; g.blocksRaycasts = false; }
                else b.OnClicked.AddListener(() => { if (index != c.Chosen) Act(c, index); else _shown = null; });
            }
        }

        /// <summary>
        /// A player's badge as the first character of a label (CoopRules.BadgeSide): the label gives up one M plus half an M
        /// on the left, and the badge, an M-wide square with a 1 px white border, sits in that space right before the text
        /// (centred labels: just left of the text, wherever it lands).
        /// </summary>
        void InlineBadge(LocalizableText label, float[] rgb)
        {
            float m = label.GetPreferredValues("M").x;
            if (m <= 0) m = label.fontSize * 0.8f;
            Canvas canvas = label.GetComponentInParent<Canvas>();
            float px = 1f / Mathf.Max(0.01f, canvas != null ? canvas.scaleFactor : 1f);
            float side = CoopRules.BadgeSide(m / px) * px, gap = CoopRules.BadgeGap(m / px) * px;
            Vector4 margin = label.margin;
            label.margin = new Vector4(margin.x + side + gap, margin.y, margin.z, margin.w);
            RectTransform sq = Box(label.rectTransform, "badge");
            bool centred = (label.alignment & (TextAlignmentOptions)0x2) != 0; // TMP's horizontal Center flag
            float textW = label.GetPreferredValues(label.text).x;
            sq.anchorMin = sq.anchorMax = new Vector2(centred ? 0.5f : 0f, 0.5f);
            sq.pivot = new Vector2(0, 0.5f);
            sq.sizeDelta = new Vector2(side, side);
            // Centred text now centres in the label minus the badge's slot: its left edge is (slot - textW) / 2 from the middle.
            sq.anchoredPosition = new Vector2(centred ? Mathf.Round(((side + gap) - textW) / 2f / px) * px - side - gap : margin.x, 0);
            sq.gameObject.AddComponent<Image>().color = Color.white;
            RectTransform fill = Box(sq, "fill");
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = Vector2.one;
            fill.offsetMin = new Vector2(px, px);
            fill.offsetMax = new Vector2(-px, -px);
            fill.gameObject.AddComponent<Image>().color = new Color(rgb[0], rgb[1], rgb[2], 1);
        }

        /// <summary>A control was clicked: ask once more for a risky one, close first if it opens something of the game's, then act.</summary>
        void Act(Control c, int pick = -1)
        {
            try
            {
                if (c.Kind == ControlKind.Choice) c.Pick?.Invoke(pick);
                else if (c.ConfirmId != null && _confirm != c.ConfirmId) { _confirm = c.ConfirmId; }
                else
                {
                    _confirm = null;
                    if (c.Closes) Hide();
                    c.Click?.Invoke();
                    if (c.Closes) return;
                }
            }
            catch (Exception e) { Log.Error("COOP screen: an action failed", e); }
            _shown = null;
            Refresh();
        }

        // ---------------------------------------------------------------- bottom bar

        void BuildFooter()
        {
            foreach (GameObject g in _footer) if (g != null) { g.SetActive(false); Destroy(g); }
            _footer.Clear();
            var buttons = new List<(string, Action)>();
            if (!InGame && _mainMenu != null)
            {
                // At the main menu: start playing from here. The game's own NEW and LOAD for the chosen mode.
                string mode = _career ? "CAREER" : "CAMPAIGN";
                buttons.Add(("NEW " + mode, () => Start(_career ? "Career_New" : "New_Campaign")));
                buttons.Add(("LOAD " + mode, () => Start(_career ? "Career_Load" : "Load_Campaign")));
            }
            buttons.Add(("CLOSE", Hide));
            // The bar lays its buttons out itself, in order.
            foreach (var (text, act) in buttons)
            {
                RectTransform r = Box(_bottomBar, "coop-footer");
                r.sizeDelta = new Vector2(220, 40); // the bar's layout keeps each button's own size
                LayoutElement le = r.gameObject.AddComponent<LayoutElement>();
                le.preferredWidth = le.minWidth = 220;
                le.preferredHeight = le.minHeight = 40;
                HBSButton b = NewButton(r, text);
                b.OnClicked.AddListener(() => act());
                _footer.Add(r.gameObject);
            }
        }

        void Start(string command)
        {
            MainMenu menu = _mainMenu;
            Hide();
            Log.Info("COOP introduction: " + command);
            menu.ReceiveButtonPress(command);
        }

        // ---------------------------------------------------------------- scrolling text

        /// <summary>
        /// Text that doesn't fit shrinks to fit (TextScroll.FitScale), then ends in "…" if it still doesn't; it never
        /// scrolls or blinks (owner, 2026-12-11). Text that fits keeps its own size. (The class keeps its old name.)
        /// </summary>
        internal sealed class Marquee : MonoBehaviour
        {
            TMP_Text _text;
            RectTransform _mask;
            TextAlignmentOptions _align;
            float _left, _right;   // the text's own horizontal offsets
            float _size, _lastRoom = -1;
            string _lastText;

            /// <summary>Puts t in a mask of its own size and keeps it readable.</summary>
            internal static void Wrap(TMP_Text t)
            {
                RectTransform r = t.rectTransform;
                var mask = new GameObject("mask", typeof(RectTransform));
                var m = (RectTransform)mask.transform;
                m.SetParent(r.parent, false);
                m.SetSiblingIndex(r.GetSiblingIndex());
                m.anchorMin = r.anchorMin;
                m.anchorMax = r.anchorMax;
                m.pivot = r.pivot;
                m.anchoredPosition = r.anchoredPosition;
                m.sizeDelta = r.sizeDelta;
                LayoutElement le = t.GetComponent<LayoutElement>();
                if (le != null)
                {
                    LayoutElement copy = mask.AddComponent<LayoutElement>();
                    copy.preferredHeight = le.preferredHeight;
                    copy.preferredWidth = le.preferredWidth;
                    copy.flexibleWidth = le.flexibleWidth;
                    DestroyImmediate(le);
                }
                mask.AddComponent<RectMask2D>();
                r.SetParent(m, false);
                Stretch(r);
                Attach(t, m);
            }

            /// <summary>Scrolls t inside its parent (already a fixed-size area).</summary>
            internal static void Attach(TMP_Text t, RectTransform mask = null)
            {
                mask = mask ?? t.rectTransform.parent as RectTransform;
                if (mask == null) return;
                if (mask.GetComponent<RectMask2D>() == null) mask.gameObject.AddComponent<RectMask2D>();
                Marquee q = t.GetComponent<Marquee>() ?? t.gameObject.AddComponent<Marquee>();
                q._text = t;
                q._mask = mask;
                q._align = t.alignment;
                q._left = t.rectTransform.offsetMin.x;
                q._right = t.rectTransform.offsetMax.x;
                q._size = t.fontSize;
                q._lastText = null;
            }

            void LateUpdate()
            {
                if (_text == null || _mask == null) return;
                float room = _mask.rect.width;
                string text = _text.text;
                if (text == _lastText && Mathf.Abs(room - _lastRoom) < 0.5f) return; // only when the text or its space changes
                _lastText = text;
                _lastRoom = room;
                if (_size <= 0) _size = _text.fontSize;
                RectTransform r = _text.rectTransform;
                r.offsetMin = new Vector2(_left, r.offsetMin.y);
                r.offsetMax = new Vector2(_right, r.offsetMax.y);
                if (_text.alignment != _align) _text.alignment = _align;
                _text.alpha = 1;
                _text.fontSize = _size;
                float need = _text.GetPreferredValues(text, float.PositiveInfinity, float.PositiveInfinity).x;
                float scale = TextScroll.FitScale(need, room - 1);
                _text.fontSize = _size * scale;
                _text.overflowMode = need * scale > room ? TextOverflowModes.Ellipsis : TextOverflowModes.Overflow;
            }

            static TextAlignmentOptions LeftOf(TextAlignmentOptions a)
            {
                string n = a.ToString();
                if (n.StartsWith("Top", StringComparison.Ordinal)) return TextAlignmentOptions.TopLeft;
                if (n.StartsWith("Bottom", StringComparison.Ordinal)) return TextAlignmentOptions.BottomLeft;
                return TextAlignmentOptions.MidlineLeft;
            }
        }
    }
}

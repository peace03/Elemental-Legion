using System;
using System.Collections.Generic;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ElementalLegion.Client.UI
{
    /// <summary>타이틀·서버 선택·메뉴·현황을 구성하고 화면 조작만 전달한다.</summary>
    internal sealed partial class ClientScreen : MonoBehaviour
    {
        private const int StandingRowHeight = 38;
        private const float DashboardMaxScale = .84f;
        private static readonly Color DashboardRule = new Color32(20, 69, 76, 255);
        private static readonly Color DashboardRaised = new Color32(9, 29, 34, 255);
        private static readonly Color DashboardSelected = new Color32(12, 66, 70, 255);
        private ObservatoryUi ui;
        private SolarFlareWindowEffect dashboardFlare;
        private RectTransform pendingDashboardSurface;
        private Vector2 dashboardCanvasSize;
        private Vector4 dashboardHudInsets;
        private bool battlefieldDashboard;
        private bool celestialMenu;
        private RectTransform canvas, confirm, overview, matchups, standingsContent;
        private TMP_InputField host, nicknameInput;
        private UnityEngine.UI.Image nicknameBorder;
        private TMP_Text nicknameFocusHint;
        private Action nicknameFocusSound;
        private TMP_Dropdown element;
        private TMP_Text status, economy, progress, session, noStandings;
        private TMP_Text journeyTotal, journeySinceLast;
        private TMP_Text serverBack;
        private UnityEngine.UI.Button join, save;
        private RectTransform serverRows;
        private Selectable first, matchupEntry, matchupBack;
        private CanvasGroup group;
        private RawImage backdropArt;
        private readonly TMP_Text[] dashboardSquads = new TMP_Text[4];
        private RectTransform dashboardRoster;
        private TMP_Text dashboardRosterTotal;
        private TMP_Text[] dashboardElements;
        private string[] dashboardElementFormats;
        private RectTransform journeyPanel;
        private readonly List<GameObject> rows = new List<GameObject>();
        private readonly List<StandingRow> standingsRows = new List<StandingRow>();
        internal bool IsTyping => (nicknameInput != null && nicknameInput.isFocused) ||
            (host != null && (host.isFocused || element.IsExpanded)) ||
            (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null &&
                EventSystem.current.currentSelectedGameObject.TryGetComponent(out TMP_InputField field) && field.isFocused);
        internal bool Confirming => confirm != null;
        internal bool UseCelestialMenu { set => celestialMenu = value; }
        internal string ResultElement { private get; set; }
        internal bool ShowingJourney => journeyPanel != null && overview.gameObject.activeSelf && journeyPanel.gameObject.activeSelf;

        /// <summary>같은 순위 줄을 재사용하고 서버에서 바뀐 값만 갱신한다.</summary>
        private sealed class StandingRow
        {
            internal RectTransform Root;
            internal TMP_Text Player, Score;
            internal UnityEngine.UI.Image OwnerColor;
            internal int PlayerId;
            internal long LastScore;
        }

        internal void Initialize(ObservatoryUi skin, int order, bool opaque = true)
        {
            ui = celestialMenu ? MenuUiArt.Skin(skin) : skin;
            canvas = ObservatoryUi.Canvas(transform, "Observatory canvas", order);
            group = canvas.gameObject.AddComponent<CanvasGroup>();
            backdropArt = ui.Backdrop(canvas, opaque);
            if (celestialMenu) MenuUiArt.ApplyBackdrop(backdropArt);
        }

        internal void Scale(int percent) => ObservatoryUi.SetScale(canvas.GetComponent<CanvasScaler>(), percent);
        internal void SetInteractive(bool enabled)
        {
            group.interactable = group.blocksRaycasts = enabled;
            if (!enabled) lobbyElementTooltip?.Hide();
        }
        internal void Focus()
        {
            if (first != null && EventSystem.current != null) EventSystem.current.SetSelectedGameObject(first.gameObject);
        }

        internal void BuildTitle(string nickname, Action<string> saveNickname, Action onNicknameFocus,
            Action play, Action settings, Action showMatchups, Action quit)
        {
            RectTransform panel = overview = Center("Title", 1120, 620);
            panel.GetComponent<UnityEngine.UI.Image>().color = Color.clear;
            panel.GetComponent<LegionUiFrame>().Style(0, 0, Color.clear);
            if (celestialMenu)
            {
                MenuUiArt.ApplyBackdrop(backdropArt, "Title");
                MenuUiArt.BuildTitleOrbits(backdropArt, ui);
                panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 440);
                panel.pivot = new Vector2(0, .5f);
                panel.anchorMin = panel.anchorMax = new Vector2(.025f, .5f);
                panel.anchoredPosition = Vector2.zero;
                panel.GetComponent<MenuCanvasFit>().Initialize(canvas, .91f);
                MenuUiArt.Crest(ui, panel, 47, 1, 331, 66);
            }
            else
            {
                if (backdropArt != null) backdropArt.color = Color.white;
                ui.Icon(panel, "Core emblem", ui.Art.Building(BuildingKind.Base), 36, 10, 48, 48);
            }
            ui.Label(panel, "Title subtitle", "원소의 군단", 19, 40, 167, 360, 29, ObservatoryUi.Gold);
            TMP_Text title = ui.Label(panel, "Game title", "ELEMENTAL\nLEGION", celestialMenu ? 48 : 44,
                36, celestialMenu ? 67 : 38, 384, celestialMenu ? 96 : 134, ObservatoryUi.Gold);
            title.alignment = celestialMenu ? TextAlignmentOptions.Center : TextAlignmentOptions.TopLeft;
            title.lineSpacing = -7;
            if (celestialMenu)
            {
                title.characterSpacing = 6;
                title.color = MenuUiArt.Gold;
                panel.Find("Title subtitle").GetComponent<TMP_Text>().alignment = TextAlignmentOptions.Center;
            }
            ObservatoryUi.Panel(panel, "Title divider", 40, 207, 350, 1, ObservatoryUi.Gold);
            ui.Label(panel, "Nickname label", "닉네임", 15, 40, 224, 360, 25, ObservatoryUi.Muted);
            nicknameFocusHint = ui.Label(panel, "Nickname focus", "입력 중", 15, 290, 224, 110, 25, ObservatoryUi.Accent);
            nicknameFocusHint.alignment = TextAlignmentOptions.MidlineRight;
            nicknameFocusHint.gameObject.SetActive(false);
            nicknameBorder = ObservatoryUi.Panel(panel, "Nickname border", 37, 249, 366, 48, ObservatoryUi.Surface)
                .GetComponent<UnityEngine.UI.Image>();
            nicknameInput = ui.Input(panel, nickname, 40, 252, 360);
            nicknameInput.gameObject.name = "Nickname";
            nicknameInput.characterLimit = PlayerNickname.MaxLength;
            nicknameInput.richText = false;
            nicknameInput.customCaretColor = true;
            nicknameInput.caretColor = ObservatoryUi.Accent;
            nicknameInput.caretWidth = 2;
            nicknameFocusSound = onNicknameFocus;
            ((TMP_Text)nicknameInput.placeholder).text = "닉네임을 입력하세요";
            string hint = $"최대 {PlayerNickname.MaxLength}자 · 글자, 숫자, 공백, - 및 _";
            TMP_Text nicknameHint = ui.Label(panel, "Nickname hint", hint, 12, 40, 299, 400, 24, ObservatoryUi.Muted);

            bool RememberNickname(string value)
            {
                string trimmed = value.Trim(' ');
                bool valid = PlayerNickname.IsValid(trimmed);
                nicknameHint.text = valid ? hint : "글자나 숫자를 포함하고 사용할 수 있는 문자를 확인하세요.";
                nicknameHint.color = valid ? ObservatoryUi.Muted : ObservatoryUi.Danger;
                if (valid)
                {
                    nicknameInput.SetTextWithoutNotify(trimmed);
                    saveNickname(trimmed);
                }
                return valid;
            }

            nicknameInput.onEndEdit.AddListener(value => RememberNickname(value));
            first = ui.Button(panel, "시작하기", 40, 340, 360, 50, () =>
            {
                if (RememberNickname(nicknameInput.text)) play();
                else nicknameInput.ActivateInputField();
            }, true);
            if (celestialMenu) MenuUiArt.Style((UnityEngine.UI.Button)first, primary: true);
            matchupEntry = ui.Button(panel, "원소 상성표", 40, 404, 360, 43, showMatchups);
            ui.Button(panel, "설정", 40, 458, 360, 43, settings);
            ui.Button(panel, "게임 종료", 40, 512, 360, 43, () => Confirmation("게임을 종료할까요?", null, quit));
        }

        private void LateUpdate()
        {
            if (nicknameInput == null) return;
            // TMP는 선택 직후가 아니라 실제 편집이 시작된 프레임에 포커스를 보고한다.
            bool focused = nicknameInput.isFocused && nicknameInput.isActiveAndEnabled && group.interactable && Application.isFocused;
            if (nicknameFocusHint.gameObject.activeSelf == focused) return;
            nicknameFocusHint.gameObject.SetActive(focused);
            nicknameBorder.color = celestialMenu
                ? focused ? MenuUiArt.Teal : MenuUiArt.Surface
                : focused ? ObservatoryUi.Accent : ObservatoryUi.Surface;
            if (focused) nicknameFocusSound?.Invoke();
        }

        internal void BuildServers(string[] names, string address, int chosen, Action<int> choose, Action<string, int> connect,
            Action<string> saveAddress, Action back, Action<int> tab, Action create)
        {
            RectTransform page = roomPage = Center("Server browser", 1060, 600);
            Header(page, "DEPLOYMENT", "방 찾기", back);
            serverBack = first.GetComponentInChildren<TMP_Text>();
            RoomTabs(page, 2, tab, create);
            RectTransform list = ObservatoryUi.Rect(page, "Saved servers", 26, 160, 443, 375);
            ui.Label(list, "List title", "저장된 서버", 21, 0, 0, 442, 39, MenuUiArt.Gold);
            ObservatoryUi.Panel(list, "List rule", 0, 43, 442, 1, MenuUiArt.Rule);
            serverRows = ObservatoryUi.Rect(list, "Server rows", 0, 56, 442, 306);
            ObservatoryUi.Panel(page, "Column divider", 493, 164, 1, 362, MenuUiArt.Rule);
            RectTransform form = ObservatoryUi.Rect(page, "Deployment", 523, 169, 510, 359);
            ui.Label(form, "Address label", "서버 주소", 17, 0, 24, 122, 42, MenuUiArt.Text);
            host = ui.Input(form, address, 124, 24, 385);
            ObservatoryUi.Panel(form, "Address divider", 0, 85, 510, 1, MenuUiArt.Rule);
            ui.Label(form, "Element label", "주력 원소", 17, 0, 105, 122, 42, MenuUiArt.Text);
            element = ui.Dropdown(form, names, chosen, 124, 105, 385);
            ShowElementInDropdown(element, names);
            element.onValueChanged.AddListener(index => choose(index));
            ObservatoryUi.Panel(page, "Status divider", 26, 535, 1008, 1, MenuUiArt.Rule);
            status = ui.Label(page, "Connection status", "서버 주소를 입력하거나 저장된 서버를 선택하세요.", 16, 28, 542, 1004, 40, MenuUiArt.Muted);
            status.alignment = TextAlignmentOptions.Center;
            join = ui.Button(form, "서버 들어가기", 30, 199, 450, 53, () => connect(host.text, element.value), true);
            save = ui.Button(form, "주소를 목록에 저장", 30, 269, 450, 45, () => saveAddress(host.text));
            MenuUiArt.Style(join, primary: true);
            MenuUiArt.Style(save);
            host.onValueChanged.AddListener(RefreshSavedSelection);
            first = join;
        }

        internal void SetServers(IReadOnlyList<string> addresses)
        {
            foreach (GameObject row in rows)
            {
                row.SetActive(false);
                Destroy(row);
            }
            rows.Clear();
            for (int index = 0; index < addresses.Count; index++)
            {
                string address = addresses[index];
                string label = index == 0 ? "로컬 테스트 서버   ·   " + address : index == 1 ? "M5 데모   ·   " + address : address;
                var row = ui.Button(serverRows, label, 0, index * 43, 442, 38, () => host.text = address);
                row.gameObject.name = address;
                ui.ButtonIcon(row, ui.Art.Building(BuildingKind.Base), 27);
                row.GetComponentInChildren<TMP_Text>().overflowMode = TextOverflowModes.Ellipsis;
                rows.Add(row.gameObject);
            }
            RefreshSavedSelection(host.text);
        }

        internal void SetConnecting(bool connecting, string message)
        {
            if (host != null)
            {
                host.interactable = element.interactable = join.interactable = save.interactable = !connecting;
                foreach (GameObject row in rows) row.GetComponent<UnityEngine.UI.Button>().interactable = !connecting;
            }
            foreach (Selectable control in roomControls) control.interactable = !connecting;
            serverBack.text = connecting ? "접속 취소" : "돌아가기";
            if (connecting && EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(serverBack.GetComponentInParent<UnityEngine.UI.Button>().gameObject);
            status.richText = status.parseCtrlCharacters = false;
            status.text = message;
            status.color = connecting ? MenuUiArt.Teal : MenuUiArt.Muted;
        }

        internal void BuildPause(Action resume, Action settings, Action title, Action quit, string menuKey = "Esc")
        {
            RectTransform panel = Center("Field menu", 430, 360);
            ui.Label(panel, "Heading", "게임 메뉴", 32, 28, 18, 374, 54).alignment = TextAlignmentOptions.Center;
            var key = ui.Label(panel, "Menu key", $"[{menuKey}]", 16, 322, 23, 82, 44, ObservatoryUi.Gold);
            key.alignment = TextAlignmentOptions.MidlineRight;
            key.enableAutoSizing = true;
            key.fontSizeMin = 11;
            key.fontSizeMax = 16;
            ObservatoryUi.Panel(panel, "Divider", 28, 82, 374, 1, ObservatoryUi.Gold);
            ui.Label(panel, "Online status", "온라인 전투는 계속됩니다.", 19, 28, 97, 374, 35, ObservatoryUi.Muted)
                .alignment = TextAlignmentOptions.Center;
            first = ui.Button(panel, "계속하기", 28, 149, 374, 50, resume, true);
            ui.Button(panel, "설정", 28, 211, 374, 50, settings);
            ui.Button(panel, "종료하기", 28, 273, 374, 50, () => Confirmation("전장을 떠날까요?", title, quit));
        }

        internal void BuildResult(bool victory, Action restart, JourneyResultView journey = default)
        {
            if (celestialMenu)
            {
                BuildCelestialResult(victory, restart, journey);
                return;
            }
            bool hasJourney = journey.Id > 0;
            RectTransform panel = Center("Defeat", 482, hasJourney ? 520 : 243);
            ui.Label(panel, "Section", "FIELD REPORT", 15, 28, 20, 426, 25, ObservatoryUi.Gold);
            ui.Label(panel, "Heading", victory ? "전투 승리" : "원시핵이 붕괴했습니다", 29, 28, 52, 426, 51,
                victory ? ObservatoryUi.Accent : ObservatoryUi.Danger);
            string summary = victory ? "마지막까지 본진을 지켰습니다." : "서버와 시작 원소를 골라 새 군단을 배치하세요.";
            ui.Label(panel, "Summary", summary, 16, 28, 108, 426, 33, ObservatoryUi.Muted);
            if (hasJourney)
            {
                BuildJourney(panel, 158, 28, 426, false);
                ObserveJourney(journey);
            }
            first = ui.Button(panel, "다시 시작", 28, hasJourney ? 440 : 158, 426, 52, restart, true, "play_again_confirmed");
        }

        private void Confirmation(string text, Action title, Action quit)
        {
            confirm = ObservatoryUi.Panel(canvas, "Confirmation", 0, 0, 0, 0,
                celestialMenu ? new Color(.016f, .026f, .045f, .62f) : new Color(.025f, .055f, .075f, .9f), true);
            ObservatoryUi.Fill(confirm);
            foreach (Selectable control in canvas.GetComponentsInChildren<Selectable>()) control.interactable = false;
            if (celestialMenu)
            {
                BuildCelestialExitConfirmation(text, quit);
                return;
            }
            RectTransform dialog = ObservatoryUi.Panel(confirm, "Question", 0, 0, 416, 280, ObservatoryUi.Surface);
            ObservatoryUi.Place(dialog, Vector2.one * 0.5f, Vector2.zero, new Vector2(416, 280));
            ui.Label(dialog, "Question", text, 25, 24, 24, 368, 46);
            if (title != null) ui.Button(dialog, "타이틀로 돌아가기", 24, 83, 368, 42, title, true);
            ui.Button(dialog, "게임 종료", 24, 137, 368, 42, quit);
            var cancel = ui.Button(dialog, "취소", 24, 192, 368, 42, CloseConfirmation, cue: "menu_cancel_back");
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(cancel.gameObject);
        }

        internal void CloseConfirmation()
        {
            if (confirm == null) return;
            confirm.gameObject.SetActive(false);
            Destroy(confirm.gameObject);
            confirm = null;
            foreach (Selectable control in canvas.GetComponentsInChildren<Selectable>()) control.interactable = true;
            Focus();
        }

        internal void BuildDashboard(Action back, Action showMatchups, string heldKey) =>
            BuildDashboardContent(back, showMatchups == null ? null : _ => showMatchups(), heldKey);

        /// <summary>전장 입력에서 시작한 요청을 현황판의 레이아웃이 준비된 뒤 이어 그린다.</summary>
        internal void BuildBattlefieldDashboard(Action back, Action<Vector2> showMatchups, string heldKey,
            SolarFlareWindowEffect effect, Vector4 hudInsets = default, bool tactical = false)
        {
            battlefieldDashboard = true;
            tacticalDashboard = tactical;
            dashboardHudInsets = hudInsets;
            dashboardFlare = effect;
            if (tactical)
            {
                PrepareDashboardBackdrop();
                BuildTacticalOverview(back, showMatchups, heldKey);
            }
            else BuildDashboardContent(back, showMatchups, heldKey);
            dashboardFlare?.MoveTo(canvas);
            RevealDashboardSurface(overview);
        }

        private void PrepareDashboardBackdrop()
        {
            // 전장 카메라가 배경을 맡고 투명한 차단막만 게임 클릭을 막는다.
            canvas.Find("Backdrop").GetComponent<UnityEngine.UI.Image>().color = Color.clear;
            if (backdropArt != null) backdropArt.gameObject.SetActive(false);
        }

        private void BuildDashboardContent(Action back, Action<Vector2> showMatchups, string heldKey)
        {
            PrepareDashboardBackdrop();
            RectTransform panel = overview = Center("Player dashboard", 1120, 620);
            panel.localScale = Vector3.one * DashboardMaxScale;
            TMP_Text title = ui.Label(panel, "Heading", "현황", 32, 24, 16, 436, 52);
            if (dashboardFlare != null) dashboardFlare.StyleTitle(title);
            if (back != null)
            {
                var backButton = ui.Button(panel, "돌아가기", 940, 22, 156, 40, back, cue: null);
                if (dashboardFlare != null) StyleDashboardButton(backButton, false);
                first = backButton;
            }
            if (heldKey != null)
                ui.Label(panel, "Hold hint", $"{heldKey} 키를 떼면 닫힙니다.", 16, 682, 22, 414, 40, ObservatoryUi.Muted)
                    .alignment = TextAlignmentOptions.MidlineRight;
            ObservatoryUi.Panel(panel, "Header divider", 24, 73, 1072, 1,
                dashboardFlare != null ? DashboardRule : ObservatoryUi.Gold);
            var ownTab = ui.Button(panel, "내 군단", 24, 85, 156, 42, null);
            var journeyTab = ui.Button(panel, "여정 기록", 192, 85, 156, 42, null);
            if (showMatchups != null)
            {
                if (dashboardFlare != null)
                {
                    var matchupsButton = ui.PointerButton(panel, "원소 상성표", 940, 85, 156, 42, showMatchups);
                    StyleDashboardButton(matchupsButton, false);
                    matchupEntry = matchupsButton;
                }
                else matchupEntry = ui.Button(panel, "원소 상성표", 940, 85, 156, 42, () => showMatchups(default));
            }
            if (first == null) first = ownTab;

            RectTransform own = ObservatoryUi.Panel(panel, "Own player", 24, 143, 592, 453, ObservatoryUi.Surface);
            GameObject ownScrollRoot = RuntimeUiControls.CreateScrollView();
            ownScrollRoot.name = "Own status scroll";
            ownScrollRoot.transform.SetParent(own, false);
            ObservatoryUi.Place((RectTransform)ownScrollRoot.transform, Vector2.up, new Vector2(12, -12), new Vector2(568, 429));
            ownScrollRoot.GetComponent<Image>().color = Color.clear;
            var ownScroll = ownScrollRoot.GetComponent<ScrollRect>();
            ownScroll.horizontalScrollbar.gameObject.SetActive(false);
            ownScroll.horizontalScrollbar = null;
            ownScroll.horizontal = false;
            ownScroll.movementType = ScrollRect.MovementType.Clamped;
            ownScroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            ObservatoryUi.StyleScroll(ownScroll);
            RectTransform ownContent = ownScroll.content;
            ownContent.sizeDelta = new Vector2(0, 538);
            economy = ui.Label(ownContent, "Economy and population", "서버 상태 수신 중…", 17, 10, 3, 538, 100);
            economy.alignment = TextAlignmentOptions.TopLeft;
            ui.Label(ownContent, "Squad heading", "분대 현황", 19, 10, 104, 176, 26, ObservatoryUi.Accent)
                .overflowMode = TextOverflowModes.Overflow;
            progress = ui.Label(ownContent, "Training progress", "", 16, 194, 104, 354, 26, ObservatoryUi.Gold);
            progress.alignment = TextAlignmentOptions.MidlineRight;
            for (int index = 0; index < dashboardSquads.Length; index++)
            {
                RectTransform squad = ObservatoryUi.Panel(ownContent, "Squad", 10, 133 + index * 41, 538, 35,
                    dashboardFlare != null ? DashboardRaised : ObservatoryUi.Raised);
                dashboardSquads[index] = ui.Label(squad, "Squad status", "", 17, 12, 0, 514, 35);
            }
            dashboardRoster = ObservatoryUi.Rect(ownContent, "Element composition", 10, 303, 538, 112);
            dashboardRosterTotal = ui.Label(dashboardRoster, "Composition total", "원소 구성", 19, 0, 0, 538, 28, ObservatoryUi.Accent);
            dashboardElements = null;
            ui.Label(ownContent, "Session title", "전투 기록", 19, 10, 423, 538, 28, ObservatoryUi.Accent);
            session = ui.Label(ownContent, "Session statistics", "", 16, 10, 458, 538, 72);
            session.alignment = TextAlignmentOptions.TopLeft;
            journeyPanel = ObservatoryUi.Panel(panel, "Journey panel", 24, 143, 592, 453, ObservatoryUi.Surface);
            BuildJourney(journeyPanel, 24, 22, 548);
            void SelectTab(bool showJourney)
            {
                own.gameObject.SetActive(!showJourney);
                journeyPanel.gameObject.SetActive(showJourney);
                StyleDashboardButton(ownTab, !showJourney);
                StyleDashboardButton(journeyTab, showJourney);
            }
            ownTab.onClick.AddListener(() => SelectTab(false));
            journeyTab.onClick.AddListener(() => SelectTab(true));
            SelectTab(false);
            ownScroll.verticalNormalizedPosition = 1f;

            RectTransform standings = ObservatoryUi.Panel(panel, "Connected standings", 632, 143, 464, 453, ObservatoryUi.Surface);
            ui.Label(standings, "Standings title", "세력 현황", 23, 16, 12, 428, 38, ObservatoryUi.Accent);
            ui.Label(standings, "Rank heading", "순위", 15, 16, 56, 60, 24, ObservatoryUi.Muted);
            ui.Label(standings, "Player heading", "닉네임", 15, 87, 56, 170, 24, ObservatoryUi.Muted);
            ui.Label(standings, "Score heading", "총점", 15, 248, 56, 182, 24, ObservatoryUi.Muted)
                .alignment = TextAlignmentOptions.MidlineRight;
            noStandings = ui.Label(standings, "Empty standings", "서버 상태 수신 중…", 16, 16, 86, 410, 33, ObservatoryUi.Muted);
            GameObject scrollRoot = RuntimeUiControls.CreateScrollView();
            scrollRoot.transform.SetParent(standings, false);
            ObservatoryUi.Place((RectTransform)scrollRoot.transform, Vector2.up, new Vector2(16, -86), new Vector2(432, 347));
            scrollRoot.GetComponent<UnityEngine.UI.Image>().color = Color.clear;
            var scroll = scrollRoot.GetComponent<UnityEngine.UI.ScrollRect>();
            scroll.horizontalScrollbar.gameObject.SetActive(false);
            scroll.horizontalScrollbar = null;
            scroll.horizontal = false;
            scroll.movementType = UnityEngine.UI.ScrollRect.MovementType.Clamped;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            ObservatoryUi.StyleScroll(scroll);
            standingsContent = scroll.content;
            standingsContent.sizeDelta = Vector2.zero;
            if (dashboardFlare != null)
            {
                ObservatoryUi.PrepareFlareSurface(own);
                ObservatoryUi.PrepareFlareSurface(journeyPanel);
                ObservatoryUi.PrepareFlareSurface(standings);
                ObservatoryUi.Panel(panel, "Column divider", 623, 143, 1, 453, DashboardRule);
            }
        }

        private void RevealDashboardSurface(RectTransform panel)
        {
            pendingDashboardSurface = dashboardFlare != null ? panel : null;
            Canvas.ForceUpdateCanvases();
            RefreshBattlefieldDashboardLayout(dashboardHudInsets);
        }

        /// <summary>HUD가 차지하는 Canvas 공간을 피해 현황판과 전장 상성표를 같은 영역에 맞춘다.</summary>
        internal void RefreshBattlefieldDashboardLayout(Vector4 hudInsets)
        {
            if (!battlefieldDashboard) return;
            Vector2 size = canvas.rect.size;
            if (size.x <= 0f || size.y <= 0f) return;
            if (size != dashboardCanvasSize || hudInsets != dashboardHudInsets)
            {
                Vector2 half = size * .5f;
                Rect safe = Rect.MinMaxRect(-half.x + hudInsets.x, -half.y + hudInsets.y,
                    half.x - hudInsets.z, half.y - hudInsets.w);
                if (safe.width <= 0f || safe.height <= 0f) return;

                dashboardCanvasSize = size;
                dashboardHudInsets = hudInsets;
                FitDashboardPanel(overview, safe);
                if (matchups != null) FitDashboardPanel(matchups, safe);
            }

            if (pendingDashboardSurface == null) return;
            RectTransform panel = pendingDashboardSurface;
            pendingDashboardSurface = null;
            if (dashboardFlare.RevealExistingWindow(panel)) ObservatoryUi.PrepareFlareSurface(panel);
        }

        private void FitDashboardPanel(RectTransform panel, Rect safe)
        {
            Vector2 size = panel.rect.size;
            float maxScale = tacticalDashboard ? TacticalDashboardMaxScale : DashboardMaxScale;
            float scale = Mathf.Min(maxScale, Mathf.Min(safe.width / size.x, safe.height / size.y));
            Vector2 half = size * (scale * .5f);
            panel.localScale = Vector3.one * scale;
            float centerY = tacticalDashboard ? TacticalDashboardCenterY : 0f;
            panel.anchoredPosition = new Vector2(Mathf.Clamp(0f, safe.xMin + half.x, safe.xMax - half.x),
                Mathf.Clamp(centerY, safe.yMin + half.y, safe.yMax - half.y));
        }

        private void StyleDashboardButton(Button button, bool selected)
        {
            ui.StyleButton(button, selected);
            if (dashboardFlare == null || button.targetGraphic is not LegionUiFrame frame) return;
            frame.color = selected ? DashboardSelected : DashboardRaised;
            frame.Style(ui.Art.CornerCut, selected ? 2f : ui.Art.LineWidth,
                selected ? ObservatoryUi.Accent : DashboardRule);
            button.GetComponentInChildren<TMP_Text>().color = selected ? ObservatoryUi.Accent : ObservatoryUi.TextColor;
        }

        internal void Observe(GameplayFrame frame, GameRules rules, string[] names, byte selectedSquads = 1)
        {
            if (frame == null || frame.Tick < 0) return;
            if (tacticalDashboard)
            {
                tacticalMainElement = frame.MainElement;
                tacticalGraph?.SelectInitialElement(tacticalMainElement);
                ObserveTacticalOverview(frame, rules, names, selectedSquads);
                return;
            }
            int pendingBuildings = 0;
            foreach (var building in frame.Buildings)
                if (building.OwnerId == frame.PlayerId && building.IsUnderConstruction) pendingBuildings++;
            economy.text = $"주력 {names[frame.MainElement]}  ·  보유 핵 {frame.CoreBalance:N0}\n" +
                $"본진 레벨 {frame.BaseLevel}  ·  완공 시설 {frame.OwnBuildingCount}개  ·  건설 중 {pendingBuildings}개\n" +
                $"인구 {frame.Population} / {frame.PopulationCap}  ·  예약 {frame.ReservedPopulation}\n" +
                $"본진 수비대 {frame.WaitingGarrisonCount}기  ·  이동 중 증원 {frame.RallyingCount}기";
            foreach (var squad in frame.Squads)
            {
                if (squad.Id < 1 || squad.Id > dashboardSquads.Length) continue;
                TMP_Text label = dashboardSquads[squad.Id - 1];
                bool selected = (selectedSquads & (1 << (squad.Id - 1))) != 0;
                string order = frame.RecallSquad == squad.Id ? "양자 이동 시전" : squad.Order switch
                {
                    SquadOrderKind.MoveDir => "직접 이동",
                    SquadOrderKind.MoveTo => $"이동 {squad.Destination.X:0}, {squad.Destination.Y:0}",
                    _ => squad.Id == 4 ? "본진 대기" : "대기"
                };
                string name = squad.Id == 4 ? "4 수비대" : $"{squad.Id}번";
                label.text = $"{name} {squad.MemberCount}기  ·  합류 {squad.JoinedCount}기  ·  증원 {squad.ReinforcingCount}기  ·  예약 {squad.ReservedPopulation}기  ·  {order}";
                label.color = selected ? ObservatoryUi.Accent : ObservatoryUi.TextColor;
            }
            ObserveDashboardRoster(frame, rules, names);
            string ratio = frame.ConvertedShare?.ToString("P1") ?? "집계 없음";
            session.text = $"전투 승리 {frame.BattleWins:N0}회 (적 본진 격파)\n" +
                $"양성 {frame.TrainedCount:N0}기  ·  전향 {frame.ConvertedCount:N0}기\n" +
                $"새 아군 중 전향 {ratio} (초기 {rules.StartUnitCount}기 제외)";
            progress.text = frame.TrainingElement < 0 ? "양성 대기" :
                $"양성 중   {names[frame.TrainingElement]}   {Math.Max(0, (frame.TrainingEndTick - frame.Tick) * rules.DeltaTime):0.0}초";
            ObserveJourney(frame.Journey);
            ObserveStandings(frame);
        }

        private void ObserveDashboardRoster(GameplayFrame frame, GameRules rules, string[] names)
        {
            if (dashboardElements == null)
            {
                dashboardElements = new TMP_Text[rules.Elements.Count];
                dashboardElementFormats = new string[dashboardElements.Length];
                for (int index = 0; index < dashboardElements.Length; index++)
                {
                    float x = index % 7 * 77;
                    float y = 29 + index / 7 * 41;
                    ui.Icon(dashboardRoster, "Composition icon", ui.Art.Element(rules.Elements[index].Id), x + 26, y, 22, 22);
                    TMP_Text label = dashboardElements[index] = ui.Label(dashboardRoster, "Composition count", "", 12, x, y + 21, 76, 19);
                    label.alignment = TextAlignmentOptions.Center;
                    dashboardElementFormats[index] = names[index] + " {0}";
                }
            }
            dashboardRosterTotal.SetText("원소 구성 · {0}기", frame.Population);
            ReadOnlySpan<int> counts = frame.ElementCounts;
            for (int index = 0; index < dashboardElements.Length; index++)
            {
                int amount = counts[index];
                dashboardElements[index].SetText(dashboardElementFormats[index], amount);
                dashboardElements[index].color = amount > 0 ? ObservatoryUi.TextColor : ObservatoryUi.Muted;
            }
        }

        private void BuildJourney(RectTransform parent, float top, float left, float width, bool acknowledgeOnClose = true)
        {
            float column = (width - 12) * .5f;
            ui.Label(parent, "Journey total heading", "여정 누적", 18, left, top, column, 28, ObservatoryUi.Accent);
            ui.Label(parent, "Journey since last heading", "마지막 확인 이후", 18, left + column + 12, top, column, 28, ObservatoryUi.Gold);
            journeyTotal = ui.Label(parent, "Journey total", "서버 결과 수신 중…", 17, left, top + 34, column, 188);
            journeySinceLast = ui.Label(parent, "Journey since last", "", 17, left + column + 12, top + 34, column, 188);
            journeyTotal.alignment = journeySinceLast.alignment = TextAlignmentOptions.TopLeft;
            ui.Label(parent, "Journey confirmation hint", acknowledgeOnClose ?
                "서버가 확정한 결과입니다. 현황을 닫으면 확인 기준을 갱신합니다." : "이번 여정의 마지막 확정 결과입니다.",
                14, left, top + 224, width, 38, ObservatoryUi.Muted);
        }

        private void ObserveJourney(JourneyResultView journey)
        {
            if (journey.Id <= 0)
            {
                journeyTotal.text = "서버 결과 수신 중…";
                journeySinceLast.text = string.Empty;
                return;
            }
            journeyTotal.text = JourneyText(journey.Total);
            journeySinceLast.text = JourneyText(journey.SinceLast);
        }

        private static string JourneyText(JourneyTotals totals) =>
            $"전향 {totals.Converted:N0}기\n구출 {totals.Rescued:N0}기\n손실 {totals.Lost:N0}기\n" +
            $"핵 유입 {totals.CoresIn:N0}\n핵 소비 {totals.CoresSpent:N0}\n시설 파괴 {totals.BuildingsDestroyed:N0}개\n공성 승리 {totals.SiegeWins:N0}회";

        private void ObserveStandings(GameplayFrame frame)
        {
            int count = frame.Standings.Count;
            noStandings.text = "현재 접속한 플레이어가 없습니다.";
            noStandings.gameObject.SetActive(count == 0);
            for (int index = 0; index < count; index++)
            {
                if (index == standingsRows.Count) AddStandingRow(index);
                StandingRow row = standingsRows[index];
                row.Root.gameObject.SetActive(true);
                var standing = frame.Standings[index];
                if (row.PlayerId != standing.PlayerId)
                {
                    row.PlayerId = standing.PlayerId;
                    row.Player.text = standing.Nickname;
                    row.OwnerColor.color = PlayerColors.Get(standing.ColorId);
                    row.Player.color = row.Score.color = standing.PlayerId == frame.PlayerId ? ObservatoryUi.Accent : ObservatoryUi.TextColor;
                }
                if (row.LastScore != standing.Score)
                {
                    row.LastScore = standing.Score;
                    row.Score.text = standing.Score.ToString("N0");
                }
            }
            for (int index = count; index < standingsRows.Count; index++) standingsRows[index].Root.gameObject.SetActive(false);
            standingsContent.sizeDelta = new Vector2(0, count * StandingRowHeight);
        }

        private void AddStandingRow(int index)
        {
            RectTransform row = ObservatoryUi.Panel(standingsContent, "Standing", 0, index * StandingRowHeight,
                417, StandingRowHeight - 1, index % 2 == 0 ? ObservatoryUi.Raised : ObservatoryUi.Surface);
            var ownerColor = ObservatoryUi.Panel(row, "Owner color", 0, 0, 4, StandingRowHeight - 1, Color.white).GetComponent<UnityEngine.UI.Image>();
            ui.Label(row, "Rank", (index + 1).ToString(), 15, 13, 0, 47, StandingRowHeight, ObservatoryUi.Muted);
            var player = ui.Label(row, "Nickname", "", 16, 71, 0, 205, StandingRowHeight);
            player.richText = false;
            player.textWrappingMode = TextWrappingModes.NoWrap;
            player.overflowMode = TextOverflowModes.Ellipsis;
            player.enableAutoSizing = true;
            player.fontSizeMin = 11;
            player.fontSizeMax = 16;
            var score = ui.Label(row, "Total score", "0", 16, 281, 0, 133, StandingRowHeight);
            score.alignment = TextAlignmentOptions.MidlineRight;
            score.enableAutoSizing = true;
            score.fontSizeMin = 12;
            score.fontSizeMax = 16;
            standingsRows.Add(new StandingRow { Root = row, Player = player, Score = score, OwnerColor = ownerColor });
        }

        internal void ShowMatchups(GameRules rules, GameDataDocument document, string[] names)
        {
            if (matchups == null)
            {
                if (tacticalDashboard)
                {
                    BuildTacticalMatchups(rules, document, names);
                    dashboardCanvasSize = Vector2.zero;
                }
                else BuildMatchups(rules, document, names);
            }
            if (celestialMenu) MenuUiArt.ApplyBackdrop(backdropArt);
            overview.gameObject.SetActive(false);
            matchups.gameObject.SetActive(true);
            ui.MenuCue?.Invoke("hud_panel_open", false);
            first = matchupBack;
            Focus();
        }

        internal void ShowBattlefieldMatchups(GameRules rules, GameDataDocument document, string[] names, Vector2 pointer)
        {
            ShowMatchups(rules, document, names);
            dashboardFlare?.BeginOpen(pointer);
            RevealDashboardSurface(matchups);
        }

        internal bool CloseMatchups()
        {
            if (matchups == null || !matchups.gameObject.activeSelf) return false;
            matchups.gameObject.SetActive(false);
            if (celestialMenu) MenuUiArt.ApplyBackdrop(backdropArt, "Title");
            overview.gameObject.SetActive(true);
            ui.MenuCue?.Invoke("hud_panel_close", false);
            first = matchupEntry;
            Focus();
            return true;
        }

        private void BuildMatchups(GameRules rules, GameDataDocument document, string[] names)
        {
            const int width = 1120;
            matchups = Center("Element matchups", celestialMenu ? width + 56 : width, celestialMenu ? 678 : 620);
            RectTransform content = celestialMenu
                ? ObservatoryUi.Rect(matchups, "Matchup content", 28, 10, width, 650)
                : matchups;
            if (battlefieldDashboard) dashboardCanvasSize = Vector2.zero;
            Header(content, "ELEMENT MATCHUPS", "원소 상성표", dashboardFlare == null ? () => CloseMatchups() : null);
            if (dashboardFlare != null)
            {
                dashboardFlare.StyleTitle(matchups.Find("Heading").GetComponent<TMP_Text>());
                matchups.Find("Header divider").GetComponent<Image>().color = DashboardRule;
                var back = ui.PointerButton(matchups, "돌아가기", width - 160, 31, 160, 42, pointer =>
                {
                    if (!CloseMatchups()) return;
                    dashboardFlare.BeginOpen(pointer);
                    RevealDashboardSurface(overview);
                });
                StyleDashboardButton(back, false);
                first = back;
            }
            matchupBack = first;
            float bodyTop = celestialMenu ? 154 : 106;
            RectTransform graph = ObservatoryUi.Rect(content, "Matchup graph", 0, bodyTop, width, 514);
            graph.gameObject.AddComponent<MatchupGraph>().Build(ui, rules, document, names, celestialMenu);
            RectTransform table = ObservatoryUi.Rect(content, "Damage matrix", 0, bodyTop, width, 514);
            if (celestialMenu) BuildMenuDamageMatrix(table, rules, names, width);
            else BuildDamageMatrix(table, rules, names, width);
            float tabsTop = celestialMenu ? 100 : 31;
            var graphTab = ui.Button(content, "상성 그래프", celestialMenu ? 0 : 658, tabsTop, 144, 42, null);
            var tableTab = ui.Button(content, "피해 배율표", celestialMenu ? 154 : 809, tabsTop, 144, 42, null);
            void Show(bool showGraph)
            {
                graph.gameObject.SetActive(showGraph);
                table.gameObject.SetActive(!showGraph);
                if (celestialMenu)
                {
                    MenuUiArt.Style(graphTab, showGraph);
                    MenuUiArt.Style(tableTab, !showGraph);
                    return;
                }
                graphTab.targetGraphic.color = showGraph ? ObservatoryUi.Surface : ObservatoryUi.Raised;
                tableTab.targetGraphic.color = showGraph ? ObservatoryUi.Raised : ObservatoryUi.Surface;
                graphTab.GetComponentInChildren<TMP_Text>().color = showGraph ? ObservatoryUi.Accent : ObservatoryUi.TextColor;
                tableTab.GetComponentInChildren<TMP_Text>().color = showGraph ? ObservatoryUi.TextColor : ObservatoryUi.Accent;
            }
            graphTab.onClick.AddListener(() => Show(true));
            tableTab.onClick.AddListener(() => Show(false));
            Show(true);
        }

        private void BuildDamageMatrix(RectTransform table, GameRules rules, string[] names, int width)
        {
            const int labelWidth = 138, tableTop = 46;
            ui.Label(table, "Matchup directions", "공격 원소(행) → 방어 원소(열)  ·  표의 값은 공격 피해 배율입니다.",
                17, 0, 0, width, 24, ObservatoryUi.Muted);
            ui.Label(table, "Matchup legend", "1보다 크면 유리, 작으면 불리합니다. ×1은 기본 피해입니다.",
                15, 0, 23, width, 22, ObservatoryUi.Muted);
            float cellWidth = (width - labelWidth) / (float)names.Length;
            float rowHeight = 460f / (names.Length + 1);
            ObservatoryUi.Panel(table, "Column background", 0, tableTop, width, rowHeight - 1, ObservatoryUi.Raised);
            ui.Label(table, "Axes", "공격 ↓  /  방어 →", 14, 9, tableTop, labelWidth - 9, rowHeight, ObservatoryUi.Gold);
            for (int index = 0; index < names.Length; index++)
                ui.Label(table, "Defender", names[index], 14, labelWidth + index * cellWidth, tableTop, cellWidth, rowHeight)
                    .alignment = TextAlignmentOptions.Center;
            for (int attacker = 0; attacker < names.Length; attacker++)
            {
                float y = tableTop + (attacker + 1) * rowHeight;
                ObservatoryUi.Panel(table, "Attacker row", 0, y, width, rowHeight - 1,
                    attacker % 2 == 0 ? ObservatoryUi.Surface : ObservatoryUi.Raised);
                ui.Label(table, "Attacker", names[attacker], 15, 9, y, labelWidth - 9, rowHeight);
                for (int defender = 0; defender < names.Length; defender++)
                {
                    float multiplier = rules.Matchup(attacker, defender);
                    Color color = multiplier > 1 ? ObservatoryUi.Accent : multiplier < 1 ? ObservatoryUi.Danger : ObservatoryUi.Muted;
                    ui.Label(table, "Damage multiplier", $"×{multiplier:0.##}", 15,
                        labelWidth + defender * cellWidth, y, cellWidth, rowHeight, color).alignment = TextAlignmentOptions.Center;
                }
            }
        }

        private void BuildMenuDamageMatrix(RectTransform table, GameRules rules, string[] names, int width)
        {
            const float rowLabel = 140, header = 54, rowHeight = 29;
            float cellWidth = (width - rowLabel) / names.Length;
            float gridHeight = header + names.Length * rowHeight;
            ui.Label(table, "Defender axis", "방어 원소 →", 14, 45, 2, 92, 24, MenuUiArt.Gold);
            ui.Label(table, "Attacker axis", "공격 원소 ↓", 14, 10, 26, 116, 24, MenuUiArt.Gold);
            var hover = table.gameObject.AddComponent<MenuMatrixHover>();
            hover.Build(table, names.Length, rowLabel, header, cellWidth, rowHeight);
            for (int index = 0; index < names.Length; index++)
            {
                float x = rowLabel + index * cellWidth;
                float y = header + index * rowHeight;
                var sprite = ui.Art.Element(rules.Elements[index].Id);
                ui.Icon(table, "Defender icon", sprite, x + (cellWidth - 27) / 2, 1, 27, 27);
                ui.Label(table, "Defender", names[index], 14, x, 27, cellWidth, 23, MenuUiArt.Text)
                    .alignment = TextAlignmentOptions.Center;
                ui.Icon(table, "Attacker icon", sprite, 14, y + 2, 25, 25);
                ui.Label(table, "Attacker", names[index], 15, 48, y, rowLabel - 50, rowHeight, MenuUiArt.Text);
                ObservatoryUi.Panel(table, "Column divider", x, 0, 1, gridHeight, MenuUiArt.Rule);
                ObservatoryUi.Panel(table, "Row divider", 0, y, width, 1, MenuUiArt.Rule);
                for (int defender = 0; defender < names.Length; defender++)
                {
                    float multiplier = rules.Matchup(index, defender);
                    Color color = multiplier > 1 ? (Color)MenuUiArt.Teal : multiplier < 1 ? ObservatoryUi.Danger : (Color)MenuUiArt.Muted;
                    ui.Label(table, "Damage multiplier", $"×{multiplier:0.##}", 15,
                        rowLabel + defender * cellWidth, y, cellWidth, rowHeight, color).alignment = TextAlignmentOptions.Center;
                }
            }
            ObservatoryUi.Panel(table, "Table bottom", 0, gridHeight, width, 1, MenuUiArt.Rule);
            ui.Label(table, "Matchup legend", "공격 피해 배율   ·   ×1 기본 피해", 14, 0, gridHeight + 6,
                width, 24, MenuUiArt.Muted);
        }

        private RectTransform Center(string name, float width, float height)
        {
            Color surface = ObservatoryUi.Background;
            surface.a = 0.88f;
            RectTransform panel = ObservatoryUi.Panel(canvas, name, 0, 0, width, height, surface);
            ObservatoryUi.Place(panel, Vector2.one * 0.5f, Vector2.zero, new Vector2(width, height));
            if (celestialMenu)
            {
                MenuUiArt.Frame(panel);
                var fit = panel.gameObject.AddComponent<MenuCanvasFit>();
                fit.Initialize(canvas);
            }
            return panel;
        }

        private void Header(RectTransform panel, string section, string title, Action back)
        {
            if (!celestialMenu) ui.Label(panel, "Section", section, 15, 0, 3, 610, 26, ObservatoryUi.Gold);
            float inset = celestialMenu ? 22 : 0;
            ui.Label(panel, "Heading", title, celestialMenu ? 34 : 36, inset, celestialMenu ? 22 : 32,
                610, celestialMenu ? 48 : 55, celestialMenu ? MenuUiArt.Text : null);
            ObservatoryUi.Panel(panel, "Header divider", inset, 76 + (celestialMenu ? 0 : 16),
                panel.sizeDelta.x - inset * 2, celestialMenu ? 1.1f : 1, celestialMenu ? MenuUiArt.Rule : ObservatoryUi.Gold);
            if (celestialMenu) MenuUiArt.Crest(ui, panel, panel.sizeDelta.x * .5f - 100, 8, 200, 60);
            if (back != null) first = ui.Button(panel, "돌아가기", panel.sizeDelta.x - 160 - inset, 31, 160, 42, back, cue: "menu_cancel_back");
        }
    }
}

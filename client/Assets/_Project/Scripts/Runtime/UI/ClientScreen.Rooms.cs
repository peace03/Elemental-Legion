using System;
using System.Collections.Generic;
using System.Globalization;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ElementalLegion.Client.UI
{
    internal sealed partial class ClientScreen
    {
        private const int MinimumPasswordLength = 4;
        private const int MaximumPasswordLength = 8;
        private const float LobbyMemberViewportHeight = 167;
        private readonly List<Selectable> roomControls = new List<Selectable>();
        private TMP_Text lobbyTitle, lobbyStatus, lobbyCount;
        private Button addAiButton, removeAiButton;
        private TMP_Text[] memberRows, memberStates;
        private TMP_Dropdown lobbyElement;
        private TMP_Dropdown[] aiDifficultyChoices;
        private Action<int, AiDifficulty> setLobbyAiDifficulty;
        private Button readyButton, startButton, openingButton;
        private TMP_Text openingCaption;
        internal Action<bool> LobbyOpeningRequested { get; set; }
        /// <summary>싱글플레이 대기실이면 채팅과 준비 버튼을 숨기고 Ready 없이 시작할 수 있게 한다.</summary>
        internal bool LobbySingleplayer { get; private set; }
        private LobbyState visibleLobby;
        private UnityEngine.UI.Image[] memberIcons;
        private Button[] elementChoices;
        /// <summary>계정(인터넷) 또는 로컬 진행(싱글플레이)에서 해금하지 않은 시작 원소. null이면 제한이 없다.</summary>
        private bool[] lobbyLockedElements;
        /// <summary>싱글플레이 대기실에서 잠긴 원소를 누르면 부르는 로컬 해금 요청이다. null이면 잠긴 원소는 누를 수 없다.</summary>
        private Action<int> lobbyUnlock;
        private RectTransform lobbyPage;
        private TMP_Text lobbyProgress;
        private Sprite[] lobbyMedallions;
        private UnityEngine.UI.Image elementPreview;
        private TMP_Text elementPreviewName;
        private LobbyElementTooltip lobbyElementTooltip;
        private string[] lobbyStartingNames;
        private int lobbySelection = -1;
        private Button[] colorChoices;
        private LegionUiFrame[] colorSwatches;
        private Image[] memberColors;
        private RectTransform memberList;
        private Scrollbar memberScrollbar;
        private float memberRowHeight;
        private LobbyChat lobbyChat;
        private RectTransform roomPage, failureShade;
        private CanvasGroup failureUnderlay;
        private Selectable failureReturnFocus;

        internal readonly struct RoomCard
        {
            internal readonly string Title, Population, Details, ActionLabel;
            internal readonly Action Join;
            internal RoomCard(string title, int count, int capacity, bool running, Action join, bool persistent = false, bool passwordRequired = false)
            {
                Title = title;
                Population = $"{count} / {capacity}";
                Details = persistent ? "상시 월드" : running ? "게임 중" : count >= capacity ? "정원 마감" : "입장 가능";
                if (passwordRequired) Details += " · 비밀번호";
                ActionLabel = running && !persistent ? "복귀" : "입장";
                Join = join;
            }
        }

        internal void BuildRoomIndex(IReadOnlyList<RoomCard> rooms, Action create, Action refresh, Action back,
            string progression = null, IReadOnlyList<(string Label, Action Unlock)> unlocks = null)
        {
            RectTransform page = roomPage = Center("Room browser", 1060, 600);
            Header(page, "DEPLOYMENT", "방 찾기", back);
            serverBack = first.GetComponentInChildren<TMP_Text>();
            ui.Label(page, "Internet rooms heading", "인터넷 방", 21, 26, 100, 360, 39, MenuUiArt.Gold);
            var refreshButton = ui.Button(page, "새로고침", 720, 100, 140, 39, refresh);
            MenuUiArt.Style(refreshButton);
            Button createButton = ui.Button(page, "방 만들기", 870, 100, 162, 39, create);
            MenuUiArt.Style(createButton, primary: true);
            roomControls.AddRange(new Selectable[] { refreshButton, createButton });
            first = refreshButton;

            RectTransform list = ObservatoryUi.Rect(page, "Public rooms", 24, 148, 1012, 362);
            ObservatoryUi.Panel(list, "Room header rule", 0, 0, 1012, 1, MenuUiArt.Rule);
            ui.Label(list, "Room title heading", "방 제목", 16, 26, 4, 420, 29, MenuUiArt.Gold);
            ui.Label(list, "Room count heading", "인원", 16, 552, 4, 112, 29, MenuUiArt.Gold);
            ui.Label(list, "Room status heading", "상태", 16, 660, 4, 218, 29, MenuUiArt.Gold);
            var roomRows = new List<(Button Join, TMP_Text Title, TMP_Text Population, TMP_Text Details, TMP_Text Action)>();
            const int pageSize = 6;
            int pageIndex = 0;
            TMP_Text pager = ui.Label(list, "Page number", "", 15, 803, 327, 60, 32, MenuUiArt.Muted);
            pager.alignment = TextAlignmentOptions.Center;
            Button previous = ui.Button(list, "이전", 703, 327, 96, 32, null);
            Button next = ui.Button(list, "다음", 869, 327, 96, 32, null);
            MenuUiArt.Style(previous);
            MenuUiArt.Style(next);
            previous.onClick.AddListener(() => { pageIndex--; RenderPage(); });
            next.onClick.AddListener(() => { pageIndex++; RenderPage(); });
            roomControls.Add(previous);
            roomControls.Add(next);
            for (int row = 0; row < pageSize; row++)
            {
                int captured = row;
                Button joinRoom = ui.Button(list, "입장", 0, 37 + 46 * row, 1012, 40, () => rooms[pageIndex * pageSize + captured].Join());
                MenuUiArt.Style(joinRoom);
                RectTransform line = (RectTransform)joinRoom.transform;
                TMP_Text action = joinRoom.GetComponentInChildren<TMP_Text>();
                RectTransform joinPlate = ObservatoryUi.Panel(line, "Join plate", 892, 6, 104, 28, MenuUiArt.Surface);
                joinPlate.GetComponent<LegionUiFrame>().Style(6, 1, MenuUiArt.Gold);
                action.transform.SetAsLastSibling();
                ObservatoryUi.Place(action.rectTransform, Vector2.up, new Vector2(892, -4), new Vector2(104, 32));
                action.color = MenuUiArt.Text;
                ui.Icon(line, "Room icon", ui.Art.Building(BuildingKind.Base), 14, 5, 30, 30);
                TMP_Text title = ui.Label(line, "Room title", "", 18, 56, 0, 480, 40);
                title.richText = title.parseCtrlCharacters = false;
                title.overflowMode = TextOverflowModes.Ellipsis;
                TMP_Text population = ui.Label(line, "Room population", "", 16, 552, 0, 102, 40, MenuUiArt.Text);
                TMP_Text details = ui.Label(line, "Room status", "", 16, 660, 0, 225, 40, MenuUiArt.Teal);
                roomRows.Add((joinRoom, title, population, details, action));
                roomControls.Add(joinRoom);
            }
            RenderPage();
            status = ui.Label(page, "Connection status", rooms.Count == 0 ? "표시할 방이 없습니다." : "입장할 방을 선택하세요.", 16, 28, 526, 665, 42, MenuUiArt.Muted);
            if (progression != null)
            {
                // 계정 진행은 서버가 저장·검증한다. 여기서는 받은 값을 보여 주고 해금 요청만 보낸다.
                TMP_Text summary = ui.Label(page, "Account progression", progression, 14, 28, 566, 520, 30, MenuUiArt.Gold);
                summary.overflowMode = TextOverflowModes.Ellipsis;
                int count = unlocks?.Count ?? 0;
                for (int index = 0; index < count && index < 6; index++)
                {
                    var unlock = unlocks[index];
                    Button button = ui.Button(page, unlock.Label + " 해금", 556 + index * 80, 566, 76, 30, unlock.Unlock);
                    MenuUiArt.Style(button);
                    button.GetComponentInChildren<TMP_Text>().fontSize = 12;
                    roomControls.Add(button);
                }
            }

            void RenderPage()
            {
                int pageCount = Math.Max(1, (rooms.Count + pageSize - 1) / pageSize);
                pageIndex = Math.Max(0, Math.Min(pageIndex, pageCount - 1));
                pager.text = $"{pageIndex + 1}/{pageCount}";
                pager.gameObject.SetActive(pageCount > 1);
                var events = EventSystem.current;
                GameObject selection = events != null ? events.currentSelectedGameObject : null;
                previous.gameObject.SetActive(pageIndex > 0);
                next.gameObject.SetActive(pageIndex + 1 < pageCount);
                for (int row = 0; row < roomRows.Count; row++)
                {
                    int index = pageIndex * pageSize + row;
                    var line = roomRows[row];
                    line.Join.gameObject.SetActive(index < rooms.Count);
                    if (index >= rooms.Count) continue;
                    RoomCard room = rooms[index];
                    line.Title.text = room.Title;
                    line.Population.text = room.Population;
                    line.Details.text = room.Details;
                    line.Action.text = room.ActionLabel;
                }
                if (selection != null && !selection.activeInHierarchy &&
                    (selection == previous.gameObject || selection == next.gameObject) && rooms.Count > 0)
                    events.SetSelectedGameObject(roomRows[0].Join.gameObject);
            }
        }

        internal void BuildRoomForm(int capacity, Action<string, int, int, string> create, Action back)
        {
            RectTransform page = roomPage = Center("Room creation", 1060, 600);
            Header(page, "DEPLOYMENT", "방 만들기", back);
            ObservatoryUi.Panel(page, "Preview divider", 635, 120, 1, 426, MenuUiArt.Rule);
            RectTransform preview = ObservatoryUi.Rect(page, "Room preview", 656, 112, 375, 425);
            MenuUiArt.Orbits(preview);
            RectTransform core = ObservatoryUi.Rect(preview, "New world", 125, 149, 125, 125);
            MenuUiArt.Planet(core, "earth");
            serverBack = first.GetComponentInChildren<TMP_Text>();
            ui.Label(page, "Room title", "방 제목", 18, 30, 116, 184, 42, MenuUiArt.Text);
            TMP_InputField title = ui.Input(page, "", 216, 116, 384);
            title.characterLimit = M5Protocol.TitleLimit;
            title.richText = false;
            title.textComponent.richText = false;
            ((TMP_Text)title.placeholder).text = "최대 32자";
            ui.Label(page, "Minimum players", "최소 시작 인원", 18, 30, 181, 184, 42, MenuUiArt.Text);
            ui.Label(page, "Room capacity", "정원", 18, 30, 246, 184, 42, MenuUiArt.Text);
            TMP_InputField minimum = ui.Input(page, "2", 216, 181, 192);
            TMP_InputField maximum = ui.Input(page, capacity.ToString(CultureInfo.InvariantCulture), 216, 246, 192);
            minimum.contentType = maximum.contentType = TMP_InputField.ContentType.IntegerNumber;
            minimum.characterLimit = maximum.characterLimit = 2;
            RectTransform passwordArea = ObservatoryUi.Rect(page, "Room password", 30, 311, 570, 48);
            ui.Label(passwordArea, "Password label", "비밀번호 (선택)", 18, 0, 0, 184, 42, MenuUiArt.Text);
            TMP_InputField password = RoomPasswordInput(passwordArea, 186, 0, 384);
            for (int row = 0; row < 4; row++)
                ObservatoryUi.Panel(page, "Form divider", 30, 169 + row * 65, 570, 1, MenuUiArt.Rule);
            bool requiresPasswordReentry = false;
            status = ui.Label(page, "Creation status", "", 15, 30, 373, 570, 43, MenuUiArt.Muted);
            Button submit = ui.Button(page, "방 만들기", 30, 430, 570, 52, () =>
            {
                if (!M5Protocol.IsSafeText(title.text.Trim(), M5Protocol.TitleLimit) ||
                    !int.TryParse(minimum.text, out int min) || !int.TryParse(maximum.text, out int max) || min < 2 || min > max || max > capacity)
                { status.text = $"방 제목과 인원을 확인하세요. 시작은 최소 2명, 정원은 최대 {capacity}명입니다."; return; }
                string pin = password.text;
                if (requiresPasswordReentry && pin.Length == 0)
                { status.text = "보호 방의 비밀번호를 다시 입력하세요."; return; }
                if (pin.Length > 0 && !IsRoomPassword(pin))
                { status.text = "비밀번호는 숫자 4~8자리여야 합니다."; return; }
                requiresPasswordReentry = pin.Length > 0;
                password.SetTextWithoutNotify("");
                create(title.text.Trim(), min, max, pin);
            }, true);
            MenuUiArt.Style(submit, primary: true);
            roomControls.AddRange(new Selectable[] { title, minimum, maximum, password, submit });
            first = title;
        }

        internal void BuildRoomPassword(string title, Action<string> join, Action back)
        {
            if (roomPage != null) SetRoomPageInput(false);
            roomControls.Clear();
            RectTransform shade = RoomShade("Protected room shade");
            RectTransform page = roomPage = RoomDialog(shade, "Protected room", 540, 324);
            RectTransform lockIcon = ObservatoryUi.Panel(page, "Lock shackle", 261, -15, 18, 19, MenuUiArt.Surface);
            lockIcon.GetComponent<LegionUiFrame>().Style(6, 2, MenuUiArt.Gold);
            RectTransform lockBody = ObservatoryUi.Panel(page, "Lock body", 256, -4, 28, 20, MenuUiArt.Gold);
            lockBody.GetComponent<LegionUiFrame>().Style(3, 1, MenuUiArt.Gold);
            ObservatoryUi.Panel(lockBody, "Keyhole", 13, 6, 3, 8, MenuUiArt.Surface);
            ui.Label(page, "Heading", "비밀번호 입력", 31, 24, 24, 492, 50, MenuUiArt.Text).alignment = TextAlignmentOptions.Center;
            TMP_Text room = ui.Label(page, "Room title", "", 18, 26, 78, 488, 32, MenuUiArt.Gold);
            room.alignment = TextAlignmentOptions.Center;
            room.richText = room.parseCtrlCharacters = false;
            room.text = title;
            room.overflowMode = TextOverflowModes.Ellipsis;
            ObservatoryUi.Panel(page, "Dialog divider", 34, 115, 472, 1, MenuUiArt.Rule);
            ui.Label(page, "Password label", "방 비밀번호", 18, 41, 140, 145, 42, MenuUiArt.Text);
            TMP_InputField password = RoomPasswordInput(page, 187, 140, 311);
            status = ui.Label(page, "Join status", "숫자 4~8자리", 15, 42, 186, 455, 43, MenuUiArt.Muted);
            status.alignment = TextAlignmentOptions.Center;
            Button cancel = ui.Button(page, "돌아가기", 41, 244, 217, 47, back, cue: "menu_cancel_back");
            MenuUiArt.Style(cancel);
            serverBack = cancel.GetComponentInChildren<TMP_Text>();
            Button submit = ui.Button(page, "입장", 277, 244, 221, 47, () =>
            {
                string pin = password.text;
                if (!IsRoomPassword(pin))
                { status.text = "비밀번호는 숫자 4~8자리여야 합니다."; return; }
                password.SetTextWithoutNotify("");
                join(pin);
            }, true);
            MenuUiArt.Style(submit, selected: true);
            roomControls.AddRange(new Selectable[] { password, submit });
            first = password;
        }

        private RectTransform RoomShade(string name)
        {
            RectTransform shade = ObservatoryUi.Panel(canvas, name, 0, 0, 0, 0, new Color32(1, 7, 12, 201), true);
            ObservatoryUi.Fill(shade);
            return shade;
        }

        private static RectTransform RoomDialog(RectTransform shade, string name, float width, float height)
        {
            RectTransform dialog = ObservatoryUi.Panel(shade, name, 0, 0, width, height, MenuUiArt.Surface, true);
            ObservatoryUi.Place(dialog, Vector2.one * .5f, Vector2.zero, new Vector2(width, height));
            MenuUiArt.Frame(dialog, dialog: true);
            return dialog;
        }

        private CanvasGroup SetRoomPageInput(bool enabled)
        {
            if (!roomPage.TryGetComponent(out CanvasGroup controls)) controls = roomPage.gameObject.AddComponent<CanvasGroup>();
            controls.interactable = controls.blocksRaycasts = enabled;
            return controls;
        }

        internal void ShowRoomFailure(string message)
        {
            if (failureShade != null) return;
            SetConnecting(false, message);
            failureReturnFocus = first;
            failureUnderlay = SetRoomPageInput(false);
            failureShade = RoomShade("Connection failure shade");
            RectTransform dialog = RoomDialog(failureShade, "Connection failure", 540, 295);
            RectTransform alert = ObservatoryUi.Panel(dialog, "Alert badge", 248, -19, 44, 40, MenuUiArt.Surface);
            alert.GetComponent<LegionUiFrame>().Style(14, 1, MenuUiArt.Gold);
            ui.Label(alert, "Alert mark", "!", 23, 0, 0, 44, 39, MenuUiArt.Gold).alignment = TextAlignmentOptions.Center;
            ui.Label(dialog, "Failure title", "연결 실패", 29, 30, 33, 480, 48, MenuUiArt.Gold).alignment = TextAlignmentOptions.Center;
            TMP_Text detail = ui.Label(dialog, "Failure detail", "", 17, 35, 99, 470, 78, MenuUiArt.Text);
            detail.richText = detail.parseCtrlCharacters = false;
            detail.text = message;
            detail.alignment = TextAlignmentOptions.Center;
            Button back = ui.Button(dialog, "돌아가기", 146, 211, 248, 46,
                () => CloseRoomFailure(), cue: "menu_cancel_back");
            MenuUiArt.Style(back);
            first = back;
            Focus();
        }

        internal bool CloseRoomFailure()
        {
            if (failureShade == null) return false;
            failureShade.gameObject.SetActive(false);
            Destroy(failureShade.gameObject);
            failureShade = null;
            failureUnderlay.interactable = failureUnderlay.blocksRaycasts = true;
            first = failureReturnFocus;
            Focus();
            return true;
        }

        private TMP_InputField RoomPasswordInput(Transform parent, float x, float y, float width)
        {
            TMP_InputField input = ui.Input(parent, "", x, y, width);
            input.contentType = TMP_InputField.ContentType.Pin;
            input.characterLimit = MaximumPasswordLength;
            ((TMP_Text)input.placeholder).text = "숫자 4~8자리";
            return input;
        }

        private static bool IsRoomPassword(string value)
        {
            if (value.Length is < MinimumPasswordLength or > MaximumPasswordLength) return false;
            foreach (char digit in value)
                if (digit is < '0' or > '9') return false;
            return true;
        }

        internal void BuildLobby(string[] names, GameRules rules, int chosen, int capacity,
            Action<int, bool> setReady, Action<int> setAiCount, Action<int, AiDifficulty> setAiDifficulty, Action start, Action leave,
            Action<int> setColor)
        {
            setLobbyAiDifficulty = setAiDifficulty;
            lobbyLockedElements = null;
            lobbyUnlock = null;
            lobbyProgress = null;
            RectTransform page = Center("Lobby", 1120, 650);
            lobbyPage = page;
            Header(page, "DEPLOYMENT", "대기실", leave);
            lobbyCount = ui.Label(page, "Lobby player count", $"0 / {capacity}", 22, 725, 32, 164, 42, MenuUiArt.Gold);
            lobbyCount.alignment = TextAlignmentOptions.MidlineRight;
            first.GetComponentInChildren<TMP_Text>().text = "대기실 나가기";
            RectTransform people = ObservatoryUi.Panel(page, "Lobby members", 24, 105, 672, 218, MenuUiArt.Surface);
            people.GetComponent<LegionUiFrame>().Style(8, 1, MenuUiArt.Rule);
            lobbyTitle = ui.Label(people, "Room title", "", 23, 13, 3, 532, 40, MenuUiArt.Gold);
            ui.Label(people, "Participants heading", "참가자", 16, 551, 3, 106, 40, MenuUiArt.Muted)
                .alignment = TextAlignmentOptions.MidlineRight;
            lobbyTitle.richText = lobbyTitle.parseCtrlCharacters = false;
            lobbyTitle.textWrappingMode = TextWrappingModes.NoWrap;
            lobbyTitle.enableAutoSizing = true;
            lobbyTitle.fontSizeMin = 15;
            lobbyTitle.fontSizeMax = 23;
            lobbyTitle.overflowMode = TextOverflowModes.Ellipsis;
            memberRows = new TMP_Text[capacity];
            memberStates = new TMP_Text[capacity];
            memberIcons = new UnityEngine.UI.Image[capacity];
            memberColors = new Image[capacity];
            aiDifficultyChoices = new TMP_Dropdown[capacity];
            GameObject memberScrollRoot = RuntimeUiControls.CreateScrollView();
            memberScrollRoot.name = "Lobby member scroll";
            memberScrollRoot.transform.SetParent(people, false);
            ObservatoryUi.Place((RectTransform)memberScrollRoot.transform, Vector2.up, new Vector2(12, -43), new Vector2(648, LobbyMemberViewportHeight));
            memberScrollRoot.GetComponent<Image>().color = Color.clear;
            var memberScroll = memberScrollRoot.GetComponent<ScrollRect>();
            memberScroll.horizontal = false;
            memberScroll.horizontalScrollbar.gameObject.SetActive(false);
            memberScroll.horizontalScrollbar = null;
            memberScroll.movementType = ScrollRect.MovementType.Clamped;
            memberScroll.scrollSensitivity = 30;
            ObservatoryUi.StyleScroll(memberScroll);
            memberList = memberScroll.content;
            memberList.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 0);
            memberList.anchoredPosition = Vector2.zero;
            memberScrollbar = memberScroll.verticalScrollbar;
            memberScrollbar.gameObject.SetActive(false);
            float rowHeight = memberRowHeight = Mathf.Clamp(LobbyMemberViewportHeight / capacity, 28, 44);
            for (int index = 0; index < capacity; index++)
            {
                RectTransform row = ObservatoryUi.Panel(memberList, "Participant", 0, rowHeight * index, 638, rowHeight - 2, MenuUiArt.Raised);
                row.GetComponent<LegionUiFrame>().Style(4, 1, MenuUiArt.Rule);
                memberColors[index] = ObservatoryUi.Panel(row, "Owner color", 7, (rowHeight - 10) * .5f, 8, 8, Color.white).GetComponent<Image>();
                memberColors[index].rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
                float iconSize = Mathf.Min(35, rowHeight - 7);
                memberIcons[index] = ui.Icon(row, "Participant element", ui.Art.Building(BuildingKind.Base), 21, 2, iconSize, iconSize);
                memberRows[index] = ui.Label(row, "Member", "", 15, 60, 0, 332, rowHeight - 2);
                memberRows[index].richText = memberRows[index].parseCtrlCharacters = false;
                memberRows[index].textWrappingMode = TextWrappingModes.NoWrap;
                memberStates[index] = ui.Label(row, "Ready state", "", 14, 398, 0, 109, rowHeight - 2, MenuUiArt.Teal);
                row.gameObject.SetActive(false);
            }
            lobbyChat = new LobbyChat(ui, page);
            RectTransform options = ObservatoryUi.Rect(page, "Lobby actions", 706, 105, 396, 437);
            ui.Label(options, "Element", "주력 원소", 21, 23, 0, 184, 35, MenuUiArt.Gold);
            ObservatoryUi.Panel(options, "Element rule", 23, 41, 362, 1, MenuUiArt.Rule);
            lobbyElement = ui.Dropdown(options, names, chosen, 23, 64, 368);
            lobbyElement.onValueChanged.AddListener(index =>
            {
                // 잠긴 원소는 드롭다운으로도 고를 수 없다. 이전 선택으로 되돌린다.
                if (LobbyElementLocked(index)) { lobbyElement.SetValueWithoutNotify(Math.Max(0, lobbySelection)); RefreshLobbyElement(); return; }
                setReady(index, false);
            });
            lobbyElement.gameObject.SetActive(false);
            lobbyStartingNames = names;
            lobbyMedallions = new Sprite[rules.Elements.Count];
            for (int index = 0; index < lobbyMedallions.Length; index++)
                lobbyMedallions[index] = MenuUiArt.Medallion(ui, rules.Elements[index].Id);
            elementPreview = ui.Icon(options, "Selected element", lobbyMedallions[rules.StartingElements[chosen]], 225, 4, 28, 28);
            elementPreviewName = ui.Label(options, "Selected element name", names[chosen], 17, 260, 1, 125, 34, MenuUiArt.Teal);
            elementChoices = new Button[names.Length];
            lobbyElementTooltip = new LobbyElementTooltip(ui, page);
            for (int index = 0; index < names.Length; index++)
            {
                int option = index;
                Button choice = ui.Button(options, names[index], 23 + index % 4 * 92 + (index / 4) * 34, 50 + index / 4 * 75, 73, 69, () =>
                {
                    // 싱글플레이에서 잠긴 원소를 누르면 고르는 대신 로컬 경험치로 해금을 요청한다.
                    if (LobbyElementLocked(option)) { lobbyUnlock?.Invoke(option); return; }
                    lobbyElement.SetValueWithoutNotify(option);
                    RefreshLobbyElement();
                    setReady(option, false);
                }, cue: "menu_selection_changed");
                ui.Icon(choice.transform, "Element icon", lobbyMedallions[rules.StartingElements[index]], 14, 2, 45, 45);
                BuildLobbyElementLock(choice.transform);
                TMP_Text caption = choice.GetComponentInChildren<TMP_Text>();
                caption.fontSize = 12;
                ObservatoryUi.Place(caption.rectTransform, Vector2.up, new Vector2(1, -47), new Vector2(71, 20));
                choice.gameObject.AddComponent<LobbyElementHover>().Bind(lobbyElementTooltip, names[index],
                    rules.Elements[rules.StartingElements[index]].Role);
                elementChoices[index] = choice;
            }
            ui.Label(options, "Owner color label", "소유 색상", 18, 23, 205, 368, 32, MenuUiArt.Gold);
            ObservatoryUi.Panel(options, "Color rule", 23, 241, 362, 1, MenuUiArt.Rule);
            colorChoices = new Button[PlayerPalette.Count];
            colorSwatches = new LegionUiFrame[PlayerPalette.Count];
            for (int index = 0; index < colorChoices.Length; index++)
            {
                int option = index;
                Button choice = null;
                choice = ui.Button(options, string.Empty, 23 + index % 5 * 73, 251 + index / 5 * 52,
                    66, 43, () => { if (choice.interactable) setColor(option); }, cue: "menu_selection_changed");
                choice.name = "Owner color " + (index + 1).ToString("D2");
                var swatch = ObservatoryUi.Panel(choice.transform, "Swatch", 20, 9, 26, 26, PlayerColors.Get(index)).GetComponent<LegionUiFrame>();
                swatch.rectTransform.pivot = Vector2.one * .5f;
                swatch.rectTransform.anchoredPosition = new Vector2(33, -21);
                swatch.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
                swatch.Style(1, 1, MenuUiArt.Gold);
                swatch.transform.SetAsFirstSibling();
                colorChoices[index] = choice;
                colorSwatches[index] = swatch;
            }
            addAiButton = ui.Button(page, "AI 추가", 24, 552, 168, 43, () => setAiCount(visibleLobby.AiCount + 1));
            removeAiButton = ui.Button(page, "AI 제거", 203, 552, 168, 43, () => setAiCount(visibleLobby.AiCount - 1));
            readyButton = ui.Button(page, "준비", 389, 552, 307, 43, () => setReady(lobbyElement.value, !visibleLobby.Members[visibleLobby.SelfIndex].Ready), true);
            openingButton = ui.Button(page, "게임 시작 연출", 728, 510, 363, 34, () =>
            {
                if (openingButton.interactable && visibleLobby.SelfIndex == 0)
                    LobbyOpeningRequested?.Invoke(!visibleLobby.OpeningEnabled);
            }, cue: "menu_selection_changed");
            openingButton.name = "Game opening setting";
            openingButton.interactable = false;
            openingCaption = openingButton.GetComponentInChildren<TMP_Text>(true);
            openingCaption.fontSize = 16;
            startButton = ui.Button(page, "게임 시작", 728, 549, 363, 48, start, true);
            MenuUiArt.Style(addAiButton);
            MenuUiArt.Style(removeAiButton);
            MenuUiArt.Style(readyButton);
            MenuUiArt.Style(startButton, selected: true);
            lobbyStatus = ui.Label(page, "Lobby status", "", 13, 25, 600, 1066, 28, MenuUiArt.Muted);
            ui.Label(page, "Palette credit", "소유 색상은 건물과 바닥 링에 적용됩니다.  ·  팔레트: HoloViz / Peter Kovesi, Colorcet (CC BY 4.0), 밝기 보정", 10,
                25, 628, 1066, 16, MenuUiArt.Muted);
            RefreshLobbyElement();
            first = readyButton;
        }

        internal void ConfigureLobbyChat(int maxLength, Func<string, bool> send) => lobbyChat.Bind(maxLength, send);

        /// <summary>싱글플레이 대기실 전용 설정이다. 혼자 하는 방에는 채팅이 없고 준비 단계도 없다.</summary>
        internal void ConfigureLobbySingleplayer()
        {
            LobbySingleplayer = true;
            lobbyChat.Hide();
            readyButton.gameObject.SetActive(false);
            first = startButton;
        }

        internal void SetLobbyChat(IReadOnlyList<LobbyChatMessage> messages) => lobbyChat.SetHistory(messages);

        /// <summary>
        /// 해금하지 않은 원소 버튼을 잠근다. 서버(인터넷)·로컬 세션(싱글플레이)도 잠긴 원소 변경을 거절하므로 표시용이다.
        /// unlock이 있으면(싱글플레이) 잠긴 버튼을 누를 때 해금을 요청하고, summary는 준비 버튼 자리에 진행 상태로 보여 준다.
        /// 해금 뒤 다시 불러 표시를 갱신한다.
        /// </summary>
        internal void SetLobbyLockedElements(bool[] locked, Action<int> unlock = null, string summary = null)
        {
            lobbyLockedElements = locked;
            lobbyUnlock = unlock;
            if (summary != null && lobbyPage != null)
            {
                if (lobbyProgress == null)
                {
                    lobbyProgress = ui.Label(lobbyPage, "Local progression", "", 13, 389, 548, 307, 50, MenuUiArt.Gold);
                    lobbyProgress.alignment = TextAlignmentOptions.MidlineLeft;
                }
                lobbyProgress.text = summary;
            }
            if (elementChoices == null || lobbyStartingNames == null) return;
            bool selfReady = visibleLobby.Members != null && visibleLobby.Members.Length > visibleLobby.SelfIndex &&
                             visibleLobby.Members[visibleLobby.SelfIndex].Ready;
            for (int index = 0; index < elementChoices.Length && index < lobbyStartingNames.Length; index++)
            {
                bool isLocked = LobbyElementLocked(index);
                elementChoices[index].interactable = !selfReady && (!isLocked || unlock != null);
                elementChoices[index].GetComponentInChildren<TMP_Text>().text =
                    lobbyStartingNames[index] + (!isLocked ? "" : unlock != null ? " · 해금" : " · 잠김");
                ShowLobbyElementLock(elementChoices[index], isLocked);
            }
        }

        /// <summary>
        /// 원소 메달 오른쪽 위에 붙는 자물쇠. 잠긴 원소만 켜서 글자를 읽지 않아도 한눈에 구분되게 한다.
        /// 버튼 클릭을 가로채지 않도록 레이캐스트는 끈다.
        /// </summary>
        private static void BuildLobbyElementLock(Transform choice)
        {
            RectTransform icon = ObservatoryUi.Rect(choice, "Element lock", 47, 2, 18, 22);
            var plate = ObservatoryUi.Rect(icon, "Lock plate", 0, 0, 18, 22).gameObject.AddComponent<LegionUiFrame>();
            plate.color = new Color32(18, 16, 14, 215);
            plate.raycastTarget = false;
            plate.Style(3, 1, MenuUiArt.Gold);
            var shackle = ObservatoryUi.Rect(icon, "Lock shackle", 5, 3, 8, 9).gameObject.AddComponent<LegionUiFrame>();
            shackle.color = Color.clear;
            shackle.raycastTarget = false;
            shackle.Style(3, 1.6f, MenuUiArt.Gold);
            var body = ObservatoryUi.Rect(icon, "Lock body", 3, 9, 12, 10).gameObject.AddComponent<LegionUiFrame>();
            body.color = MenuUiArt.Gold;
            body.raycastTarget = false;
            body.Style(1, 1, MenuUiArt.Gold);
            var keyhole = ObservatoryUi.Panel(body.rectTransform, "Keyhole", 5, 3, 2, 4, MenuUiArt.Surface).GetComponent<Graphic>();
            keyhole.raycastTarget = false;
            icon.gameObject.SetActive(false);
        }

        private static void ShowLobbyElementLock(Button choice, bool locked)
        {
            Transform icon = choice.transform.Find("Element lock");
            if (icon != null) icon.gameObject.SetActive(locked);
            // 잠긴 원소 메달은 흐리게 해 자물쇠와 함께 쓸 수 없는 상태임을 보여 준다.
            Image medallion = choice.transform.Find("Element icon")?.GetComponent<Image>();
            if (medallion != null) medallion.color = locked ? new Color(.55f, .55f, .55f, .8f) : Color.white;
        }

        private bool LobbyElementLocked(int index) =>
            lobbyLockedElements != null && index < lobbyLockedElements.Length && lobbyLockedElements[index];

        internal bool ConsumeLobbyChatCancel(bool escapePressed) => lobbyChat?.ConsumeCancel(escapePressed) == true;

        internal void SetLobbyStarting(bool opening)
        {
            lobbyChat.SetAvailable(false);
            lobbyStatus.text = opening ? "전장과 시작 연출을 준비하는 중…" : "전장에 입장하는 중…";
        }

        private void RefreshLobbyElement()
        {
            if (lobbySelection == lobbyElement.value) return;
            lobbySelection = lobbyElement.value;
            elementPreview.sprite = elementChoices[lobbySelection].transform.Find("Element icon").GetComponent<Image>().sprite;
            elementPreviewName.text = lobbyStartingNames[lobbySelection];
            for (int index = 0; index < elementChoices.Length; index++)
                MenuUiArt.Style(elementChoices[index], selected: index == lobbySelection);
        }

        internal void SetLobby(LobbyState lobby, string[] allNames, IReadOnlyList<int> starting, LobbyError? error, bool recovering = false)
        {
            visibleLobby = lobby;
            lobbyTitle.text = lobby.Title;
            int occupied = lobby.Members.Length + lobby.AiCount;
            lobbyCount.text = $"{occupied} / {lobby.Capacity}";
            float listHeight = memberRowHeight * occupied;
            float maximumOffset = Mathf.Max(0, listHeight - LobbyMemberViewportHeight);
            memberList.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, listHeight);
            float offset = Mathf.Clamp(memberList.anchoredPosition.y, 0, maximumOffset);
            memberList.anchoredPosition = new Vector2(0, offset);
            memberScrollbar.SetValueWithoutNotify(maximumOffset > 0 ? 1 - offset / maximumOffset : 1);
            memberScrollbar.gameObject.SetActive(maximumOffset > 0);
            lobbyChat.SetAvailable(!recovering);
            bool allReady = occupied >= lobby.MinimumPlayers;
            int otherHumanColors = 0;
            for (int index = 0; index < memberRows.Length; index++)
            {
                memberRows[index].transform.parent.gameObject.SetActive(index < occupied);
                if (aiDifficultyChoices[index] != null)
                    aiDifficultyChoices[index].gameObject.SetActive(index < occupied && index >= lobby.Members.Length);
                if (index >= occupied) continue;
                if (index >= lobby.Members.Length)
                {
                    int aiIndex = index - lobby.Members.Length;
                    memberRows[index].text = $"AI 군단 {aiIndex + 1}";
                    memberStates[index].text = "준비 완료";
                    memberStates[index].color = MenuUiArt.Teal;
                    memberColors[index].color = PlayerColors.Get(lobby.AiColorIds[aiIndex]);
                    memberRows[index].color = MenuUiArt.Text;
                    memberIcons[index].sprite = ui.Art.Building(BuildingKind.Base);
                    TMP_Dropdown difficulty = aiDifficultyChoices[index];
                    if (difficulty == null)
                    {
                        int rowIndex = index;
                        var row = (RectTransform)memberRows[index].transform.parent;
                        difficulty = ui.Dropdown(row, new[] { "쉬움", "보통", "어려움" }, (int)AiDifficulty.Normal, 510, 1, 126);
                        difficulty.name = "AI difficulty";
                        ((RectTransform)difficulty.transform).sizeDelta = new Vector2(126, row.rect.height - 2);
                        difficulty.captionText.fontSize = 14;
                        difficulty.captionText.rectTransform.offsetMin = new Vector2(8, 0);
                        difficulty.captionText.rectTransform.offsetMax = new Vector2(-25, 0);
                        aiDifficultyChoices[index] = difficulty;
                        difficulty.onValueChanged.AddListener(value =>
                        {
                            if (!difficulty.interactable || visibleLobby.SelfIndex != 0) return;
                            int ai = rowIndex - visibleLobby.Members.Length;
                            if (ai >= 0 && ai < visibleLobby.AiCount) setLobbyAiDifficulty(ai, (AiDifficulty)value);
                        });
                    }
                    difficulty.SetValueWithoutNotify((int)lobby.AiDifficulties[aiIndex]);
                    difficulty.interactable = lobby.SelfIndex == 0 && !recovering;
                    continue;
                }
                LobbyMember member = lobby.Members[index];
                if (index != lobby.SelfIndex) otherHumanColors |= 1 << member.ColorId;
                string role = (index == 0 ? "방장  " : "") + (index == lobby.SelfIndex ? "나  " : "");
                memberRows[index].text = $"{role}{member.Nickname}   ·   {allNames[member.Element]}";
                memberStates[index].text = member.Ready ? "준비 완료" : "대기 중";
                memberStates[index].color = member.Ready ? MenuUiArt.Teal : MenuUiArt.Muted;
                memberColors[index].color = PlayerColors.Get(member.ColorId);
                memberRows[index].color = MenuUiArt.Text;
                memberIcons[index].sprite = lobbyMedallions[member.Element];
                allReady &= member.Ready;
            }
            LobbyMember self = lobby.Members[lobby.SelfIndex];
            for (int color = 0; color < colorChoices.Length; color++)
            {
                bool taken = (otherHumanColors & (1 << color)) != 0;
                Button choice = colorChoices[color];
                choice.interactable = !self.Ready && !recovering && !taken;
                bool selected = color == self.ColorId;
                var frame = (LegionUiFrame)choice.targetGraphic;
                frame.Style(ui.Art.CornerCut, selected ? 2 : ui.Art.LineWidth,
                    selected ? Color.white : taken ? (Color)MenuUiArt.Rule : ObservatoryUi.Gold);
                Color swatchColor = PlayerColors.Get(color);
                LegionUiFrame swatch = colorSwatches[color];
                swatch.color = taken ? Color.Lerp(swatchColor, MenuUiArt.Surface, .65f) : swatchColor;
                swatch.Style(1, 1, taken ? MenuUiArt.Rule : MenuUiArt.Gold);
            }
            // 준비가 확정되기 전에는 대기실 갱신으로 고르는 중인 원소를 덮어쓰지 않는다.
            if (self.Ready)
                for (int index = 0; index < starting.Count; index++)
                    if (starting[index] == self.Element) lobbyElement.SetValueWithoutNotify(index);
            lobbyElement.interactable = !self.Ready && !recovering;
            for (int index = 0; index < elementChoices.Length; index++)
                elementChoices[index].interactable = !self.Ready && !recovering && (!LobbyElementLocked(index) || lobbyUnlock != null);
            RefreshLobbyElement();
            readyButton.interactable = !recovering;
            readyButton.GetComponentInChildren<TMP_Text>().text = self.Ready ? "준비 취소" : "준비";
            bool host = lobby.SelfIndex == 0;
            addAiButton.gameObject.SetActive(host);
            removeAiButton.gameObject.SetActive(host);
            startButton.gameObject.SetActive(host);
            addAiButton.interactable = !recovering && occupied < lobby.Capacity;
            removeAiButton.interactable = !recovering && lobby.AiCount > 0;
            // 싱글플레이는 인원 부족을 서버 오류(NotEnoughPlayers)로 안내하므로 버튼을 막지 않는다.
            startButton.interactable = !recovering && (allReady || LobbySingleplayer);
            openingButton.interactable = host && !recovering && LobbyOpeningRequested != null;
            openingCaption.text = lobby.OpeningEnabled ? "게임 시작 연출  켜짐" : "게임 시작 연출  꺼짐";
            MenuUiArt.Style(openingButton, selected: lobby.OpeningEnabled);
            string summary = LobbySingleplayer ? $"AI {lobby.AiCount}명 · AI를 포함해 2명 이상이면 바로 시작할 수 있습니다." : $"플레이어 {lobby.Members.Length}명 · AI {lobby.AiCount}명 · 시작 최소 {lobby.MinimumPlayers}명 · 모두 준비하면 시작할 수 있습니다. AI에는 남은 색이 자동 배정됩니다.";
            lobbyStatus.text = recovering ? "연결 복구 중…" : error switch
            {
                LobbyError.NotHost => "방장만 대기실 설정을 변경하거나 게임을 시작할 수 있습니다.",
                LobbyError.NotEnoughPlayers => "AI를 포함해 2명 이상이어야 시작할 수 있습니다.",
                LobbyError.NotReady => "최소 인원과 준비 상태를 확인하세요.",
                LobbyError.SpawnFailed => "모두가 시작할 자리를 확보하지 못했습니다.",
                LobbyError.InvalidState => "대기실 상태가 바뀌었습니다.",
                LobbyError.InvalidPacket => "대기실 명령을 처리하지 못했습니다.",
                LobbyError.RoomFull => "방에 빈자리가 없습니다.",
                LobbyError.ColorTaken => "다른 플레이어가 선택한 색상입니다. 다른 색을 골라 주세요.",
                _ => summary
            };
        }
    }
}

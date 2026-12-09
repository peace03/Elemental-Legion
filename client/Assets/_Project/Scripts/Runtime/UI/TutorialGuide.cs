using System.Collections.ObjectModel;
using ElementalLegion.Client.Input;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ElementalLegion.Client.UI
{
    /// <summary>
    /// 튜토리얼 목표 카드와 HUD 강조 테두리다. 진행 판정은 로컬 세션이 하고, 이 화면은 상태를 읽어 보여 주며
    /// 건너뛰기 요청만 보낸다. 키 이름은 현재 <see cref="ControlBindings"/>에서 매번 읽어 사용자가 바꾼 키를 따른다.
    /// </summary>
    internal sealed class TutorialGuide
    {
        private const float Width = 344;
        private const float Left = 16, Top = 104;
        private const float Padding = 14, HeaderHeight = 30, LineHeight = 23, SkipHeight = 32;
        /// <summary>HUD(기본)·채팅(32) 위, 치트(40)·일시정지(50)·결과(70) 아래에 둔다.</summary>
        private const int SortingOrder = 35;
        /// <summary>강조 테두리가 대상 바깥으로 벗어나는 여백(Canvas 픽셀)과 선 두께다.</summary>
        private const float HighlightPadding = 6, HighlightThickness = 3;
        /// <summary>전투·전향 단계에서 목표 카드 옆에 띄우는 시너지 문서의 크기(Canvas 픽셀)다.</summary>
        private const float SynergyWidth = 420, SynergyHeight = 470;
        /// <summary>강조 테두리가 밝아졌다 어두워지는 주기(초)다. 동작 줄이기에서는 멈춘다.</summary>
        private const float PulsePeriod = 1.2f;

        private readonly ObservatoryUi ui;
        private readonly CombatHud hud;
        private readonly RectTransform canvas, card, highlight;
        private RectTransform synergy;
        private GameRules synergyRules;
        private readonly TMP_Text heading, intro;
        private readonly TMP_Text[] lines = new TMP_Text[4];
        private readonly Button skip;
        private readonly Image[] edges = new Image[4];
        private readonly Vector3[] corners = new Vector3[4];
        private ClientConnection connection;
        private ControlBindings controls;
        private int shownStage = -1, shownRevision = -1;
        private ulong shownDone = ulong.MaxValue;

        internal TutorialGuide(Transform parent, ObservatoryUi ui, CombatHud hud)
        {
            this.ui = ui;
            this.hud = hud;
            canvas = ObservatoryUi.Canvas(parent, "Tutorial guide", SortingOrder);
            highlight = ObservatoryUi.Rect(canvas, "Tutorial highlight", 0, 0, 0, 0);
            for (int index = 0; index < edges.Length; index++)
            {
                edges[index] = ObservatoryUi.Rect(highlight, "Edge " + index, 0, 0, 0, 0).gameObject.AddComponent<Image>();
                edges[index].color = ObservatoryUi.Accent;
                edges[index].raycastTarget = false;
            }
            card = ObservatoryUi.Panel(canvas, "Tutorial card", Left, Top, Width, 200, ObservatoryUi.Surface, blocksInput: true);
            heading = ui.Label(card, "Tutorial heading", "", 17, Padding, 6, Width - Padding * 2, HeaderHeight, ObservatoryUi.Gold);
            intro = ui.Label(card, "Tutorial intro", "", 14, Padding, HeaderHeight + 6, Width - Padding * 2, 40, ObservatoryUi.Muted);
            intro.overflowMode = TextOverflowModes.Overflow;
            intro.textWrappingMode = TextWrappingModes.Normal;
            intro.alignment = TextAlignmentOptions.TopLeft;
            for (int index = 0; index < lines.Length; index++)
            {
                lines[index] = ui.Label(card, "Tutorial objective " + index, "", 14, Padding, 0, Width - Padding * 2, LineHeight);
                lines[index].enableAutoSizing = true;
                lines[index].fontSizeMin = 11;
                lines[index].fontSizeMax = 14;
            }
            skip = ui.Button(card, "이 단계 건너뛰기", Padding, 0, Width - Padding * 2, SkipHeight, Skip);
            canvas.gameObject.SetActive(false);
        }

        internal bool IsVisible => canvas.gameObject.activeSelf;
        /// <summary>튜토리얼에서 보여 주는 도감 탭은 시너지 하나뿐이다.</summary>
        internal bool SynergyVisible => synergy != null && synergy.gameObject.activeSelf;
        internal string Heading => heading.text;
        internal string IntroText => intro.text;
        internal RectTransform Highlight => highlight;
        internal string Objective(int index) => lines[index].gameObject.activeSelf ? lines[index].text : null;
        internal bool HighlightVisible => highlight.gameObject.activeSelf;
        internal Button SkipButton => skip;

        internal void Bind(ClientConnection transport, ControlBindings bindings)
        {
            connection = transport;
            controls = bindings;
            shownStage = shownRevision = -1;
            shownDone = ulong.MaxValue;
            canvas.gameObject.SetActive(false);
        }

        internal void ApplyPreferences(ControlBindings bindings, int uiPercent)
        {
            controls = bindings;
            shownRevision = -1;
            ObservatoryUi.SetScale(canvas.GetComponent<CanvasScaler>(), uiPercent);
        }

        /// <summary>매 프레임 호출한다. 튜토리얼 연결이 아니거나 전장을 가리는 화면이면 숨긴다.</summary>
        /// <param name="visible">결과·연출 화면이 아닌 전장 상태</param>
        /// <param name="blocked">메뉴·현황판·채팅처럼 전장 입력이 막힌 상태. 건너뛰기만 잠근다.</param>
        internal void Tick(bool visible, bool blocked)
        {
            TutorialStatus status = connection != null && connection.IsTutorial && connection.State == ConnectionState.Connected
                ? connection.Tutorial : default;
            bool show = visible && status.IsActive && !status.Completed;
            if (canvas.gameObject.activeSelf != show) canvas.gameObject.SetActive(show);
            if (!show) return;
            skip.interactable = !blocked;
            if (status.Stage != shownStage || status.DoneMask != shownDone || controls.Revision != shownRevision)
            {
                if (status.Stage != shownStage && shownStage >= 0) hud?.PlayUiCue?.Invoke("facility_upgrade_completed");
                shownStage = status.Stage;
                shownDone = status.DoneMask;
                shownRevision = controls.Revision;
                Refresh(status);
            }
            PlaceHighlight(status);
        }

        private void Refresh(TutorialStatus status)
        {
            heading.text = $"튜토리얼 {status.Stage + 1}/{TutorialStages.Count} · {Title(status.Stage)}";
            intro.text = Intro(status.Stage);
            float innerWidth = Width - Padding * 2;
            float introHeight = Mathf.Ceil(intro.GetPreferredValues(intro.text, innerWidth, 0).y);
            ((RectTransform)intro.transform).sizeDelta = new Vector2(innerWidth, introHeight);
            float y = HeaderHeight + 8 + introHeight + 6;
            ReadOnlyCollection<TutorialObjective> objectives = TutorialStages.Objectives(status.Stage);
            for (int index = 0; index < lines.Length; index++)
            {
                bool used = index < objectives.Count;
                lines[index].gameObject.SetActive(used);
                if (!used) continue;
                bool done = status.IsDone(objectives[index]);
                lines[index].text = (done ? "● " : "○ ") + Describe(objectives[index]);
                lines[index].color = done ? ObservatoryUi.Accent : ObservatoryUi.TextColor;
                ((RectTransform)lines[index].transform).anchoredPosition = new Vector2(Padding, -y);
                y += LineHeight;
            }
            // 공성 단계는 승리 판정이 걸려 있어 건너뛸 수 없다.
            bool canSkip = status.Stage < TutorialStages.Siege;
            skip.gameObject.SetActive(canSkip);
            if (canSkip)
            {
                y += 6;
                ((RectTransform)skip.transform).anchoredPosition = new Vector2(Padding, -y);
                y += SkipHeight;
            }
            card.sizeDelta = new Vector2(Width, y + Padding);
            ShowSynergy(status.Stage == TutorialStages.Combat);
        }

        /// <summary>도감의 시너지 탭만 목표 카드 옆에 띄운다. 다른 도감 탭은 튜토리얼에서 열지 않는다.</summary>
        private void ShowSynergy(bool show)
        {
            GameRules rules = hud?.CodexRules;
            string[] names = hud?.CodexNames;
            if (show && rules != null && names != null && (synergy == null || synergyRules != rules))
            {
                if (synergy != null) Object.Destroy(synergy.gameObject);
                synergyRules = rules;
                synergy = ObservatoryUi.Panel(canvas, "Tutorial synergy", Left + Width + 12, Top, SynergyWidth, SynergyHeight,
                    ObservatoryUi.Surface, blocksInput: true);
                ui.Label(synergy, "Synergy heading", "원소 도감 · 시너지", 17, Padding, 6, SynergyWidth - Padding * 2, HeaderHeight,
                    ObservatoryUi.Gold);
                RectTransform body = ObservatoryUi.Rect(synergy, "Synergy body", Padding, HeaderHeight + 10,
                    SynergyWidth - Padding * 2, SynergyHeight - HeaderHeight - 20);
                ElementCodex.BuildSynergies(ui, body, rules, names, SynergyWidth - Padding * 2,
                    SynergyHeight - HeaderHeight - 20, ElementCodex.Default, compact: true);
            }
            if (synergy != null && synergy.gameObject.activeSelf != show) synergy.gameObject.SetActive(show);
        }

        /// <summary>현재 단계에서 아직 하지 않은 첫 목표의 HUD를 강조한다. 해당 HUD가 없으면 숨긴다.</summary>
        private void PlaceHighlight(TutorialStatus status)
        {
            RectTransform target = null;
            foreach (TutorialObjective objective in TutorialStages.Objectives(status.Stage))
                if (!status.IsDone(objective)) { target = hud == null ? null : hud.TutorialTarget(objective); break; }
            if (target == null || !target.gameObject.activeInHierarchy)
            {
                if (highlight.gameObject.activeSelf) highlight.gameObject.SetActive(false);
                return;
            }
            Canvas source = target.GetComponentInParent<Canvas>();
            UnityEngine.Camera view = source == null || source.rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay
                ? null : source.rootCanvas.worldCamera;
            Canvas own = canvas.GetComponent<Canvas>();
            UnityEngine.Camera ownView = own.renderMode == RenderMode.ScreenSpaceOverlay ? null : own.worldCamera;
            target.GetWorldCorners(corners);
            Vector2 min = Vector2.positiveInfinity, max = Vector2.negativeInfinity;
            for (int index = 0; index < corners.Length; index++)
            {
                Vector2 screen = RectTransformUtility.WorldToScreenPoint(view, corners[index]);
                RectTransformUtility.ScreenPointToLocalPointInRectangle(canvas, screen, ownView, out Vector2 local);
                min = Vector2.Min(min, local);
                max = Vector2.Max(max, local);
            }
            if (!highlight.gameObject.activeSelf) highlight.gameObject.SetActive(true);
            Vector2 size = max - min + Vector2.one * (HighlightPadding * 2);
            highlight.anchorMin = highlight.anchorMax = highlight.pivot = Vector2.one * 0.5f;
            highlight.anchoredPosition = (min + max) * 0.5f;
            highlight.sizeDelta = size;
            PlaceEdge(edges[0], new Vector2(0, 1), new Vector2(size.x, HighlightThickness));
            PlaceEdge(edges[1], new Vector2(0, 0), new Vector2(size.x, HighlightThickness));
            PlaceEdge(edges[2], new Vector2(0, 0), new Vector2(HighlightThickness, size.y));
            PlaceEdge(edges[3], new Vector2(1, 0), new Vector2(HighlightThickness, size.y));
            float alpha = ui.ReduceMotion ? 1 : 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * Mathf.PI / PulsePeriod));
            foreach (Image edge in edges) edge.color = new Color(ObservatoryUi.Accent.r, ObservatoryUi.Accent.g, ObservatoryUi.Accent.b, alpha);
        }

        private static void PlaceEdge(Image edge, Vector2 anchor, Vector2 size)
        {
            var rect = edge.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = size;
        }

        private void Skip()
        {
            if (connection != null && connection.SkipTutorialStage()) hud?.PlayUiCue?.Invoke("menu_button_click");
        }

        private string Key(int slot) => controls.Label(slot);

        internal static string Title(int stage) => stage switch
        {
            TutorialStages.Movement => "이동",
            TutorialStages.Camera => "카메라",
            TutorialStages.Squads => "분대 선택",
            TutorialStages.Reinforce => "병력 보내기",
            TutorialStages.Cores => "원소핵",
            TutorialStages.Combat => "전투와 전향",
            TutorialStages.Construction => "건설과 철거",
            TutorialStages.Growth => "강화와 양성",
            TutorialStages.Retreat => "귀환과 철수",
            TutorialStages.Siege => "공성 승리",
            _ => "완료"
        };

        private string Intro(int stage) => stage switch
        {
            TutorialStages.Movement => "선택한 분대를 움직여 봅시다. 분대는 도착하면 다음 경유점으로 이어 갑니다.",
            TutorialStages.Camera => "전장을 둘러봅시다. 미니맵 클릭은 화면만 옮기고 분대는 그대로 둡니다.",
            TutorialStages.Squads => $"야전 분대는 {Key(ControlBindings.Squad1)}~{Key(ControlBindings.Squad3)}, 본진 앞 4분대는 {Key(ControlBindings.Squad4)}입니다. 분대 중심의 큰 원소가 대장입니다. 키를 짧게 눌렀다 떼면 선택합니다.",
            TutorialStages.Reinforce => "분대끼리 병력을 나누고 본진 4분대를 불러옵시다.",
            TutorialStages.Cores => "원소핵은 건설·강화·양성에 쓰는 자원입니다. 분대 앞에 원소핵이 놓였습니다.",
            TutorialStages.Combat => $"내 원소가 이기는 중립이 나타났습니다. 처치하면 일정 확률로 내 편으로 전향합니다. 분대 중심의 대장을 쓰러뜨리면 남은 원소가 전향 가능(깜빡이는 회색 고리) 상태가 되어 먼저 닿는 쪽으로 넘어가고, {DormantSeconds}초 안에 아무도 닿지 않으면 중립이 됩니다. 오른쪽은 원소 도감의 시너지 문서입니다.",
            TutorialStages.Construction => "본진 주변에 시설을 짓습니다. 이번 단계에 필요한 원소핵은 튜토리얼이 채워 줍니다.",
            TutorialStages.Growth => "원시핵을 업그레이드하면 시설 강화와 더 많은 인구가 열립니다.\nShift+원소 클릭은 같은 종류의 완공된 양성소(자연 원소=응집로, 에너지 원소=점화로)마다 1기씩 동시에 주문합니다. 비용도 양성소 수만큼 듭니다. 양성소가 1개면 그냥 클릭한 것과 같습니다.",
            TutorialStages.Retreat => "위기에는 분대를 본진으로 귀환시키거나 기지 전체를 먼 곳으로 철수할 수 있습니다.",
            TutorialStages.Siege => $"야전 분대를 모두 보내 상대 원시핵을 파괴하면 승리합니다.\n처음 때리면 {SiegeWarningSeconds}초 동안 원시핵이 보호되어 체력이 줄지 않습니다. 고장이 아닙니다. 분대를 그대로 두면 {SiegeWarningSeconds}초 뒤부터 저절로 피해가 들어갑니다.",
            _ => ""
        };

        /// <summary>전향 가능 상태가 중립으로 바뀌기까지의 초. 규칙을 아직 받지 못했으면 기본 데이터 값을 쓴다.</summary>
        private string DormantSeconds => hud?.CodexRules is GameRules rules
            ? (rules.DormantTicks / (double)rules.TickRate).ToString("0.#") : "30";

        internal string Describe(TutorialObjective objective)
        {
            string move = Key(0) + Key(2) + Key(1) + Key(3);
            return objective switch
            {
                TutorialObjective.MoveKeys => $"{move} 또는 방향키로 이동",
                TutorialObjective.MoveClick => "전장 바닥 우클릭으로 지점 이동",
                TutorialObjective.Waypoint => "Shift+우클릭으로 경유점 추가",
                TutorialObjective.Zoom => "마우스 휠로 확대·축소",
                TutorialObjective.MinimapCamera => "미니맵 좌클릭으로 화면 옮기기",
                TutorialObjective.BaseFocus => $"{Key(ControlBindings.BaseFocus)} 키로 본진 보기",
                TutorialObjective.SelectFieldSquad => $"{Key(ControlBindings.Squad2)} 또는 {Key(ControlBindings.Squad3)} 키로 다른 야전 분대 선택",
                TutorialObjective.SelectGarrison => $"{Key(ControlBindings.Squad4)} 키로 4분대(본진) 선택",
                TutorialObjective.SelectAllField => $"{Key(ControlBindings.AllField)} 키로 야전 분대 전체 선택",
                TutorialObjective.QuickTransfer => $"{Key(ControlBindings.Squad1)}을 누른 채 {Key(ControlBindings.Squad2)}: 병력 {QuickTransferCount}기 보내기",
                TutorialObjective.Rally => $"{Key(ControlBindings.Rally)} 키로 4분대를 1분대에 집결",
                TutorialObjective.Dashboard => $"{Key(ControlBindings.Dashboard)} 키를 눌러 현황판 보기",
                TutorialObjective.PickupCores => "분대를 원소핵 위로 옮겨 습득",
                TutorialObjective.DefeatNeutral => "중립에게 다가가 자동 공격으로 처치",
                TutorialObjective.Convert => "처치한 중립을 내 분대로 전향",
                TutorialObjective.BuildCollector => $"{Key(ControlBindings.Construction)} 건설 창에서 포집기 짓기",
                TutorialObjective.BuildForge => "응집로 하나 더 짓기",
                TutorialObjective.Demolish => "지은 시설을 클릭해 철거",
                TutorialObjective.UpgradeBase => $"원시핵 클릭 → 업그레이드 버튼 ({Key(ControlBindings.BaseFocus)}: 본진 보기)",
                TutorialObjective.UpgradeFacility => "완공 시설을 클릭해 시설 강화",
                TutorialObjective.Train => $"{Key(ControlBindings.Training)} 양성 창에서 원소 양성",
                TutorialObjective.TrainEachForge => "Shift+원소 클릭: 응집로마다 1기씩 동시 주문",
                TutorialObjective.Recall => $"{Key(ControlBindings.Squad1)}로 분대를 고른 뒤 {Key(ControlBindings.Recall)} 키로 귀환(피격 시 취소)",
                TutorialObjective.Evacuate => $"{Key(ControlBindings.Evacuation)} 키로 기지 철수",
                TutorialObjective.Menu => $"{Key(ControlBindings.Menu)} 키로 메뉴 열기",
                TutorialObjective.SiegeWarning => $"상대 원시핵 때리기 ({SiegeWarningSeconds}초 보호 시작)",
                TutorialObjective.DestroyBase => $"{SiegeWarningSeconds}초 뒤에도 계속 공격해 파괴",
                _ => objective.ToString()
            };
        }

        private GameRules WorldRules => connection?.WorldRules;
        private int QuickTransferCount => WorldRules?.QuickTransferCount ?? 0;
        private int SiegeWarningSeconds => WorldRules == null ? 0 : Mathf.RoundToInt(WorldRules.SiegeWarningTicks / (float)WorldRules.TickRate);
    }
}

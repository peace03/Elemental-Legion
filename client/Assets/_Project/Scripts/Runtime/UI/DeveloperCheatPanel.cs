using System;
using System.Collections.Generic;
using ElementalLegion.Shared.Net;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ElementalLegion.Client.UI
{
    /// <summary>
    /// 메인씬 싱글플레이 전용 F1 개발자 치트 패널이다. 화면 왼쪽 위에 세로 버튼 목록으로 열리며,
    /// 치트를 늘릴 때는 <see cref="AddAction"/>만 호출하면 된다. 멀티플레이 연결에서는 열리지도 실행되지도 않는다.
    /// </summary>
    internal sealed class DeveloperCheatPanel
    {
        private const float Width = 272;
        private const float Margin = 16;
        private const float HeaderHeight = 38;
        private const float ButtonHeight = 40;
        private const float ButtonGap = 8;
        private const float StatusHeight = 26;
        /// <summary>HUD(기본)·채팅(32)보다 위, 일시정지(50)·결과(70)보다 아래에 둔다.</summary>
        private const int SortingOrder = 40;

        private readonly ObservatoryUi ui;
        private readonly RectTransform canvas, frame;
        private readonly TMP_Text status;
        private readonly List<Button> buttons = new List<Button>();
        private ClientConnection connection;

        internal DeveloperCheatPanel(Transform parent, ObservatoryUi ui)
        {
            this.ui = ui;
            canvas = ObservatoryUi.Canvas(parent, "Developer cheat panel", SortingOrder);
            frame = ObservatoryUi.Panel(canvas, "Cheat panel", Margin, Margin, Width, HeaderHeight + StatusHeight + 16, ObservatoryUi.Surface, blocksInput: true);
            ui.Label(frame, "Cheat heading", "개발자 치트 [F1]", 17, 14, 4, Width - 28, HeaderHeight - 4, ObservatoryUi.Gold);
            status = ui.Label(frame, "Cheat status", "", 13, 14, 0, Width - 28, StatusHeight, ObservatoryUi.Muted);
            canvas.gameObject.SetActive(false);
            AddAction("원소핵 +100", cheat => cheat.TryApplySingleplayerCheatAddCores(100)
                ? "원소핵 +100 지급" : "원소핵을 지급하지 못했습니다.");
            AddAction("14종 원소 1분대 소환", cheat => cheat.TryApplySingleplayerCheatSpawnAllElementsSquad1(out int spawned)
                ? spawned > 0 ? $"14종 원소 1분대 소환 (+{spawned})" : "인구 또는 1분대 한도에 도달했습니다."
                : "소환하지 못했습니다.");
        }

        internal bool IsOpen => canvas.gameObject.activeSelf;
        internal IReadOnlyList<Button> Buttons => buttons;
        internal string Status => status.text;

        /// <summary>싱글플레이 세션이 연결 중일 때만 열 수 있다. 튜토리얼에서는 열지 않는다.</summary>
        internal bool CanOpen => connection != null && connection.IsSingleplayer && !connection.IsTutorial &&
            connection.State == ConnectionState.Connected;

        internal void Bind(ClientConnection transport)
        {
            connection = transport;
            Close();
        }

        internal void Scale(int percent) => ObservatoryUi.SetScale(canvas.GetComponent<CanvasScaler>(), percent);

        /// <summary>치트 버튼을 목록 맨 아래에 추가한다. 콜백은 싱글플레이 연결을 받아 상태 줄에 표시할 문구를 돌려준다.</summary>
        internal void AddAction(string label, Func<ClientConnection, string> run)
        {
            float y = HeaderHeight + buttons.Count * (ButtonHeight + ButtonGap);
            Button button = ui.Button(frame, label, 12, y, Width - 24, ButtonHeight, () => Run(run));
            buttons.Add(button);
            float height = HeaderHeight + buttons.Count * (ButtonHeight + ButtonGap) + StatusHeight + 6;
            frame.sizeDelta = new Vector2(Width, height);
            ((RectTransform)status.transform).anchoredPosition = new Vector2(14, -(height - StatusHeight - 4));
        }

        /// <summary>F1 입력으로 열기/닫기를 전환한다. 허용되지 않은 상태에서는 아무것도 바꾸지 않는다.</summary>
        internal bool Toggle(bool inputAllowed)
        {
            if (!inputAllowed || !CanOpen) return false;
            if (IsOpen) Close();
            else
            {
                status.text = "";
                canvas.gameObject.SetActive(true);
            }
            return true;
        }

        internal void Close() => canvas.gameObject.SetActive(false);

        /// <summary>매 프레임 호출한다. 세션·입력 상태가 맞지 않으면 닫고, 허용될 때만 F1을 처리한다.</summary>
        /// <param name="open">일시정지·대시보드·결과·승계 등 입력 차단 요인이 없는 상태</param>
        /// <param name="typing">채팅 입력 중이면 F1 토글만 무시한다.</param>
        internal void Tick(bool open, bool typing)
        {
            if (!open || !CanOpen) { Close(); return; }
            if (!typing && Application.isFocused && Keyboard.current != null && Keyboard.current.f1Key.wasPressedThisFrame)
                Toggle(true);
        }

        private void Run(Func<ClientConnection, string> run)
        {
            // 클릭 시점에도 싱글플레이 연결을 다시 확인한다.
            if (!CanOpen) { Close(); return; }
            status.text = run(connection);
        }
    }
}

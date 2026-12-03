using System;
using System.Collections.Generic;
using System.Text;
using ElementalLegion.Shared.Net;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ElementalLegion.Client.UI
{
    internal sealed class LobbyChat
    {
        private const float HistoryWidth = 626;
        private const float HistoryViewportHeight = 111;
        private readonly TMP_Text history, status;
        private readonly TMP_InputField input;
        private readonly Button sendButton;
        private readonly ScrollRect scroll;
        private Func<string, bool> send;
        private readonly GameObject root;
        private bool available, hidden;

        internal LobbyChat(ObservatoryUi ui, Transform parent)
        {
            RectTransform panel = ObservatoryUi.Panel(parent, "Lobby chat", 24, 331, 672, 211, MenuUiArt.Surface);
            root = panel.gameObject;
            panel.GetComponent<LegionUiFrame>().Style(8, 1, MenuUiArt.Rule);
            ui.Label(panel, "Chat heading", "채팅", 18, 13, 4, 178, 30, MenuUiArt.Gold);
            status = ui.Label(panel, "Lobby chat status", "", 13, 204, 4, 455, 30, MenuUiArt.Muted);
            status.alignment = TextAlignmentOptions.MidlineRight;

            GameObject scrollRoot = RuntimeUiControls.CreateScrollView();
            scrollRoot.name = "Lobby chat scroll";
            scrollRoot.transform.SetParent(panel, false);
            ObservatoryUi.Place((RectTransform)scrollRoot.transform, Vector2.up, new Vector2(12, -39), new Vector2(648, HistoryViewportHeight));
            scrollRoot.GetComponent<Image>().color = new Color32(6, 12, 18, 235);
            scroll = scrollRoot.GetComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.horizontalScrollbar.gameObject.SetActive(false);
            scroll.horizontalScrollbar = null;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 32;
            ObservatoryUi.StyleScroll(scroll);
            history = ui.Label(scroll.content, "Lobby chat history", "", 17, 8, 3, HistoryWidth, 22);
            history.alignment = TextAlignmentOptions.TopLeft;
            history.textWrappingMode = TextWrappingModes.Normal;
            history.lineSpacing = 7;
            history.richText = history.parseCtrlCharacters = false;

            input = ui.Input(panel, "", 12, 158, 540);
            input.name = "Lobby chat input";
            input.lineType = TMP_InputField.LineType.SingleLine;
            input.restoreOriginalTextOnEscape = false;
            input.richText = false;
            input.textComponent.richText = input.textComponent.parseCtrlCharacters = false;
            ((TMP_Text)input.placeholder).text = "메시지를 입력하세요";
            input.interactable = false;
            input.onSubmit.AddListener(_ => Submit());
            sendButton = ui.Button(panel, "보내기", 562, 158, 98, 42, Submit);
            sendButton.name = "Lobby chat send";
            sendButton.interactable = false;
            input.onValueChanged.AddListener(_ => RefreshSendButton());
            SetHistory(Array.Empty<LobbyChatMessage>());
        }

        internal void Bind(int maxLength, Func<string, bool> sendMessage)
        {
            send = sendMessage;
            input.characterLimit = maxLength;
            SetAvailable(true);
        }

        internal void SetAvailable(bool enabled)
        {
            enabled &= send != null && !hidden;
            if (available == enabled) return;
            available = enabled;
            input.interactable = enabled;
            if (!enabled) input.DeactivateInputField();
            status.text = enabled ? "" : "채팅 연결을 기다리는 중…";
            RefreshSendButton();
        }

        /// <summary>싱글플레이처럼 대화 상대가 없는 방에서 채팅 영역 전체를 숨긴다.</summary>
        internal void Hide()
        {
            hidden = true;
            SetAvailable(false);
            root.SetActive(false);
        }

        internal bool ConsumeCancel(bool escapePressed)
        {
            EventSystem events = EventSystem.current;
            if (events == null || events.currentSelectedGameObject != input.gameObject) return false;
            if (escapePressed)
            {
                input.DeactivateInputField();
                events.SetSelectedGameObject(null);
            }
            return true;
        }

        internal void SetHistory(IReadOnlyList<LobbyChatMessage> messages)
        {
            float position = scroll.verticalNormalizedPosition;
            bool atEnd = scroll.content.rect.height <= scroll.viewport.rect.height || position <= .02f;
            var text = new StringBuilder();
            foreach (LobbyChatMessage message in messages)
            {
                if (text.Length > 0) text.Append('\n');
                text.Append(message.Nickname).Append("  ·  ").Append(message.Text);
            }
            history.text = text.Length == 0 ? "아직 대화가 없습니다." : text.ToString();
            history.color = text.Length == 0 ? MenuUiArt.Muted : MenuUiArt.Text;
            float height = Mathf.Ceil(history.GetPreferredValues(history.text, HistoryWidth, 0).y) + 3;
            history.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
            scroll.content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height + 6);
            bool overflows = height + 6 > HistoryViewportHeight;
            scroll.verticalScrollbar.gameObject.SetActive(overflows);
            if (overflows) scroll.verticalNormalizedPosition = atEnd ? 0 : position;
            else scroll.content.anchoredPosition = Vector2.zero;
        }

        private void RefreshSendButton() => sendButton.interactable = available && !string.IsNullOrWhiteSpace(input.text);

        private void Submit()
        {
            if (!available || !input.IsInteractable()) return;
            string text = input.text.Trim();
            if (text.Length == 0) return;
            if (!M5Protocol.IsSafeText(text, input.characterLimit))
            {
                status.text = "메시지 길이와 입력 문자를 확인하세요.";
                return;
            }
            if (!send(text))
            {
                status.text = "잠시 후 다시 보내 주세요.";
                return;
            }
            input.SetTextWithoutNotify("");
            input.ActivateInputField();
            status.text = "";
            RefreshSendButton();
        }
    }
}

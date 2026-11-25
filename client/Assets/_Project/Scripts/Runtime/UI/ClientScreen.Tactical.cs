using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ElementalLegion.Client.UI
{
    internal sealed partial class ClientScreen
    {
        // 1920×1080 시안 좌표를 1280×720 기준 Canvas에 맞춘다.
        private const float TacticalDashboardMaxScale = 2f / 3f;
        private const float TacticalDashboardCenterY = -10f * TacticalDashboardMaxScale;
        private static readonly Color TacticalGold = new Color32(242, 214, 159, 255);
        private static readonly Color TacticalText = new Color32(245, 239, 222, 255);
        private static readonly Color TacticalMuted = new Color32(188, 180, 164, 255);
        private static readonly Color TacticalTeal = new Color32(159, 221, 212, 255);
        private static readonly Color TacticalSalmon = new Color32(229, 144, 126, 255);
        private static readonly Color TacticalRule = new Color32(98, 87, 70, 255);

        private bool tacticalDashboard;
        private int tacticalMainElement = -1;

        private RectTransform TacticalWindow(string objectName, float height = 672)
        {
            var size = new Vector2(1200, height);
            RectTransform panel = ObservatoryUi.Rect(canvas, objectName, 0, 0, size.x, size.y);
            ObservatoryUi.Place(panel, Vector2.one * .5f, new Vector2(0, TacticalDashboardCenterY), size);
            panel.localScale = Vector3.one * TacticalDashboardMaxScale;

            var frame = panel.gameObject.AddComponent<TacticalHudFrame>();
            frame.ConfigureWindow(new Color32(24, 23, 22, 252), TacticalGold);
            frame.UseShape(TacticalFrameKind.DashboardWindow);
            frame.raycastTarget = false;
            return panel;
        }

        private UnityEngine.UI.Button TacticalButton(RectTransform parent, string caption, float x, float y,
            float width, float height, Action action)
        {
            UnityEngine.UI.Button button = ui.Button(parent, caption, x, y, width, height, action);
            button.GetComponentInChildren<TMP_Text>().fontSize = 19;
            StyleTacticalButton(button, false);
            return button;
        }

        private static void StyleTacticalButton(UnityEngine.UI.Button button, bool selected)
        {
            var frame = (LegionUiFrame)button.targetGraphic;
            frame.color = selected ? new Color32(64, 56, 43, 255) : new Color32(36, 38, 38, 255);
            frame.Style(6f, selected ? 1.4f : 1f, selected ? TacticalGold : new Color32(122, 112, 94, 255));
            button.GetComponentInChildren<TMP_Text>().color = selected ? TacticalGold : TacticalText;

            ColorBlock colors = button.colors;
            colors.highlightedColor = new Color(1f, .94f, .78f);
            colors.selectedColor = colors.highlightedColor;
            colors.pressedColor = new Color(.83f, .74f, .57f);
            button.colors = colors;
        }
    }
}

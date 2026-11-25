using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ElementalLegion.Client.UI
{
    /// <summary>모서리 손잡이를 끌어 MapTest 미니맵의 정사각형 지도 영역을 조절한다.</summary>
    internal sealed class MapTestMinimapResize : UnityEngine.UI.Selectable, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private const float MinimumControlWidth = 148;
        private RectTransform panel, parent;
        private Action resized;
        private float minimumSize, maximumSize, availableMaximum, startSize, headerHeight;
        private Vector2 dragOrigin;
        private int? dragPointer;

        internal static MapTestMinimapResize Create(RectTransform panel, float minimumSize, float maximumSize, Action resized,
            float headerHeight = 0)
        {
            RectTransform handle = ObservatoryUi.Panel(panel, "미니맵 크기 조절", 0, 0, 22, 22,
                new Color32(16, 27, 31, 240), true);
            var frame = handle.GetComponent<LegionUiFrame>();
            frame.Style(4, 1, new Color32(105, 166, 166, 210));
            ObservatoryUi.Place(handle, headerHeight > 0 ? Vector2.up : Vector2.one,
                new Vector2(headerHeight > 0 ? 6 : -6, -6), new Vector2(22, 22));
            var control = handle.gameObject.AddComponent<MapTestMinimapResize>();
            control.panel = panel;
            control.parent = (RectTransform)panel.parent;
            control.resized = resized;
            control.headerHeight = headerHeight;
            control.minimumSize = Mathf.Max(MinimumControlWidth, minimumSize);
            control.maximumSize = Mathf.Max(control.minimumSize, maximumSize);
            control.ClampTo(control.maximumSize);
            control.targetGraphic = frame;
            control.navigation = new UnityEngine.UI.Navigation { mode = UnityEngine.UI.Navigation.Mode.None };
            var colors = control.colors;
            colors.highlightedColor = new Color32(132, 221, 220, 255);
            control.colors = colors;
            if (headerHeight > 0)
            {
                // 본진 단축키와 겹치지 않도록 지도 왼쪽 위 모서리에서 크기를 조절한다.
                frame.color = Color.clear;
                frame.Style(0, 0, Color.clear);
                return control;
            }

            RectTransform shaft = ObservatoryUi.Panel(handle, "Arrow shaft", 0, 0, 2, 12, ObservatoryUi.TextColor);
            ObservatoryUi.Place(shaft, new Vector2(.5f, .5f), Vector2.zero, new Vector2(2, 12));
            shaft.localRotation = Quaternion.Euler(0, 0, -45);
            ObservatoryUi.Panel(handle, "Arrow tip top", 9, 6, 7, 2, ObservatoryUi.TextColor);
            ObservatoryUi.Panel(handle, "Arrow tip right", 14, 6, 2, 7, ObservatoryUi.TextColor);
            return control;
        }

        internal void ClampTo(float availableSize)
        {
            availableMaximum = Mathf.Clamp(availableSize, 0, maximumSize);
            ApplySize(panel.sizeDelta.x);
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (!IsInteractable() || eventData.button != PointerEventData.InputButton.Left || dragPointer.HasValue ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    parent, eventData.pressPosition, eventData.pressEventCamera, out dragOrigin))
                return;

            dragPointer = eventData.pointerId;
            startSize = panel.sizeDelta.x;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (eventData.pointerId != dragPointer || !IsInteractable() ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    parent, eventData.position, eventData.pressEventCamera, out Vector2 position))
                return;

            Vector2 delta = position - dragOrigin;
            float change = Mathf.Abs(delta.x) > Mathf.Abs(delta.y) ? (headerHeight > 0 ? -delta.x : delta.x) : delta.y;
            if (ApplySize(startSize + change)) resized();
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (eventData.pointerId == dragPointer) dragPointer = null;
        }

        protected override void OnDisable()
        {
            dragPointer = null;
            base.OnDisable();
        }

        private bool ApplySize(float requestedSize)
        {
            float size = Mathf.Clamp(requestedSize, Mathf.Min(minimumSize, availableMaximum), availableMaximum);
            Vector2 dimensions = new Vector2(size, size + headerHeight);
            if (panel.sizeDelta == dimensions) return false;
            panel.sizeDelta = dimensions;
            return true;
        }
    }
}

using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ElementalLegion.Client.UI
{
    /// <summary>버튼이 수락한 입력을 화면 픽셀 좌표와 함께 전달한다.</summary>
    internal sealed class SolarFlarePreviewButton : Button
    {
        internal Action<Vector2> Pressed { get; set; }
        internal Action<bool> Hovered { get; set; }
        internal Action Focused { get; set; }
        internal Vector2 ScreenCenter
        {
            get
            {
                var rect = (RectTransform)transform;
                return RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
            }
        }

        public override void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left && IsActive() && IsInteractable())
                Pressed?.Invoke(eventData.position);
        }

        public override void OnSubmit(BaseEventData eventData)
        {
            if (IsActive() && IsInteractable()) Pressed?.Invoke(ScreenCenter);
        }

        public override void OnPointerEnter(PointerEventData eventData)
        {
            base.OnPointerEnter(eventData);
            if (IsActive() && IsInteractable()) Hovered?.Invoke(true);
        }

        public override void OnPointerExit(PointerEventData eventData)
        {
            base.OnPointerExit(eventData);
            Hovered?.Invoke(false);
        }

        public override void OnSelect(BaseEventData eventData)
        {
            base.OnSelect(eventData);
            if (IsActive() && IsInteractable()) Focused?.Invoke();
        }
    }
}

using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ElementalLegion.Client.UI
{
    /// <summary>포인터가 가리키는 피해 배율의 공격 행과 방어 열을 함께 밝힌다.</summary>
    internal sealed class MenuMatrixHover : MonoBehaviour, IPointerMoveHandler, IPointerExitHandler
    {
        private RectTransform grid, row, column;
        private float labelWidth, headerHeight, cellWidth, rowHeight;
        private int count;

        internal void Build(RectTransform table, int elements, float label, float header, float cell, float height)
        {
            grid = table;
            count = elements;
            labelWidth = label;
            headerHeight = header;
            cellWidth = cell;
            rowHeight = height;
            float width = label + elements * cell;
            float gridHeight = header + elements * height;
            var hit = ObservatoryUi.Rect(table, "Grid pointer surface", 0, 0, width, gridHeight);
            hit.gameObject.AddComponent<Image>().color = Color.clear;
            Color tint = MenuUiArt.Teal;
            tint.a = .13f;
            row = ObservatoryUi.Rect(table, "Attacker highlight", 0, 0, width, height);
            column = ObservatoryUi.Rect(table, "Defender highlight", 0, 0, cell, gridHeight);
            foreach (var band in new[] { row, column })
            {
                var fill = band.gameObject.AddComponent<Image>();
                fill.color = tint;
                fill.raycastTarget = false;
                band.gameObject.SetActive(false);
            }
        }

        public void OnPointerMove(PointerEventData data)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(grid, data.position, data.enterEventCamera,
                    out Vector2 point)) return;
            int attacker = Mathf.FloorToInt((-point.y - headerHeight) / rowHeight);
            int defender = Mathf.FloorToInt((point.x - labelWidth) / cellWidth);
            row.gameObject.SetActive(attacker >= 0 && attacker < count);
            column.gameObject.SetActive(defender >= 0 && defender < count);
            row.anchoredPosition = new Vector2(0, -headerHeight - attacker * rowHeight);
            column.anchoredPosition = new Vector2(labelWidth + defender * cellWidth, 0);
        }

        public void OnPointerExit(PointerEventData data) => Clear();
        private void OnDisable() => Clear();

        private void Clear()
        {
            if (row != null) row.gameObject.SetActive(false);
            if (column != null) column.gameObject.SetActive(false);
        }
    }
}

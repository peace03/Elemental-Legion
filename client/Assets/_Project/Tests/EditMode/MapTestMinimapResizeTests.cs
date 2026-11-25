using ElementalLegion.Client.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ElementalLegion.Client.Tests
{
    public sealed class MapTestMinimapResizeTests
    {
        [TestCase(0)]
        [TestCase(23)]
        public void HandleKeepsTheMapSquareAndTheBottomLeftAnchor(int header)
        {
            var root = new GameObject("HUD", typeof(RectTransform));
            try
            {
                RectTransform panel = ObservatoryUi.Rect(root.transform, "Map", 0, 0, 218, 218);
                Vector2 origin = new Vector2(16, 16);
                ObservatoryUi.Place(panel, Vector2.zero, origin, new Vector2(218, 218 + header));
                int notifications = 0;
                var control = MapTestMinimapResize.Create(panel, 166, 336, () => notifications++, header);
                control.ClampTo(300);
                var pointer = new PointerEventData(null)
                {
                    button = PointerEventData.InputButton.Left,
                    pointerId = 1,
                    pressPosition = new Vector2(230, 230),
                    position = new Vector2(header == 0 ? 280 : 180, 260)
                };

                control.OnBeginDrag(pointer);
                control.OnDrag(pointer);
                control.OnEndDrag(pointer);

                Assert.That(panel.sizeDelta, Is.EqualTo(new Vector2(268, 268 + header)));
                Assert.That(panel.anchoredPosition, Is.EqualTo(origin));
                Assert.That(panel.pivot, Is.EqualTo(Vector2.zero));
                Assert.That(notifications, Is.EqualTo(1));

                control.ClampTo(240);
                Assert.That(panel.sizeDelta, Is.EqualTo(new Vector2(240, 240 + header)));
                Assert.That(notifications, Is.EqualTo(1));
                Assert.That(control.navigation.mode, Is.EqualTo(UnityEngine.UI.Navigation.Mode.None));
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }
    }
}

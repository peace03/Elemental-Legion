using System;
using System.Reflection;
using ElementalLegion.Client.UI;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Point = System.Numerics.Vector2;

namespace ElementalLegion.Client.Tests
{
    public sealed class MapTestMinimapMarkerTests
    {
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        private ObservatoryMap map;
        private GameRules rules;

        [SetUp]
        public void CreateMap()
        {
            var data = AssetDatabase.LoadAssetAtPath<TextAsset>("Packages/com.elementallegion.shared/Data/gamedata.json");
            rules = new GameRules(new GameDataDocument(data.text));
            var root = new GameObject("MapTest markers", typeof(RectTransform), typeof(RawImage));
            var markers = new GameObject("Markers", typeof(RectTransform), typeof(ObservatoryMap));
            markers.transform.SetParent(root.transform, false);
            map = markers.GetComponent<ObservatoryMap>();
            map.rectTransform.sizeDelta = new Vector2(200, 200);
            map.Initialize(root.GetComponent<RawImage>(), rules);
        }

        [TearDown]
        public void DestroyMap() => UnityEngine.Object.DestroyImmediate(map.transform.parent.gameObject);

        [Test]
        public void BaseAndCoincidentSquadsStayDistinctWhileEmptySquadsHaveNoBadge()
        {
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/_Project/Settings/UI/LegionUiSDF.asset");
            var sprite = Resources.Load<Sprite>("MapTestHud/Tactical/Base");
            Assert.That(sprite, Is.Not.Null);
            map.ConfigureTacticalMarkers(sprite, null);
            map.ConfigureMarkers(new ObservatoryUi(font), 13, .2f, 2.4f);
            var frame = (GameplayFrame)Activator.CreateInstance(typeof(GameplayFrame), Hidden, null, new object[] { rules }, null);
            Point center = new Point(rules.MapSize * .5f);
            typeof(GameplayFrame).GetProperty(nameof(GameplayFrame.BasePosition)).SetValue(frame, center);
            var squads = (SquadView[])typeof(GameplayFrame).GetField("SquadBuffer", Hidden).GetValue(frame);
            squads[0] = Squad(1, center, 4);
            squads[1] = Squad(2, center, 0);
            squads[2] = Squad(3, center, 3);
            squads[3] = Squad(4, center, 2);
            map.ObserveGameplay(frame);

            var digits = map.GetComponentsInChildren<TMP_Text>();
            CollectionAssert.AreEqual(new[] { "1", "3", "4" }, Array.ConvertAll(digits, label => label.text));
            var icon = map.transform.Find("Map base icon").GetComponent<Image>();
            Assert.That(icon.sprite, Is.SameAs(sprite));
            Assert.That(icon.rectTransform.anchoredPosition, Is.EqualTo(Vector2.zero));
            Assert.That(icon.raycastTarget, Is.False);
            for (int index = 0; index < digits.Length; index++)
            {
                Assert.That(digits[index].raycastTarget, Is.False);
                var badge = (RectTransform)digits[index].transform.parent;
                Assert.That(badge.anchoredPosition.y - badge.rect.height * .5f, Is.GreaterThan(icon.rectTransform.rect.height * .5f));
                if (index > 0)
                    Assert.That(badge.position.x, Is.GreaterThan(digits[index - 1].transform.parent.position.x + badge.rect.width));
            }

            squads[0] = Squad(1, new Point(rules.MapSize * .8f, center.Y), 4);
            map.ObserveGameplay(frame);
            Assert.That(((RectTransform)digits[0].transform.parent).anchoredPosition.x, Is.EqualTo(60).Within(.01f));
            map.ResetMap();
            Assert.That(icon.gameObject.activeSelf, Is.False);
            Assert.That(map.GetComponentsInChildren<TMP_Text>(), Is.Empty);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void TacticalMarkersKeepTheBattlefieldsFogAndOptionalRelief(bool useRelief)
        {
            var source = useRelief ? Resources.Load<Texture2D>("MapTestHud/Tactical/Terrain") : null;
            if (useRelief) Assert.That(source, Is.Not.Null);
            map.ConfigureTacticalMarkers(Resources.Load<Sprite>("MapTestHud/Tactical/Base"), source);
            var backdrop = (Texture2D)map.transform.parent.GetComponent<RawImage>().texture;
            var fog = new FogStateReplica(rules);
            const int x = 33, y = 119;
            int cellX = (int)((x + .5f) / backdrop.width * rules.MapSize / rules.CellSize);
            int cellY = (int)((y + .5f) / backdrop.height * rules.MapSize / rules.CellSize);
            int cell = cellX + cellY * fog.Width;
            int pixel = x + y * backdrop.width;

            map.ObserveFog(fog);
            Assert.That(backdrop.GetPixels32()[pixel], Is.EqualTo(new Color32(5, 13, 19, 255)));
            SetFogCell(fog, "explored", cell);
            map.ObserveFog(fog);
            Color32 explored = backdrop.GetPixels32()[pixel];
            SetFogCell(fog, "current", cell);
            map.ObserveFog(fog);
            Color32 visible = backdrop.GetPixels32()[pixel];

            if (useRelief)
            {
                byte relief = source.GetPixels32()[pixel].r;
                Assert.That(explored.g, Is.EqualTo(4 + relief / 2));
                Assert.That(visible.g, Is.EqualTo(12 + relief * 7 / 8).And.GreaterThan(explored.g));
            }
            else
            {
                Assert.That(explored, Is.EqualTo(new Color32(31, 53, 57, 255)));
                Assert.That(visible, Is.EqualTo(new Color32(65, 103, 102, 255)));
            }
            Assert.That(backdrop.GetPixels32()[pixel + 10], Is.EqualTo(new Color32(5, 13, 19, 255)));
        }

        private static void SetFogCell(FogStateReplica fog, string maskField, int cell)
        {
            var mask = (byte[])typeof(FogStateReplica).GetField(maskField, Hidden).GetValue(fog);
            mask[cell >> 3] |= (byte)(1 << (cell & 7));
        }

        private static SquadView Squad(byte id, Point position, int count) =>
            new SquadView(id, position, default, default, default, default, 0, count, 0, 0);
    }
}

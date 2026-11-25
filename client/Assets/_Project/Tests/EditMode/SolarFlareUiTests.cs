using ElementalLegion.Client.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ElementalLegion.Client.Tests
{
    /// <summary>태양 플레어 프리뷰의 자산, 둘레 경로와 열기 요청 수명을 검증한다.</summary>
    public sealed class SolarFlareUiTests
    {
        private const string ScenePath = "Assets/_Project/Scenes/Preview/SolarFlareUiPreview.unity";
        private const string PrefabPath = "Assets/_Project/Prefabs/UI/SolarFlare/SolarFlareWindowEffect.prefab";

        private GameObject root;

        [TearDown]
        public void TearDown()
        {
            if (root != null) Object.DestroyImmediate(root);
        }

        [Test]
        public void PreviewSceneCanBeOpenedWithoutAddingItToBuild()
        {
            Assert.That(AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath), Is.Not.Null,
                "Project 창에서 직접 열 수 있는 플레어 프리뷰 씬이 있어야 합니다.");
            Assert.That(System.Array.Exists(EditorBuildSettings.scenes, scene => scene.enabled && scene.path == ScenePath),
                Is.False);
        }

        [TestCase(1160, 620, 28)]
        [TestCase(288, 196, 18)]
        public void FlowKeepsSpeedAcrossCornersAndWrap(float width, float height, float radius)
        {
            root = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas));
            var node = new GameObject("Path", typeof(RectTransform), typeof(SolarFlareGraphic));
            var rect = (RectTransform)node.transform;
            rect.SetParent(root.transform, false);
            rect.sizeDelta = new Vector2(width, height);
            var graphic = node.GetComponent<SolarFlareGraphic>();
            graphic.Configure(radius, 36);

            float length = graphic.PerimeterLength;
            float expectedLength = 2 * (width + height) - 8 * radius + 2 * Mathf.PI * radius;
            Assert.That(length, Is.EqualTo(expectedLength).Within(1f));
            Vector2 topMiddle = new Vector2(0, height * .5f);
            Vector2 cornerCenter = new Vector2(width * .5f - radius, height * .5f - radius);
            Vector2 topRightArc = cornerCenter + Vector2.one.normalized * radius;
            float straight = graphic.FindNearestDistance(topMiddle);
            float arc = graphic.FindNearestDistance(topRightArc);
            Assert.That(Vector2.Distance(graphic.PointAtDistance(straight), topMiddle), Is.LessThan(.05f));
            Assert.That(Vector2.Distance(graphic.PointAtDistance(arc), topRightArc), Is.LessThan(.5f));

            float step = length * (.004f / 8f);
            float entry = graphic.FindNearestDistance(cornerCenter + Vector2.up * radius);
            float exit = graphic.FindNearestDistance(cornerCenter + Vector2.right * radius);
            foreach (float distance in new[] { straight, entry, arc, exit, length })
            {
                Vector2 before = graphic.PointAtDistance(distance - step);
                Vector2 after = graphic.PointAtDistance(distance + step);
                Assert.That(Vector2.Distance(before, after), Is.EqualTo(step * 2).Within(.035f));
            }
            Assert.That(Vector2.Distance(graphic.PointAtDistance(-step), graphic.PointAtDistance(length - step)),
                Is.LessThan(.01f));
        }

        [Test]
        public void OpenKeepsExactClickUntilLayoutReady()
        {
            var (effect, window, content) = CreateEffect();
            Vector2 origin = new Vector2(117.25f, 208.75f);
            effect.BeginOpen(origin);
            window.anchoredPosition = new Vector2(72, -95);

            Assert.That(effect.RevealWindow(window, content), Is.True);
            Assert.That(effect.ScreenOrigin, Is.EqualTo(origin));
            Assert.That(content.interactable, Is.False);
            Assert.That(window.GetComponent<Image>().raycastTarget, Is.True);
            var launch = effect.GetComponentInChildren<RawImage>();
            Vector4 localOrigin = launch.material.GetVector("_Origin");
            Vector2 renderedOrigin = RectTransformUtility.WorldToScreenPoint(null,
                launch.rectTransform.TransformPoint(launch.rectTransform.rect.min + (Vector2)localOrigin));
            Assert.That(Vector2.Distance(origin, renderedOrigin), Is.LessThan(2f));
        }

        [Test]
        public void CancelledOpenDoesNotReveal()
        {
            var (effect, window, content) = CreateEffect();
            effect.BeginOpen(new Vector2(30, 40));
            effect.Stop();

            Assert.That(effect.RevealWindow(window, content), Is.False);
            Assert.That(window.GetComponentsInChildren<SolarFlareGraphic>(), Is.Empty);
            Assert.That(effect.GetComponentsInChildren<RawImage>(), Is.Empty);
        }

        [Test]
        public void ExistingWindowRestoresInitiallyDisabledRegionAfterReveal()
        {
            var (effect, window, _) = CreateEffect();
            var child = CreateWindow(window, new Vector2(58, 32));
            var disabled = child.gameObject.AddComponent<CanvasGroup>();
            disabled.alpha = .4f;
            disabled.interactable = false;
            disabled.blocksRaycasts = false;
            effect.BeginOpen(new Vector2(100, 200));

            Assert.That(effect.RevealExistingWindow(window), Is.True);
            Assert.That(disabled.alpha, Is.Zero);
            Assert.That(window.GetComponent<Image>().raycastTarget, Is.True);
            AdvanceBy(effect, .8d);

            Assert.That(child.parent, Is.SameAs(window));
            Assert.That(disabled.alpha, Is.EqualTo(.4f));
            Assert.That(disabled.interactable, Is.False);
            Assert.That(disabled.blocksRaycasts, Is.False);
        }

        [Test]
        public void PlayButtonSendsAcceptedPointerPositionOnce()
        {
            var (_, window, _) = CreateEffect();
            var font = AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>(
                "Assets/_Project/Settings/UI/LegionUiSDF.asset");
            var ui = new ObservatoryUi(font);
            Vector2 delivered = default;
            int calls = 0;
            var button = ui.PointerButton(window, "열기", 30, 20, 90, 40, point => { delivered = point; calls++; });
            var pointer = new PointerEventData(null) { button = PointerEventData.InputButton.Left, position = new Vector2(131, 116) };
            button.OnPointerClick(pointer);
            Assert.That(delivered, Is.EqualTo(pointer.position));
            Assert.That(calls, Is.EqualTo(1));
            button.interactable = false;
            button.OnPointerClick(pointer);
            Assert.That(calls, Is.EqualTo(1));
        }

        [Test]
        public void DelayedLayoutKeepsLightAtTheClick()
        {
            var (effect, _, _) = CreateEffect();
            effect.BeginOpen(new Vector2(72, 230));

            AdvanceBy(effect, .21);

            Assert.That(effect.GetComponentInChildren<RawImage>(), Is.Not.Null,
                "레이아웃이 확정될 때까지 클릭 자리에서 연결선이 나올 뿌리가 남아야 합니다.");
            effect.Stop();
            Assert.That(effect.GetComponentsInChildren<RawImage>(), Is.Empty);
        }

        [Test]
        public void ContentAppearsAsItsBackingReachesIt()
        {
            var (effect, window, content) = CreateEffect();
            var near = CreateWindow((RectTransform)content.transform, new Vector2(52, 26));
            near.anchoredPosition = new Vector2(-105, 0);
            var far = CreateWindow((RectTransform)content.transform, new Vector2(52, 26));
            far.anchoredPosition = new Vector2(110, 0);
            var farButton = far.gameObject.AddComponent<Button>();
            Vector2 click = RectTransformUtility.WorldToScreenPoint(null,
                window.TransformPoint(new Vector2(window.rect.xMin - 80, 0)));
            effect.BeginOpen(click);
            Assert.That(effect.RevealWindow(window, content), Is.True);

            AdvanceBy(effect, .24);

            Assert.That(EffectiveAlpha(content, near), Is.GreaterThan(0f));
            Assert.That(EffectiveAlpha(content, far), Is.Zero);
            Assert.That(farButton.IsInteractable(), Is.False);
            AdvanceBy(effect, .7);
            Assert.That(EffectiveAlpha(content, far), Is.EqualTo(1f));
            Assert.That(farButton.IsInteractable(), Is.True);
        }

        [TestCase(1f)]
        [TestCase(-1f)]
        public void TransferConnectsOnlyItsEndpointsAndSignalsArrivalOnce(float direction)
        {
            var (effect, _, _) = CreateEffect();
            var (source, target) = CreateSquadSlots(direction);
            int arrivals = 0;
            effect.PlayTransfer(source, target, () => arrivals++);

            AdvanceBy(effect, .15);

            Assert.That(arrivals, Is.Zero);
            var beam = effect.GetComponentInChildren<RawImage>();
            Assert.That(beam, Is.Not.Null);
            Assert.That(beam.raycastTarget, Is.False);
            Assert.That(beam.material.GetFloat("_BendSign"), Is.EqualTo(direction));
            AssertBeamEndpoint(beam, "_Origin", source);
            AssertBeamEndpoint(beam, "_Destination", target);

            AdvanceBy(effect, .31);
            Assert.That(arrivals, Is.EqualTo(1));
            AdvanceBy(effect, .6);
            Assert.That(arrivals, Is.EqualTo(1));
            Assert.That(effect.GetComponentsInChildren<RawImage>(), Is.Empty);
        }

        [Test]
        public void TransferCancellationAndReducedMotionKeepOnlyValidArrival()
        {
            var (effect, _, _) = CreateEffect();
            var (source, target) = CreateSquadSlots(1);
            int arrivals = 0;
            effect.PlayTransfer(source, target, () => arrivals++);
            effect.Stop();
            AdvanceBy(effect, .6);
            Assert.That(arrivals, Is.Zero);

            effect.PlayTransfer(target, source, () => arrivals++);
            effect.SetReducedMotion(true);
            Assert.That(arrivals, Is.EqualTo(1));
            Assert.That(effect.GetComponentsInChildren<RawImage>(), Is.Empty);

            effect.PlayTransfer(source, target, () => arrivals++);
            Assert.That(arrivals, Is.EqualTo(2));
            Assert.That(effect.GetComponentsInChildren<RawImage>(), Is.Empty);
        }

        [Test]
        public void HudFlowMovesOneOuterStripWithoutRebuildingTheMesh()
        {
            var (effect, _, _) = CreateEffect();
            var node = new GameObject("Squads", typeof(RectTransform), typeof(SolarFlareHudFrame));
            var rect = (RectTransform)node.transform;
            rect.SetParent(root.transform, false);
            rect.sizeDelta = new Vector2(620, 76);
            var hud = node.GetComponent<SolarFlareHudFrame>();
            hud.ConfigureFlow(effect.FlareMaterial, 42, .44f, .2f, 110, .18f);
            hud.ConfigureFlow(effect.FlareMaterial, 42, .44f, .2f, 110, .18f);
            Canvas.ForceUpdateCanvases();
            var layers = hud.GetComponentsInChildren<SolarFlareGraphic>();
            Assert.That(layers, Has.Length.EqualTo(1));
            Assert.That(layers[0].raycastTarget, Is.False);
            Assert.That(layers[0].material.GetFloat("_HaloStrength"), Is.EqualTo(.2f));
            Assert.That(layers[0].material.GetFloat("_BranchStrength"), Is.Zero);
            Assert.That(effect.FlareMaterial.GetFloat("_HaloStrength"), Is.EqualTo(1f));

            int dirty = 0;
            layers[0].RegisterDirtyVerticesCallback(() => dirty++);
            hud.TickFlow(10);
            float start = layers[0].material.GetFloat("_FlowHead");
            hud.TickFlow(10.5);
            Assert.That(layers[0].material.GetFloat("_FlowHead") - start, Is.EqualTo(55f).Within(.01f));
            Assert.That(dirty, Is.Zero);

            hud.SetReducedMotion(true);
            Assert.That(layers[0].gameObject.activeSelf, Is.True);
            Assert.That(layers[0].material.GetFloat("_Motion"), Is.Zero);
            Assert.That(hud.isActiveAndEnabled, Is.True);
            float frozen = layers[0].material.GetFloat("_FlowHead");
            hud.TickFlow(11);
            Assert.That(layers[0].material.GetFloat("_FlowHead"), Is.EqualTo(frozen));
            Assert.That(dirty, Is.Zero);

            float perimeter = layers[0].material.GetFloat("_Perimeter");
            rect.sizeDelta += Vector2.right * 60f;
            Canvas.ForceUpdateCanvases();
            hud.TickFlow(11.5);
            Assert.That(layers[0].material.GetFloat("_Perimeter"), Is.GreaterThan(perimeter));

            hud.SetReducedMotion(false);
            Assert.That(layers[0].material.GetFloat("_Motion"), Is.EqualTo(1f));
        }

        [Test]
        public void ReducedMotionShowsCompletedWindow()
        {
            var (effect, window, content) = CreateEffect();
            effect.BeginOpen(new Vector2(35, 45));
            Assert.That(effect.RevealWindow(window, content), Is.True);
            Assert.That(content.alpha, Is.Zero);

            effect.SetReducedMotion(true);

            Assert.That(content.alpha, Is.EqualTo(1f));
            Assert.That(content.interactable, Is.True);
            Assert.That(effect.GetComponentsInChildren<RawImage>(), Is.Empty);
            var layers = window.GetComponentsInChildren<SolarFlareGraphic>();
            Assert.That(layers, Has.Length.EqualTo(2));
            foreach (var graphic in layers)
            {
                Assert.That(graphic.raycastTarget, Is.False);
                Assert.That(graphic.material.GetFloat("_Reveal"), Is.EqualTo(1f));
                Assert.That(graphic.material.GetFloat("_Motion"), Is.Zero);
            }
        }

        private (SolarFlareWindowEffect Effect, RectTransform Window, CanvasGroup Content) CreateEffect()
        {
            root = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas));
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var prefab = AssetDatabase.LoadAssetAtPath<SolarFlareWindowEffect>(PrefabPath);
            Assert.That(prefab, Is.Not.Null);
            var effect = Object.Instantiate(prefab, root.transform, false);
            RectTransform window = CreateWindow((RectTransform)root.transform, new Vector2(340, 240));
            CanvasGroup content = CreateWindow(window, new Vector2(320, 200)).gameObject.AddComponent<CanvasGroup>();
            Canvas.ForceUpdateCanvases();
            return (effect, window, content);
        }

        private static RectTransform CreateWindow(RectTransform parent, Vector2 size)
        {
            var rect = (RectTransform)new GameObject("Window", typeof(RectTransform), typeof(Image)).transform;
            rect.SetParent(parent, false);
            rect.sizeDelta = size;
            return rect;
        }

        private (RectTransform Source, RectTransform Target) CreateSquadSlots(float direction)
        {
            var source = CreateWindow((RectTransform)root.transform, new Vector2(100, 50));
            source.anchoredPosition = new Vector2(-120 * direction, -130);
            var target = CreateWindow((RectTransform)root.transform, new Vector2(100, 50));
            target.anchoredPosition = new Vector2(120 * direction, -130);
            return (source, target);
        }

        private static void AssertBeamEndpoint(RawImage beam, string property, RectTransform slot)
        {
            var local = beam.rectTransform.rect.min + (Vector2)beam.material.GetVector(property);
            Vector2 actual = RectTransformUtility.WorldToScreenPoint(null, beam.rectTransform.TransformPoint(local));
            Vector2 expected = RectTransformUtility.WorldToScreenPoint(null,
                slot.TransformPoint(new Vector2(slot.rect.center.x, slot.rect.yMax)));
            Assert.That(Vector2.Distance(actual, expected), Is.LessThan(.01f));
        }

        private static float EffectiveAlpha(CanvasGroup content, RectTransform visual)
        {
            var region = visual.GetComponent<CanvasGroup>();
            return content.alpha * (region != null ? region.alpha : 1f);
        }

        private static void AdvanceBy(SolarFlareWindowEffect effect, double seconds) =>
            effect.Advance(Time.unscaledTimeAsDouble + seconds);
    }
}

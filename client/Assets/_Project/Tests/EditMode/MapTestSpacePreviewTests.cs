using System.Linq;
using ElementalLegion.Client.Camera;
using ElementalLegion.Client.Legion;
using ElementalLegion.Shared.Data;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using WorldCamera = UnityEngine.Camera;

namespace ElementalLegion.Client.Tests
{
    public sealed class MapTestSpacePreviewTests
    {
        [Test]
        public void MapTestKeepsTheEditCameraAndStartsTheGroundlessCombatPreviewInPlay()
        {
            var scene = EditorSceneManager.OpenPreviewScene("Assets/_Project/Scenes/Preview/MapTest.unity");
            try
            {
                var sceneRoots = scene.GetRootGameObjects().Where(root => root.activeInHierarchy).ToArray();
                var camera = sceneRoots.SelectMany(root => root.GetComponentsInChildren<WorldCamera>())
                    .Single(view => view.isActiveAndEnabled);
                var preview = camera.GetComponent<MapTestSpacePreview>();
                Assert.That(preview, Is.Not.Null);
                Assert.That(preview.SpaceMaterial, Is.Not.Null);
                Assert.That(preview.SpaceMaterial.shader.isSupported, Is.True);
                Assert.That(preview.SpaceMaterial.FindPass("TravelDustGeometry"), Is.GreaterThanOrEqualTo(0));
                Assert.That(preview.SpaceMaterial.HasProperty("_TravelDustBase"), Is.True);
                Assert.That(preview.SpaceMaterial.GetFloat("_TravelDustBase"), Is.GreaterThan(0));
                Assert.That(preview.SpaceMaterial.GetFloat("_TravelDustPatches"), Is.GreaterThan(0));
                Assert.That(preview.SpaceMaterial.GetTexture("_StarTex"), Is.Not.Null);
                Assert.That(preview.SpaceMaterial.GetTexture("_BurstTex"), Is.Not.Null);
                Assert.That(preview.SpaceMaterial.GetTexture("_NoiseTex"), Is.TypeOf<Texture3D>());
                Assert.That(camera.orthographic, Is.False);
                Assert.That(camera.clearFlags, Is.EqualTo(CameraClearFlags.SolidColor));
                var cameraData = camera.GetUniversalAdditionalCameraData();
                Assert.That(cameraData.renderPostProcessing, Is.True);
                var bloomVolume = camera.GetComponent<Volume>();
                Assert.That(bloomVolume.sharedProfile.TryGet<Bloom>(out _), Is.True);
                int previewLayer = LayerMask.NameToLayer("MapTestPreview");
                Assert.That(previewLayer, Is.GreaterThanOrEqualTo(0));
                Assert.That(bloomVolume.gameObject.layer, Is.EqualTo(previewLayer));
                Assert.That(cameraData.volumeLayerMask.value, Is.EqualTo(1 << previewLayer));
                Assert.That(sceneRoots.SelectMany(root => root.GetComponentsInChildren<MapTestTerrain>()), Is.Empty);
                Assert.That(sceneRoots.SelectMany(root => root.GetComponentsInChildren<ElementalVisuals>()), Is.Empty);

                var play = sceneRoots.SelectMany(root => root.GetComponentsInChildren<MapTestPlay>()).Single();
                var playSettings = new SerializedObject(play);
                Assert.That(playSettings.FindProperty("previewCamera").objectReferenceValue, Is.SameAs(camera.gameObject));
                Assert.That(playSettings.FindProperty("terrain").objectReferenceValue, Is.Null);
                Assert.That(playSettings.FindProperty("localPreviewPort").intValue, Is.InRange(1, ushort.MaxValue));

                var visuals = (ElementalVisuals)playSettings.FindProperty("client").objectReferenceValue;
                Assert.That(visuals.gameObject.activeSelf, Is.False);
                Assert.That(visuals.TargetCamera.orthographic, Is.False);
                var combatSky = visuals.TargetCamera.GetComponent<MapTestSpacePreview>();
                Assert.That(combatSky.SpaceMaterial, Is.SameAs(preview.SpaceMaterial));
                Assert.That(new SerializedObject(combatSky).FindProperty("controlCamera").boolValue, Is.False);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        [TestCase("PC_Renderer", true), TestCase("Mobile_Renderer", false)]
        public void UrpRendererDataEnablesThePreviewFeature(string asset, bool volumetricLighting)
        {
            var renderer = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(
                $"Assets/_Project/Settings/Rendering/{asset}.asset");
            Assert.That(renderer, Is.Not.Null);
            var feature = renderer.rendererFeatures.OfType<MapTestSpaceRendererFeature>().Single();
            Assert.That(feature.isActive, Is.True);
            Assert.That(new SerializedObject(feature).FindProperty("enableVolumetricLighting").boolValue,
                Is.EqualTo(volumetricLighting));
        }

        [Test]
        public void BattlefieldDustReducesOpaqueContrastAtIncreasingDistances()
        {
            const int size = 96;
            const int layer = 31;
            const string materialPath = "Assets/_Project/Art/MapTestSpace/MapTestSpace.mat";
            var root = new GameObject("MapTest dust render fixture");
            var background = new Material(AssetDatabase.LoadAssetAtPath<Material>(materialPath));
            var marker = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            var target = new RenderTexture(size, size, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            var readback = new Texture2D(size, size, TextureFormat.RGBAFloat, false, true);
            RenderTexture previous = RenderTexture.active;
            try
            {
                var camera = root.AddComponent<WorldCamera>();
                camera.enabled = false;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.transform.position = new Vector3(40000, 0, 40000);
                camera.fieldOfView = 52;
                camera.aspect = 1;
                camera.cullingMask = 1 << layer;
                var preview = new SerializedObject(root.AddComponent<MapTestSpacePreview>());
                preview.FindProperty("spaceMaterial").objectReferenceValue = background;
                preview.ApplyModifiedPropertiesWithoutUndo();

                marker.SetColor("_BaseColor", Color.white);
                float[] distance = { 18, 54, 104 };
                var positions = new Vector2Int[distance.Length];
                for (int i = 0; i < distance.Length; ++i)
                {
                    float x = 0.23f + 0.27f * i;
                    var tile = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    tile.layer = layer;
                    tile.transform.SetParent(root.transform);
                    tile.transform.position = camera.ViewportToWorldPoint(new Vector3(x, 0.5f, distance[i]));
                    tile.transform.localScale = Vector3.one * (distance[i] * 0.14f);
                    tile.GetComponent<MeshRenderer>().sharedMaterial = marker;
                    positions[i] = new Vector2Int((int)(x * size), size / 2);
                }

                background.SetFloat("_TravelDustPatches", 0);
                target.Create();
                RenderDustFixture(camera, target, readback);
                float[] dusty = positions.Select(point => readback.GetPixel(point.x, point.y).r).ToArray();
                background.SetFloat("_TravelDustBase", 0);
                RenderDustFixture(camera, target, readback);
                foreach (Vector2Int point in positions)
                    Assert.That(readback.GetPixel(point.x, point.y).r, Is.GreaterThan(0.9f));
                Assert.That(dusty[0], Is.GreaterThan(0.75f), "가까운 표식의 대비");
                Assert.That(dusty[1], Is.LessThan(dusty[0] - 0.06f), "가까운 표식과 중간 표식의 차이");
                Assert.That(dusty[2], Is.LessThan(dusty[1] - 0.08f), "중간 표식과 먼 표식의 차이");
                TestContext.WriteLine($"먼지가 켜진 표식의 선형 R: {dusty[0]:F3}, {dusty[1]:F3}, {dusty[2]:F3}");
            }
            finally
            {
                RenderTexture.active = previous;
                target.Release();
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(background);
                Object.DestroyImmediate(marker);
                Object.DestroyImmediate(readback);
                Object.DestroyImmediate(target);
            }
        }

        private static void RenderDustFixture(WorldCamera camera, RenderTexture target, Texture2D readback)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("그래픽 장치가 없는 -nographics 실행에서는 렌더 검사를 건너뜁니다.");
            RenderPipeline.SubmitRenderRequest(camera, new UniversalRenderPipeline.SingleCameraRequest { destination = target });
            RenderTexture.active = target;
            readback.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            readback.Apply();
        }

        [Test]
        public void NearGrainsRemainVisibleAfterTheOpeningClockHandsOff()
        {
            const int size = 256;
            var root = new GameObject("Legion near dust handoff");
            var background = new Material(AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Materials/LegionSpace.mat"));
            var target = new RenderTexture(size, size, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            var readback = new Texture2D(size, size, TextureFormat.RGBAFloat, false, true);
            RenderTexture previous = RenderTexture.active;
            try
            {
                var camera = root.AddComponent<WorldCamera>();
                camera.enabled = false;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.cullingMask = 0;
                camera.aspect = 1;
                camera.transform.SetPositionAndRotation(new Vector3(720, 32, 748), Quaternion.Euler(62, 0, 0));
                var preview = root.AddComponent<MapTestSpacePreview>();
                var settings = new SerializedObject(preview);
                settings.FindProperty("spaceMaterial").objectReferenceValue = background;
                settings.ApplyModifiedPropertiesWithoutUndo();
                preview.ConfigureWorldSize(1680);
                preview.SetOpeningSeconds(9.95f, 1f);
                preview.SetOpeningSeconds(null);
                background.SetFloat("_VolumetricLighting", 0);
                background.SetColor("_NearDustTint", Color.white);
                target.Create();
                RenderDustFixture(camera, target, readback);
                Color[] on = readback.GetPixels();
                background.SetFloat("_NearDustStrength", 0f);
                RenderDustFixture(camera, target, readback);
                int changed = readback.GetPixels().Where((pixel, i) => on[i].r > pixel.r + .003f).Count();
                Assert.That(changed, Is.GreaterThan(3), "오프닝에서 전투로 넘어간 뒤에도 가까운 먼지가 보여야 합니다.");
            }
            finally
            {
                RenderTexture.active = previous;
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(background);
                Object.DestroyImmediate(readback);
                Object.DestroyImmediate(target);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void LegionSpaceBackgroundDimsBeyondTheCurrentRoomBoundary(bool volumetric)
        {
            const int size = 96;
            var root = new GameObject("Legion world edge fixture");
            var background = new Material(AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Materials/LegionSpace.mat"));
            var target = new RenderTexture(size, size, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            var readback = new Texture2D(size, size, TextureFormat.RGBAFloat, false, true);
            RenderTexture previous = RenderTexture.active;
            try
            {
                Assert.That(background.GetFloat("_ClipSpaceToWorld"), Is.EqualTo(1f));
                var camera = root.AddComponent<WorldCamera>();
                camera.enabled = false;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.cullingMask = 0;
                camera.aspect = 1;
                camera.transform.SetPositionAndRotation(new Vector3(600, 120, 600), Quaternion.Euler(90, 0, 0));
                var preview = root.AddComponent<MapTestSpacePreview>();
                var settings = new SerializedObject(preview);
                settings.FindProperty("spaceMaterial").objectReferenceValue = background;
                settings.FindProperty("centerOnWorld").boolValue = true;
                settings.ApplyModifiedPropertiesWithoutUndo();

                background.SetTexture("_StarTex", Texture2D.whiteTexture);
                background.SetFloat("_VolumetricLighting", volumetric ? 1f : 0f);
                // 경계 바로 밖의 시험 픽셀에서도 설정한 밝기 비율이 나오도록 어두워지는 구간을 좁힌다.
                background.SetFloat("_OutsideWorldFade", 1f);
                preview.ConfigureWorldSize(600);
                target.Create();
                RenderDustFixture(camera, target, readback);

                Assert.That(readback.GetPixel(24, 24).r, Is.GreaterThan(0.1f));
                AssertDimmed(72, 24, 24, 24);
                AssertDimmed(24, 72, 24, 24);

                camera.transform.position = new Vector3(0, 120, 0);
                RenderDustFixture(camera, target, readback);
                Assert.That(readback.GetPixel(72, 72).r, Is.GreaterThan(0.1f));
                AssertDimmed(24, 72, 72, 72);
                AssertDimmed(72, 24, 72, 72);

                camera.transform.position = new Vector3(600, 120, 600);
                preview.ConfigureWorldSize(1680);
                RenderDustFixture(camera, target, readback);
                Assert.That(readback.GetPixel(72, 72).r, Is.GreaterThan(0.1f));

                // 맵 밖은 끊기지 않고 그려지되, 경계에서 멀어지면 설정한 비율 근처까지 어두워진다.
                void AssertDimmed(int x, int y, int insideX, int insideY)
                {
                    float outside = readback.GetPixel(x, y).r, inside = readback.GetPixel(insideX, insideY).r;
                    float dim = background.GetFloat("_OutsideWorldDim");
                    Assert.That(outside, Is.GreaterThan(0f), "맵 밖도 검게 잘리지 않아야 합니다");
                    Assert.That(outside, Is.LessThan(inside * (dim + .15f)), "맵 밖은 어둡게 보여야 합니다");
                }
            }
            finally
            {
                RenderTexture.active = previous;
                target.Release();
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(background);
                Object.DestroyImmediate(readback);
                Object.DestroyImmediate(target);
            }
        }

        [Test]
        public void LegionDustScattersBlueLightNearTheBurstWithoutBrighteningDistantDust()
        {
            const int size = 64;
            const string materialPath = "Assets/_Project/Materials/LegionSpace.mat";
            var root = new GameObject("Legion dust lighting fixture");
            var background = new Material(AssetDatabase.LoadAssetAtPath<Material>(materialPath));
            var target = new RenderTexture(size, size, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            var readback = new Texture2D(size, size, TextureFormat.RGBAFloat, false, true);
            RenderTexture previous = RenderTexture.active;
            try
            {
                Assert.That(background.HasProperty("_TravelDustBurstStrength"), Is.True);
                Assert.That(background.GetFloat("_TravelDustBurstStrength"), Is.GreaterThan(0f));
                var camera = root.AddComponent<WorldCamera>();
                camera.enabled = false;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.cullingMask = 0;
                camera.transform.SetPositionAndRotation(new Vector3(840, 115, 840), Quaternion.Euler(90, 0, 0));
                var preview = new SerializedObject(root.AddComponent<MapTestSpacePreview>());
                preview.FindProperty("spaceMaterial").objectReferenceValue = background;
                preview.ApplyModifiedPropertiesWithoutUndo();

                background.SetTexture("_BurstTex", Texture2D.blackTexture);
                background.SetFloat("_FogDensity", 0);
                background.SetFloat("_DustIntensity", 0);
                background.SetFloat("_StarIntensity", 0);
                target.Create();
                RenderDustFixture(camera, target, readback);
                Color beforePulse = BrightestDustPixel();
                background.SetFloat("_BurstPulseOffset", 0.5f);
                RenderDustFixture(camera, target, readback);
                Color lit = BrightestDustPixel();

                float strength = background.GetFloat("_TravelDustBurstStrength");
                background.SetFloat("_TravelDustBurstStrength", 0);
                RenderDustFixture(camera, target, readback);
                Color nearUnlit = BrightestDustPixel();

                background.SetFloat("_TravelDustBurstStrength", strength);
                camera.transform.position += Vector3.right * (2 * background.GetFloat("_TravelDustBurstReach"));
                RenderDustFixture(camera, target, readback);
                Color outside = BrightestDustPixel();
                background.SetFloat("_TravelDustBurstStrength", 0);
                RenderDustFixture(camera, target, readback);
                Color farUnlit = BrightestDustPixel();

                Assert.That(lit.b, Is.GreaterThan(nearUnlit.b + 0.03f));
                Assert.That(lit.b - nearUnlit.b, Is.GreaterThan(lit.r - nearUnlit.r));
                Assert.That(lit.b, Is.GreaterThan(beforePulse.b + 0.01f), "빛결 도착 전후의 전장 먼지 대비");
                Assert.That(outside.b, Is.EqualTo(farUnlit.b).Within(0.001f));

                Color BrightestDustPixel()
                {
                    Color brightest = Color.black;
                    foreach (Color pixel in readback.GetPixels())
                        if (pixel.b > brightest.b)
                            brightest = pixel;
                    return brightest;
                }
            }
            finally
            {
                RenderTexture.active = previous;
                target.Release();
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(background);
                Object.DestroyImmediate(readback);
                Object.DestroyImmediate(target);
            }
        }

        [Test]
        public void LegionMidDepthDustPersistsAcrossLightingAndRespondsToTheBurstPulse()
        {
            const int width = 128;
            const int height = 72;
            var root = new GameObject("Legion nebula lighting fixture");
            var background = new Material(AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Materials/LegionSpace.mat"));
            var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            var readback = new Texture2D(width, height, TextureFormat.RGBAFloat, false, true);
            RenderTexture previous = RenderTexture.active;
            try
            {
                var camera = root.AddComponent<WorldCamera>();
                camera.enabled = false;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.cullingMask = 0;
                camera.fieldOfView = 52;
                camera.aspect = (float)width / height;
                camera.transform.SetPositionAndRotation(new Vector3(830, 41, 691),
                    Quaternion.LookRotation(new Vector3(0, -48, 25), Vector3.up));
                var preview = new SerializedObject(root.AddComponent<MapTestSpacePreview>());
                preview.FindProperty("spaceMaterial").objectReferenceValue = background;
                preview.ApplyModifiedPropertiesWithoutUndo();

                // 발광 이미지와 가까운 먼지를 빼고 두 공간 사이의 성운만 비교합니다.
                background.DisableKeyword("_LEGION_BURST_CROSS_PARTICLES");
                background.SetTexture("_BurstTex", Texture2D.blackTexture);
                background.SetFloat("_TravelDustBase", 0);
                background.SetFloat("_TravelDustPatches", 0);
                background.SetFloat("_BurstPulseOffset", 0);
                target.Create();
                RenderDustFixture(camera, target, readback);
                float early = readback.GetPixel(65, 23).b;

                background.SetFloat("_BurstPulseOffset", 0.375f);
                RenderDustFixture(camera, target, readback);
                Assert.That(readback.GetPixel(65, 23).b, Is.GreaterThan(early + 0.004f));

                // 조명을 끈 뒤 기존 광원 반경 밖에서도 먼지가 뒤쪽 빛을 가리는지 확인합니다.
                background.SetFloat("_BurstPropagationStrength", 0);
                background.SetFloat("_BurstIntensity", 0);
                background.SetFloat("_StarIntensity", 0);
                background.SetFloat("_DustIntensity", 0);
                background.SetColor("_SpaceColor", Color.white);
                background.SetColor("_FogShadow", Color.black);
                background.SetColor("_FogLight", Color.black);
                RenderDustFixture(camera, target, readback);
                float withDust = readback.GetPixel(22, 23).r;

                background.SetFloat("_DeepDustBase", 0);
                background.SetFloat("_DeepDustLayers", 0);
                RenderDustFixture(camera, target, readback);
                Assert.That(readback.GetPixel(22, 23).r, Is.GreaterThan(withDust + 0.025f));
            }
            finally
            {
                RenderTexture.active = previous;
                target.Release();
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(background);
                Object.DestroyImmediate(readback);
                Object.DestroyImmediate(target);
            }
        }

        [Test]
        public void LegionVolumetricCompositeLightsDistantOpaqueSurfacesWithoutBleedingOverNearOnes()
        {
            const int size = 96;
            const int layer = 31;
            var root = new GameObject("Legion volumetric depth fixture");
            var background = new Material(AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Materials/LegionSpace.mat"));
            var marker = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            var target = new RenderTexture(size, size, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            var readback = new Texture2D(size, size, TextureFormat.RGBAFloat, false, true);
            RenderTexture previous = RenderTexture.active;
            try
            {
                Assert.That(background.GetFloat("_VolumetricLighting"), Is.GreaterThan(0.5f));
                background.DisableKeyword("_LEGION_BURST_CROSS_PARTICLES");
                var camera = root.AddComponent<WorldCamera>();
                camera.enabled = false;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.cullingMask = 1 << layer;
                camera.fieldOfView = 52;
                camera.aspect = 1;
                camera.farClipPlane = 1200;
                camera.transform.SetPositionAndRotation(new Vector3(840, 125, 840), Quaternion.Euler(90, 0, 0));
                var preview = new SerializedObject(root.AddComponent<MapTestSpacePreview>());
                preview.FindProperty("spaceMaterial").objectReferenceValue = background;
                preview.ApplyModifiedPropertiesWithoutUndo();

                background.SetFloat("_TravelDustBase", 0);
                background.SetFloat("_TravelDustPatches", 0);
                background.SetFloat("_DeepDustBase", 0.32f);
                background.SetFloat("_DeepDustLayers", 0);
                background.SetTexture("_BurstTex", Texture2D.blackTexture);
                marker.SetColor("_BaseColor", Color.black);
                PlaceMarker(new Vector2(0.30f, 0.36f), 12);
                PlaceMarker(new Vector2(0.70f, 0.67f), 650);
                target.Create();

                RenderDustFixture(camera, target, readback);
                Color near = readback.GetPixel(29, 34);
                Color far = readback.GetPixel(67, 64);
                background.SetFloat("_VolumetricLighting", 0);
                RenderDustFixture(camera, target, readback);
                Color legacyFar = readback.GetPixel(67, 64);

                Assert.That(legacyFar.b, Is.LessThan(0.005f), "먼 검은 표식이 화면을 가렸는지 확인합니다.");
                Assert.That(far.b, Is.GreaterThan(legacyFar.b + 0.025f), "먼 물체 앞까지 산란광을 합성합니다.");
                Assert.That(near.b, Is.LessThan(far.b * 0.25f), "가까운 물체 뒤의 산란광을 더하지 않습니다.");

                void PlaceMarker(Vector2 viewport, float distance)
                {
                    var tile = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    tile.layer = layer;
                    tile.transform.SetParent(root.transform);
                    tile.transform.SetPositionAndRotation(camera.ViewportToWorldPoint(new Vector3(viewport.x, viewport.y, distance)),
                        camera.transform.rotation);
                    tile.transform.localScale = Vector3.one * (distance * 0.24f);
                    tile.GetComponent<MeshRenderer>().sharedMaterial = marker;
                }
            }
            finally
            {
                RenderTexture.active = previous;
                target.Release();
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(background);
                Object.DestroyImmediate(marker);
                Object.DestroyImmediate(readback);
                Object.DestroyImmediate(target);
            }
        }

        [Test]
        public void AutomaticCameraPathMovesOnBothSidesAndReturnsToItsStartingView()
        {
            (Vector2 offset, float zoom) At(float phase) => MapTestSpacePreview.SampleTour(phase, 500);

            var start = At(0);
            var right = At(.25f);
            var farthest = At(.5f);
            var left = At(.75f);
            Assert.That(start, Is.EqualTo((Vector2.zero, 0f)));
            Assert.That(At(1), Is.EqualTo(start));
            Assert.That(right.offset.x, Is.GreaterThan(0));
            Assert.That(left.offset.x, Is.LessThan(0));
            Assert.That(farthest.offset.y, Is.GreaterThan(right.offset.y));
            Assert.That(farthest.zoom, Is.EqualTo(1).Within(.001f));
        }

        [Test]
        public void CameraPanningKeepsTheSphereAnchoredAndSeparatesTheTwoBackgroundDepths()
        {
            var owner = new GameObject("MapTest space camera");
            try
            {
                var preview = owner.AddComponent<MapTestSpacePreview>();
                var camera = owner.GetComponent<WorldCamera>();
                camera.orthographic = true;
                owner.transform.SetPositionAndRotation(new Vector3(840, 1600, 840), Quaternion.Euler(90, 0, 0));

                var centered = preview.CaptureFrame(camera);
                owner.transform.position += new Vector3(240, 0, -120);
                var shifted = preview.CaptureFrame(camera);

                Assert.That(shifted.Sphere, Is.EqualTo(centered.Sphere));
                Assert.That(centered.Burst.z, Is.LessThan(0));
                Assert.That(centered.Stars.z, Is.LessThan(centered.Burst.z));
                float burstScreenTravel = 240 - (shifted.Burst.x - centered.Burst.x);
                float starScreenTravel = 240 - (shifted.Stars.x - centered.Stars.x);
                Assert.That(starScreenTravel, Is.GreaterThan(0).And.LessThan(burstScreenTravel));
                Assert.That(burstScreenTravel, Is.LessThan(240));
                Assert.That(shifted.Burst.y, Is.LessThan(centered.Burst.y));
                Assert.That(shifted.Stars.y, Is.LessThan(centered.Stars.y));
            }
            finally
            {
                Object.DestroyImmediate(owner);
            }
        }

        [Test]
        public void PerspectivePanningKeepsWorldLayersInPlaceAndMovesNearPointsFartherOnScreen()
        {
            var owner = new GameObject("MapTest perspective depth");
            try
            {
                var preview = owner.AddComponent<MapTestSpacePreview>();
                var camera = owner.GetComponent<WorldCamera>();
                camera.orthographic = false;
                owner.transform.SetPositionAndRotation(new Vector3(840, 1450, 840), Quaternion.Euler(90, 0, 0));

                var frame = preview.CaptureFrame(camera);
                var near = new Vector3(840, 0, 840);
                var burst = new Vector3(frame.Burst.x, frame.Burst.z, frame.Burst.y);
                var stars = new Vector3(840, frame.Stars.z, 840);
                float start = camera.WorldToViewportPoint(near).x;
                owner.transform.position += Vector3.right * 200;
                var shifted = preview.CaptureFrame(camera);
                Assert.That(shifted.Stars, Is.EqualTo(frame.Stars));
                Assert.That(shifted.Burst, Is.EqualTo(frame.Burst));
                float nearTravel = start - camera.WorldToViewportPoint(near).x;
                float burstTravel = start - camera.WorldToViewportPoint(burst).x;
                float starTravel = start - camera.WorldToViewportPoint(stars).x;
                Assert.That(starTravel, Is.GreaterThan(0).And.LessThan(burstTravel));
                Assert.That(burstTravel, Is.LessThan(nearTravel));
            }
            finally
            {
                Object.DestroyImmediate(owner);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void WorldSizeCentersTheBurstAndMovesOnlyAnOptedInSphere(bool centerOnWorld)
        {
            var owner = new GameObject("MapTest world center");
            try
            {
                var preview = owner.AddComponent<MapTestSpacePreview>();
                var camera = owner.GetComponent<WorldCamera>();
                camera.orthographic = false;
                var settings = new SerializedObject(preview);
                settings.FindProperty("centerOnWorld").boolValue = centerOnWorld;
                settings.FindProperty("burstOffset").vector2Value = new Vector2(40, -50);
                settings.ApplyModifiedPropertiesWithoutUndo();
                var authored = preview.CaptureFrame(camera);

                preview.ConfigureWorldSize(720);
                var room = preview.CaptureFrame(camera);
                float expected = centerOnWorld ? 360 : authored.Sphere.x;
                Assert.That(room.Sphere, Is.EqualTo(new Vector4(expected, authored.Sphere.y, expected, authored.Sphere.w)));
                Assert.That(room.Burst, Is.EqualTo(new Vector4(360, 360, authored.Burst.z, authored.Burst.w)));
                Assert.That(room.Stars, Is.EqualTo(authored.Stars));
                Assert.That(room.WorldSize, Is.EqualTo(720f));

                preview.ConfigureWorldSize(float.NaN);
                preview.ConfigureWorldSize(-1);
                Assert.That(preview.CaptureFrame(camera).Sphere, Is.EqualTo(room.Sphere));
                Assert.That(preview.CaptureFrame(camera).Burst, Is.EqualTo(room.Burst));
                Assert.That(preview.CaptureFrame(camera).WorldSize, Is.EqualTo(room.WorldSize));
                preview.ConfigureWorldSize(1680);
                Assert.That(preview.CaptureFrame(camera).Sphere, Is.EqualTo(authored.Sphere));
            }
            finally
            {
                Object.DestroyImmediate(owner);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OpeningAndBattlefieldUseTheSameLightOriginAtEveryMapSize(bool orthographic)
        {
            var owner = new GameObject("MapTest fixed burst center");
            try
            {
                var preview = owner.AddComponent<MapTestSpacePreview>();
                var camera = owner.GetComponent<WorldCamera>();
                camera.orthographic = orthographic;
                owner.transform.SetPositionAndRotation(new Vector3(110, 160, 230), Quaternion.Euler(67, 18, 0));
                var data = AssetDatabase.LoadAssetAtPath<TextAsset>("Packages/com.elementallegion.shared/Data/gamedata.json");
                var rules = new GameRules(new GameDataDocument(data.text));
                foreach (float size in Enumerable.Range(2, rules.MaxPlayers - 1).Select(players => rules.ForRoom(players).MapSize).Append(rules.MapSize))
                {
                    preview.ConfigureWorldSize(size);
                    preview.SetOpeningSeconds(6.5f);
                    var origin = preview.OpeningOrigin;
                    var opening = preview.CaptureFrame(camera);
                    Assert.That(origin.x, Is.EqualTo(size * .5f));
                    Assert.That(origin.z, Is.EqualTo(size * .5f));
                    Assert.That(opening.Burst, Is.EqualTo(new Vector4(origin.x, origin.z, origin.y, opening.Burst.w)));

                    preview.SetOpeningSeconds(null);
                    owner.transform.position += new Vector3(17, 0, -18);
                    var battlefield = preview.CaptureFrame(camera);
                    Assert.That(battlefield.Burst, Is.EqualTo(opening.Burst));
                    Assert.That(battlefield.WorldSize, Is.EqualTo(size));
                }
            }
            finally { Object.DestroyImmediate(owner); }
        }

        [Test]
        public void LegacyBurstImageStaysInsideBothMapEdgesAtEveryMapSize()
        {
            var scene = EditorSceneManager.OpenPreviewScene("Assets/_Project/Scenes/Legion.unity");
            Material legacy = null;
            try
            {
                var preview = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<MapTestSpacePreview>()).Single();
                legacy = UseLegacyBurstImage(preview);
                var rig = preview.GetComponent<LegionCamera>();
                var view = rig.View;
                view.aspect = 16f / 9f;
                var data = AssetDatabase.LoadAssetAtPath<TextAsset>("Packages/com.elementallegion.shared/Data/gamedata.json");
                var rules = new GameRules(new GameDataDocument(data.text));
                var ground = new Plane(Vector3.up, Vector3.zero);
                foreach (var map in Enumerable.Range(2, rules.MaxPlayers - 1).Select(players => rules.ForRoom(players)).Append(rules))
                {
                    float size = map.MapSize;
                    float center = size * .5f;
                    rig.ConfigureVision(map);
                    preview.ConfigureWorldSize(size);
                    var start = new System.Numerics.Vector2(center, center);
                    rig.Follow(start, start);

                    foreach (float edge in new[] { 0, size })
                    {
                        rig.Inspect(new System.Numerics.Vector2(center, edge));
                        rig.UpdateCamera(10f);
                        var frame = preview.CaptureFrame(view);
                        var offset = frame.BurstImageOffset;
                        Vector3 image = preview.OpeningOrigin + new Vector3(offset.x, 0, offset.y);
                        Vector3 screen = view.WorldToViewportPoint(image);
                        Assert.That(screen.y, Is.InRange(.15f, .85f), $"맵 {size}m, 가장자리 {edge}m");
                        Assert.That(screen.z, Is.GreaterThan(0));
                        Ray ray = view.ViewportPointToRay(screen);
                        Assert.That(ground.Raycast(ray, out float distance), Is.True);
                        Assert.That(ray.GetPoint(distance).z, Is.InRange(.1f, size - .1f));
                    }
                }
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
                Object.DestroyImmediate(legacy);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void MovingSquadCameraKeepsTheLegacyBurstImageOnItsIntendedScreenPath(bool orthographic)
        {
            var scene = EditorSceneManager.OpenPreviewScene("Assets/_Project/Scenes/Legion.unity");
            Material legacy = null;
            try
            {
                var preview = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<MapTestSpacePreview>()).Single();
                legacy = UseLegacyBurstImage(preview);
                var rig = preview.GetComponent<LegionCamera>();
                var view = rig.View;
                view.aspect = 16f / 9f;
                view.orthographic = orthographic;
                var data = AssetDatabase.LoadAssetAtPath<TextAsset>("Packages/com.elementallegion.shared/Data/gamedata.json");
                var rules = new GameRules(new GameDataDocument(data.text));
                var ground = new Plane(Vector3.up, Vector3.zero);
                float framing = new SerializedObject(preview).FindProperty("burstFraming").floatValue;
                foreach (var map in new[] { rules.ForRoom(2), rules })
                {
                    rig.ConfigureVision(map);
                    preview.ConfigureWorldSize(map.MapSize);
                    var origin = preview.OpeningOrigin;
                    var center = new Vector3(origin.x, 0, origin.z);
                    for (int step = 0; step < 120; step++)
                    {
                        var follow = new System.Numerics.Vector2(center.x + step * .065f, center.z + step * .095f);
                        rig.SnapFollow(follow, follow);
                        var axis = new Ray(view.transform.position, view.transform.forward);
                        Assert.That(ground.Raycast(axis, out float distance), Is.True);
                        float inset = MapTestSpacePreview.ReadViewSize(view) * Mathf.Min(1f, view.aspect) * framing / map.MapSize;
                        Vector3 expected = view.WorldToViewportPoint(Vector3.Lerp(axis.GetPoint(distance), center, inset));
                        Vector2 offset = preview.CaptureFrame(view).BurstImageOffset;
                        Vector3 actual = view.WorldToViewportPoint(origin + new Vector3(offset.x, 0, offset.y));
                        Assert.That(Mathf.Abs(actual.x - expected.x), Is.LessThan(.000025f), $"맵 {map.MapSize}m 이동 프레임 {step}");
                        Assert.That(Mathf.Abs(actual.y - expected.y), Is.LessThan(.000025f), $"맵 {map.MapSize}m 이동 프레임 {step}");
                    }
                }
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
                Object.DestroyImmediate(legacy);
            }
        }

        private static Material UseLegacyBurstImage(MapTestSpacePreview preview)
        {
            var legacy = new Material(preview.SpaceMaterial);
            legacy.DisableKeyword("_LEGION_BURST_CROSS_PARTICLES");
            var settings = new SerializedObject(preview);
            settings.FindProperty("spaceMaterial").objectReferenceValue = legacy;
            settings.ApplyModifiedPropertiesWithoutUndo();
            return legacy;
        }

        [Test]
        public void ProceduralLegionBurstStaysAtOneWorldPointWhileTheCameraMoves()
        {
            var scene = EditorSceneManager.OpenPreviewScene("Assets/_Project/Scenes/Legion.unity");
            try
            {
                var preview = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<MapTestSpacePreview>()).Single();
                Assert.That(preview.SpaceMaterial.IsKeywordEnabled("_LEGION_BURST_CROSS_PARTICLES"), Is.True);
                var rig = preview.GetComponent<LegionCamera>();
                rig.View.aspect = 16f / 9f;
                var data = AssetDatabase.LoadAssetAtPath<TextAsset>("Packages/com.elementallegion.shared/Data/gamedata.json");
                var rules = new GameRules(new GameDataDocument(data.text));
                rig.ConfigureVision(rules);
                preview.ConfigureWorldSize(rules.MapSize);
                Vector3 battle = preview.BattleBurstOrigin;
                Assert.That(battle.x, Is.EqualTo(rules.MapSize * .5f));
                Assert.That(battle.y, Is.LessThan(preview.OpeningOrigin.y));

                // 이동·확대와 관계없이 발광점과 돌·행성을 비추는 광원이 같은 월드 위치에 있다.
                foreach (var focus in new[] { new System.Numerics.Vector2(battle.x, 200f), new System.Numerics.Vector2(battle.x + 145f, 900f) })
                {
                    rig.SnapFollow(focus, focus);
                    for (int zoom = 0; zoom < 2; zoom++)
                    {
                        if (zoom == 1) { rig.ZoomByWheel(1); rig.UpdateCamera(1f); }
                        var frame = preview.CaptureFrame(rig.View);
                        Assert.That(new Vector3(frame.Burst.x, frame.Burst.z, frame.Burst.y), Is.EqualTo(battle));
                        Assert.That(frame.BurstImageOffset, Is.EqualTo(Vector2.zero));
                    }
                }
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ProceduralBurstRemainsVisibleOnBothWorldEdges(bool smallRoom)
        {
            var scene = EditorSceneManager.OpenPreviewScene("Assets/_Project/Scenes/Legion.unity");
            try
            {
                var preview = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<MapTestSpacePreview>()).Single();
                var rig = preview.GetComponent<LegionCamera>();
                rig.View.aspect = 16f / 9f;
                var data = AssetDatabase.LoadAssetAtPath<TextAsset>("Packages/com.elementallegion.shared/Data/gamedata.json");
                var rules = new GameRules(new GameDataDocument(data.text));
                if (smallRoom) rules = rules.ForRoom(2);
                rig.ConfigureVision(rules);
                preview.ConfigureWorldSize(rules.MapSize);
                Vector3 origin = preview.BattleBurstOrigin;
                var ground = new Plane(Vector3.up, Vector3.zero);
                var home = new System.Numerics.Vector2(origin.x, rules.MapSize * .5f);
                rig.SnapFollow(home, home);
                foreach (float z in new[] { 0f, rules.MapSize })
                {
                    rig.Inspect(new System.Numerics.Vector2(origin.x, z));
                    rig.UpdateCamera(10f);
                    var frame = preview.CaptureFrame(rig.View);
                    Assert.That(new Vector3(frame.Burst.x, frame.Burst.z, frame.Burst.y), Is.EqualTo(origin));
                    Vector3 screen = rig.View.WorldToViewportPoint(origin);
                    Assert.That(screen.z, Is.GreaterThan(0f));
                    Assert.That(screen.x, Is.InRange(.1f, .9f), $"맵 {rules.MapSize}m, 가장자리 {z}m");
                    Assert.That(screen.y, Is.InRange(.15f, .85f), $"맵 {rules.MapSize}m, 가장자리 {z}m");
                    // 맵 밖은 어둡게 그려지므로 시선이 이동면의 맵 안쪽을 지나야 밝게 보인다.
                    Ray sight = rig.View.ViewportPointToRay(screen);
                    Assert.That(ground.Raycast(sight, out float distance), Is.True);
                    Vector3 hit = sight.GetPoint(distance);
                    Assert.That(hit.z, Is.InRange(.01f, rules.MapSize - .01f));
                }
                preview.SetOpeningSeconds(4f, 0f);
                var opening = preview.CaptureFrame(rig.View);
                Vector3 openingOrigin = preview.OpeningOrigin;
                Assert.That(new Vector3(opening.Burst.x, opening.Burst.z, opening.Burst.y), Is.EqualTo(openingOrigin));
                Assert.That(opening.BurstImageOffset, Is.EqualTo(Vector2.zero));
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [Test]
        public void BurstAndDustRecoverThePreOpeningBrightness()
        {
            var owner = new GameObject("MapTest settled burst light");
            try
            {
                var preview = owner.AddComponent<MapTestSpacePreview>();
                var camera = owner.GetComponent<WorldCamera>();
                Vector4 before = preview.CaptureFrame(camera).Opening;
                var settings = new SerializedObject(preview);
                settings.FindProperty("openingLight").animationCurveValue = new AnimationCurve(
                    new Keyframe(0, 0), new Keyframe(.81f, 4.6f), new Keyframe(5.8f, .55f));
                settings.ApplyModifiedPropertiesWithoutUndo();

                preview.SetOpeningSeconds(.81f);
                Assert.That(preview.CaptureFrame(camera).Opening.y, Is.GreaterThan(before.y));
                preview.SetOpeningSeconds(6);
                Assert.That(preview.CaptureFrame(camera).Opening.y, Is.EqualTo(before.y));
                preview.SetOpeningSeconds(null);
                var after = preview.CaptureFrame(camera).Opening;
                Assert.That(after.x, Is.GreaterThanOrEqualTo(10));
                Assert.That(after.y, Is.EqualTo(before.y));
            }
            finally { Object.DestroyImmediate(owner); }
        }

        [Test]
        public void PerspectiveZoomMovesTheCameraAlongTheViewAxis()
        {
            var owner = new GameObject("MapTest zoom depth");
            try
            {
                var camera = owner.AddComponent<WorldCamera>();
                camera.orthographic = false;
                camera.fieldOfView = 55;
                var focus = new Vector3(840, 0, 840);
                var rotation = Quaternion.Euler(79, 0, 0);
                owner.transform.SetPositionAndRotation(focus - rotation * Vector3.forward * 1450, rotation);
                var initial = owner.transform.position;
                float viewSize = MapTestSpacePreview.ReadViewSize(camera);
                float targetSize = viewSize * .6f;

                MapTestSpacePreview.ApplyViewSize(camera, targetSize);

                Assert.That(camera.fieldOfView, Is.EqualTo(55));
                Assert.That(MapTestSpacePreview.ReadViewSize(camera), Is.EqualTo(targetSize).Within(.001f));
                Assert.That(Vector3.Distance(owner.transform.position, initial), Is.GreaterThan(500));
                var screenFocus = camera.WorldToViewportPoint(focus);
                Assert.That(screenFocus.x, Is.EqualTo(.5f).Within(.001f));
                Assert.That(screenFocus.y, Is.EqualTo(.5f).Within(.001f));
            }
            finally
            {
                Object.DestroyImmediate(owner);
            }
        }
    }
}

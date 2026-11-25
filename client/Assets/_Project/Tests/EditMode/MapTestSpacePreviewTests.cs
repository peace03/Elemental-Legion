using System.Linq;
using ElementalLegion.Client.Legion;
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
                Assert.That(preview.SpaceMaterial.passCount, Is.EqualTo(2));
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

        [TestCase("PC_Renderer"), TestCase("Mobile_Renderer")]
        public void UrpRendererDataEnablesThePreviewFeature(string asset)
        {
            var renderer = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(
                $"Assets/_Project/Settings/Rendering/{asset}.asset");
            Assert.That(renderer, Is.Not.Null);
            Assert.That(renderer.rendererFeatures.OfType<MapTestSpaceRendererFeature>().Single().isActive, Is.True);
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
        public void WorldSizeMovesOnlyTheOptedInBackgroundCenter(bool centerOnWorld)
        {
            var owner = new GameObject("MapTest world center");
            try
            {
                var preview = owner.AddComponent<MapTestSpacePreview>();
                var camera = owner.GetComponent<WorldCamera>();
                camera.orthographic = false;
                var settings = new SerializedObject(preview);
                settings.FindProperty("centerOnWorld").boolValue = centerOnWorld;
                settings.ApplyModifiedPropertiesWithoutUndo();
                var authored = preview.CaptureFrame(camera);

                preview.ConfigureWorldSize(720);
                var room = preview.CaptureFrame(camera);
                float expected = centerOnWorld ? 360 : authored.Sphere.x;
                Assert.That(room.Sphere, Is.EqualTo(new Vector4(expected, authored.Sphere.y, expected, authored.Sphere.w)));
                Assert.That(room.Burst, Is.EqualTo(new Vector4(expected, expected, authored.Burst.z, authored.Burst.w)));
                Assert.That(room.Stars, Is.EqualTo(authored.Stars));

                preview.ConfigureWorldSize(float.NaN);
                preview.ConfigureWorldSize(-1);
                Assert.That(preview.CaptureFrame(camera).Sphere, Is.EqualTo(room.Sphere));
                preview.ConfigureWorldSize(1680);
                Assert.That(preview.CaptureFrame(camera).Sphere, Is.EqualTo(authored.Sphere));
            }
            finally
            {
                Object.DestroyImmediate(owner);
            }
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

using ElementalLegion.Client.Legion;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace ElementalLegion.Client.Tests
{
    public sealed class MapTestGroundTests
    {
        private const int MapSize = 1680;

        private static Texture2D ReadMapHeight()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Scenes/Preview/MapTestBasalt.mat");
            Assert.That(material, Is.Not.Null);
            var height = material.GetTexture("_HeightMap") as Texture2D;
            Assert.That(height, Is.Not.Null);
            Assert.That(height.format, Is.EqualTo(TextureFormat.R16));
            Assert.That(height.isReadable, Is.True);
            Assert.That(height.width, Is.EqualTo(MapSize + 1));
            Assert.That(height.height, Is.EqualTo(MapSize + 1));
            return height;
        }

        [Test]
        public void LavaBounceIsPublishedOnlyWhileMapTestTerrainIsEnabled()
        {
            int bounceId = Shader.PropertyToID("_LavaBounce");
            Vector4 previous = Shader.GetGlobalVector(bounceId);
            var surface = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Scenes/Preview/MapTestBasalt.mat");
            var tile = new Mesh();
            var owner = new GameObject("MapTest lava bounce");
            owner.SetActive(false);
            try
            {
                var terrain = owner.AddComponent<MapTestTerrain>();
                var serialized = new SerializedObject(terrain);
                serialized.FindProperty("tile").objectReferenceValue = tile;
                serialized.FindProperty("surface").objectReferenceValue = surface;
                serialized.ApplyModifiedPropertiesWithoutUndo();

                owner.SetActive(true);
                Assert.That(Shader.GetGlobalVector(bounceId).x, Is.GreaterThan(0));
                Assert.That(Shader.GetGlobalTexture("_LavaHeatMap"), Is.SameAs(surface.GetTexture("_FlowField")));
                Assert.That(Shader.GetGlobalTexture("_LavaGroundMap"), Is.SameAs(surface.GetTexture("_HeightMap")));

                // 다른 씬의 시설·유닛이 MapTest의 용암 지도를 읽지 않아야 한다.
                owner.SetActive(false);
                Assert.That(Shader.GetGlobalVector(bounceId).x, Is.EqualTo(0));
            }
            finally
            {
                Object.DestroyImmediate(owner);
                Object.DestroyImmediate(tile);
                Shader.SetGlobalVector(bounceId, previous);
            }
        }

        [Test]
        public void EntireHeightFieldIsVisibleFromTheGameplayCamera()
        {
            Texture2D height = ReadMapHeight();
            var samples = height.GetPixelData<ushort>(0);
            // 카메라 방향으로 투영한 깊이는 z + 높이 × 25/48이다. 한 열에서 이 값이 줄면 앞 지면이 뒤를 가린다.
            for (int z = 0; z < MapSize; z++)
            for (int x = 0; x <= MapSize; x++)
            {
                int i = z * height.width + x;
                double deltaHeight = (samples[i + height.width] - samples[i]) * (9.0 / ushort.MaxValue);
                if (1 + deltaHeight * 25 / 48 <= 0)
                    Assert.Fail($"X={x}, Z={z}에서 바로 뒤 지면을 클릭할 수 없습니다.");
            }
        }

        [Test]
        public void PointerDistinguishesBothSidesOfTheLowestNorthernEdge()
        {
            Texture2D height = ReadMapHeight();
            var samples = height.GetPixelData<ushort>(0);
            int north = MapSize * height.width;
            int x = 1;
            for (int candidate = 2; candidate < MapSize; candidate++)
            {
                if (samples[north + candidate] < samples[north + x])
                    x = candidate;
            }

            var owner = new GameObject("MapTest northern boundary");
            try
            {
                var visuals = owner.AddComponent<ElementalVisuals>();
                visuals.SetPreviewGround(owner, height, new Rect(0, 0, MapSize, MapSize), -4, 5,
                    hasSurroundingPlane: false);
                var direction = new Vector3(0, -48, 25).normalized;
                var edge = new Vector3(x, visuals.GroundHeight(x, MapSize), MapSize);
                var inside = new Vector3(x, visuals.GroundHeight(x, MapSize - .02f), MapSize - .02f);
                var outside = edge + Vector3.forward * .02f;
                foreach (Vector3 target in new[] { edge, inside })
                {
                    Assert.That(visuals.TryProjectGround(new Ray(target - direction * 50, direction), out var hit), Is.True);
                    Assert.That(hit.z, Is.LessThanOrEqualTo(MapSize));
                    Assert.That(Vector3.Distance(hit, target), Is.LessThan(.001f));
                }
                Assert.That(visuals.TryProjectGround(new Ray(outside - direction * 50, direction), out _), Is.False);
            }
            finally
            {
                Object.DestroyImmediate(owner);
            }
        }

        [Test]
        public void CameraScreenRoundTripKeepsEastAndWestMapEdgesClickable()
        {
            var owner = new GameObject("MapTest east and west edges");
            try
            {
                var visuals = owner.AddComponent<ElementalVisuals>();
                visuals.SetPreviewGround(owner, ReadMapHeight(), new Rect(0, 0, MapSize, MapSize), -4, 5,
                    hasSurroundingPlane: false);
                var camera = owner.AddComponent<UnityEngine.Camera>();
                camera.enabled = false;
                camera.orthographic = true;
                camera.orthographicSize = 30;
                camera.pixelRect = new Rect(0, 0, 1920, 1080);
                camera.aspect = 16f / 9;
                var offset = new Vector3(0, 48, -25);
                camera.transform.rotation = Quaternion.LookRotation(-offset, Vector3.up);
                foreach (int x in new[] { 0, MapSize })
                {
                    var edge = new Vector3(x, visuals.GroundHeight(x, 28.25f), 28.25f);
                    camera.transform.position = offset + new Vector3(x == 0 ? 28 : MapSize - 28, 0, 28);
                    var ray = camera.ScreenPointToRay(camera.WorldToScreenPoint(edge));
                    Assert.That(visuals.TryProjectGround(ray, out var hit), Is.True);
                    Assert.That(hit.x, Is.InRange(0f, (float)MapSize));
                    Assert.That(Vector3.Distance(hit, edge), Is.LessThan(.001f));
                    var outside = edge + Vector3.right * (x == 0 ? -.02f : .02f);
                    Assert.That(visuals.TryProjectGround(camera.ScreenPointToRay(camera.WorldToScreenPoint(outside)), out _),
                        Is.False);
                }
            }
            finally
            {
                Object.DestroyImmediate(owner);
            }
        }
    }
}

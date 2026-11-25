using System;
using System.Linq;
using ElementalLegion.Client.Legion;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Sim;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ElementalLegion.Client.Tests
{
    /// <summary>전장 표시의 맵 경계·중복 초기화·정리 후 상태 보존을 확인한다.</summary>
    public sealed class BattlefieldPresentationTests
    {
        private GameObject root;
        private GameObject cameraRoot;
        private Material material;
        private BattlefieldPresentation presentation;
        private UnityEngine.Camera camera;

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("Battlefield test");
            cameraRoot = new GameObject("Battlefield camera test", typeof(UnityEngine.Camera));
            camera = cameraRoot.GetComponent<UnityEngine.Camera>();
            presentation = root.AddComponent<BattlefieldPresentation>();
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            var serialized = new SerializedObject(presentation);
            serialized.FindProperty("groundMaterial").objectReferenceValue = material;
            serialized.FindProperty("rockMaterial").objectReferenceValue = material;
            serialized.FindProperty("buriedRockMaterial").objectReferenceValue = material;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(cameraRoot);
            Object.DestroyImmediate(material);
        }

        [Test]
        public void GroundCoversAuthoritativeMapAndRemainsBelowMarkers()
        {
            presentation.Initialize(camera, 240);
            Mesh mesh = root.GetComponentsInChildren<MeshFilter>().Single(filter => filter.name == "Basalt ground").sharedMesh;
            Assert.That(mesh.bounds.min.x, Is.EqualTo(0).Within(.0001));
            Assert.That(mesh.bounds.min.z, Is.EqualTo(0).Within(.0001));
            Assert.That(mesh.bounds.max.x, Is.EqualTo(240).Within(.0001));
            Assert.That(mesh.bounds.max.z, Is.EqualTo(240).Within(.0001));
            foreach (Vector3 point in mesh.vertices)
            {
                Assert.That(float.IsFinite(point.sqrMagnitude), Is.True, "유한하지 않은 정점: " + point);
                Assert.That(point.y, Is.EqualTo(0), "평지에서 높이가 달라진 정점: " + point);
            }
            Assert.That(mesh.bounds.size.y, Is.Zero);
            Mesh border = root.GetComponentsInChildren<MeshFilter>().Single(filter => filter.name == "Border basalt").sharedMesh;
            foreach (Vector3 point in border.vertices)
                Assert.That(point.x < 0 || point.x > 240 || point.z < 0 || point.z > 240, Is.True, "장식 암석이 플레이 영역을 침범합니다.");
            Assert.That(root.GetComponentsInChildren<Collider>(), Is.Empty);
        }

        [Test]
        public void ReinitializeReusesSameMapAndReleasePreservesBorrowedState()
        {
            camera.backgroundColor = Color.magenta;
            Color ambient = RenderSettings.ambientLight;
            presentation.Initialize(camera, 240);
            var originalMesh = root.GetComponentsInChildren<MeshFilter>()[0].sharedMesh;
            presentation.Initialize(camera, 240);
            Assert.That(root.GetComponentsInChildren<MeshFilter>(), Has.Length.EqualTo(2));
            Assert.That(root.GetComponentsInChildren<MeshFilter>()[0].sharedMesh, Is.SameAs(originalMesh));
            presentation.Initialize(camera, 480);
            Assert.That(root.GetComponentsInChildren<MeshFilter>(), Has.Length.EqualTo(2));
            Assert.That(originalMesh == null, Is.True);
            presentation.Release();
            presentation.Release();
            Assert.That(root.transform.childCount, Is.Zero);
            Assert.That(camera.backgroundColor, Is.EqualTo(Color.magenta));
            Assert.That(RenderSettings.ambientLight, Is.EqualTo(ambient));
            Assert.That(material != null, Is.True);
        }

        [Test]
        public void MapLayoutUsesPrefabVolcanicSurfaceOnTheSameGroundMeshShape()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/LegionClient.prefab");
            var prefabSettings = new SerializedObject(prefab.GetComponent<BattlefieldPresentation>());
            var volcanic = prefabSettings.FindProperty("volcanicGroundMaterial").objectReferenceValue as Material;
            Assert.That(volcanic, Is.Not.Null);
            Assert.That(prefabSettings.FindProperty("buriedRockMaterial").objectReferenceValue,
                Is.SameAs(AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Materials/VolcanicBank.mat")));
            Assert.That(volcanic.GetFloat("_VolcanicSurface"), Is.GreaterThan(0));
            var settings = new SerializedObject(presentation);
            settings.FindProperty("volcanicGroundMaterial").objectReferenceValue = volcanic;
            settings.ApplyModifiedPropertiesWithoutUndo();

            var definition = AssetDatabase.LoadAssetAtPath<TextAsset>("Packages/com.elementallegion.shared/Data/gamedata.json");
            var rules = new GameRules(new GameDataDocument(definition.text)).ForRoom(2);
            presentation.Initialize(camera, rules.MapSize);
            var baseline = root.transform.Find("Battlefield presentation/Basalt ground");
            Assert.That(baseline.GetComponent<MeshRenderer>().sharedMaterial, Is.SameAs(material));
            Vector3[] baselineVertices = baseline.GetComponent<MeshFilter>().sharedMesh.vertices;

            presentation.Initialize(camera, rules.MapSize, WorldMapLayout.Create(rules));
            var surface = root.transform.Find("Battlefield presentation/Basalt ground");
            Assert.That(surface.GetComponent<MeshRenderer>().sharedMaterial, Is.SameAs(volcanic));
            Assert.That(surface.GetComponent<MeshFilter>().sharedMesh.vertices, Is.EqualTo(baselineVertices));
            Assert.That(root.transform.Find("Battlefield presentation/Basalt ridges"), Is.Null);
        }

        [Test]
        public void BuriedFragmentsAreLowCombinedNonblockingAndReleasedWithTheMap()
        {
            var settings = new SerializedObject(presentation);
            settings.FindProperty("volcanicGroundMaterial").objectReferenceValue = material;
            settings.ApplyModifiedPropertiesWithoutUndo();
            var definition = AssetDatabase.LoadAssetAtPath<TextAsset>("Packages/com.elementallegion.shared/Data/gamedata.json");
            var rules = new GameRules(new GameDataDocument(definition.text)).ForRoom(2);
            WorldMapLayout layout = WorldMapLayout.Create(rules);
            presentation.Initialize(camera, rules.MapSize, layout);
            var surface = root.transform.Find("Battlefield presentation/Buried basalt fragments");
            Assert.That(surface, Is.Not.Null);
            Mesh shards = surface.GetComponent<MeshFilter>().sharedMesh;
            Assert.That(shards.vertexCount, Is.GreaterThan(0));
            Assert.That(root.GetComponentsInChildren<Collider>(), Is.Empty);
            foreach (Vector3 vertex in shards.vertices)
            {
                Assert.That(float.IsFinite(vertex.sqrMagnitude), Is.True);
                Assert.That(vertex.x, Is.InRange(0, rules.MapSize));
                Assert.That(vertex.z, Is.InRange(0, rules.MapSize));
                Assert.That(vertex.y, Is.InRange(-.036f, .2f));
                foreach (SettlementSite site in layout.SettlementSites)
                    Assert.That(Vector2.Distance(new Vector2(vertex.x, vertex.z),
                        new Vector2(site.Position.X, site.Position.Y)), Is.GreaterThan(19));
            }
            Vector3[] points = shards.vertices;
            presentation.Initialize(camera, rules.MapSize, layout);
            Assert.That(surface.GetComponent<MeshFilter>().sharedMesh, Is.SameAs(shards));
            presentation.Release();
            Assert.That(shards == null, Is.True);
            presentation.Initialize(camera, rules.MapSize, layout);
            var repeated = root.transform.Find("Battlefield presentation/Buried basalt fragments").GetComponent<MeshFilter>().sharedMesh;
            Assert.That(repeated.vertices, Is.EqualTo(points));
        }

        [Test]
        public void InvalidMapDoesNotDestroyExistingPresentation()
        {
            presentation.Initialize(camera, 240);
            Assert.Throws<ArgumentOutOfRangeException>(() => presentation.Initialize(camera, float.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => presentation.Initialize(camera, 0));
            Assert.That(root.GetComponentsInChildren<MeshFilter>(), Has.Length.EqualTo(2));
        }
    }
}

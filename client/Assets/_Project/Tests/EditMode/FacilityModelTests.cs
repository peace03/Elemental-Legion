using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using ElementalLegion.Client.Editor;
using ElementalLegion.Client.Legion;
using ElementalLegion.Shared.Sim;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ElementalLegion.Client.Tests
{
    /// <summary>실제 제공 메시와 지면·반경, 실행 프리팹의 시설 연결을 확인한다.</summary>
    public sealed class FacilityModelTests
    {
        [Test]
        public void ImportedFacilitiesUseFiveModelsWithGroundedBoundsAndOriginalTextures()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<FacilityModelCatalog>(FacilityModelCatalog.AssetPath);
            Assert.That(catalog, Is.Not.Null);
            Assert.That(catalog.Count, Is.EqualTo(5));
            foreach (BuildingKind kind in new[] { BuildingKind.Base, BuildingKind.NatureForge, BuildingKind.EnergyForge, BuildingKind.Collector, BuildingKind.NatureTower })
            {
                Assert.That(catalog.TryGet(kind, out var model), Is.True, kind.ToString());
                Assert.That(model.Parts, Is.Not.Empty);
                Assert.That(model.HorizontalRadius, Is.GreaterThan(0));
                float minY = float.MaxValue, maxY = float.MinValue, radius = 0;
                foreach (var part in model.Parts)
                {
                    Assert.That(part.Mesh, Is.Not.Null);
                    Assert.That(part.Submesh, Is.InRange(0, part.Mesh.subMeshCount - 1));
                    Assert.That(part.Material.shader.name, Is.EqualTo("ElementalLegion/Facility"));
                    Assert.That(ShaderUtil.ShaderHasError(part.Material.shader), Is.False);
                    Assert.That(part.Material.FindPass("DepthNormals"), Is.GreaterThanOrEqualTo(0));
                    Assert.That(part.Material.FindPass("ShadowCaster"), Is.GreaterThanOrEqualTo(0));
                    Assert.That(part.Material.GetTexture("_BaseMap"), Is.Not.Null);
                    Assert.That(part.Material.GetTexture("_NormalMap"), Is.Not.Null);
                    Assert.That(AssetDatabase.GetAssetPath(part.Mesh), Does.StartWith("Assets/_Project/Art/Facilities/"));
                    foreach (Vector3 vertex in part.Mesh.vertices)
                    {
                        Vector3 point = part.LocalMatrix.MultiplyPoint3x4(vertex);
                        minY = Mathf.Min(minY, point.y); maxY = Mathf.Max(maxY, point.y);
                        radius = Mathf.Max(radius, new Vector2(point.x, point.z).magnitude);
                    }
                }
                Assert.That(minY, Is.EqualTo(0).Within(.0001f), kind.ToString());
                Assert.That(maxY, Is.EqualTo(model.Height).Within(.0001f), kind.ToString());
                Assert.That(radius, Is.EqualTo(model.HorizontalRadius).Within(.0001f), kind.ToString());
            }
            catalog.TryGet(BuildingKind.NatureTower, out var nature);
            catalog.TryGet(BuildingKind.EnergyTower, out var energy);
            Assert.That(energy, Is.SameAs(nature));
            Assert.That(catalog.TryGet(BuildingKind.Dome, out _), Is.False);
        }

        [Test]
        public void RuntimePrefabUsesSuppliedCatalogAndBattlefield()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ClientSceneBuilder.PrefabPath);
            var visuals = prefab.GetComponent<ElementalVisuals>();
            var catalog = new SerializedObject(visuals).FindProperty("facilityModels").objectReferenceValue;
            Assert.That(catalog, Is.SameAs(AssetDatabase.LoadAssetAtPath<FacilityModelCatalog>(FacilityModelCatalog.AssetPath)));
            var battlefield = prefab.GetComponent<BattlefieldPresentation>();
            Assert.That(battlefield, Is.Not.Null);
            Assert.That(battlefield.GroundMaterial, Is.Not.Null);
            Assert.That(new SerializedObject(prefab.GetComponent<LegionPresentation>()).FindProperty("battlefield").objectReferenceValue, Is.SameAs(battlefield));
        }

        [TestCase(0f, 10f)]
        [TestCase(120f, 10f)]
        [TestCase(0f, -10f)]
        [TestCase(120f, -45f)]
        public void FacilityUsesSignedCameraTiltAndKeepsShieldLevel(float heading, float degrees)
        {
            var scene = EditorSceneManager.OpenPreviewScene("Assets/_Project/Scenes/Legion.unity");
            try
            {
                var visuals = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<ElementalVisuals>(true)).Single();
                visuals.TargetCamera.transform.rotation = Quaternion.Euler(60f, heading, 0f);
                var settings = new SerializedObject(visuals);
                settings.FindProperty("baseCameraTilt").floatValue = degrees;
                settings.ApplyModifiedPropertiesWithoutUndo();
                visuals.Initialize();

                Quaternion rotation = visuals.FacilityRotation(BuildingKind.Base);
                Vector3 up = rotation * Vector3.up;
                Vector3 lean = Vector3.ProjectOnPlane(up, Vector3.up).normalized;
                Vector3 towardCamera = Vector3.ProjectOnPlane(-visuals.TargetCamera.transform.forward, Vector3.up).normalized;
                Assert.That(Vector3.Angle(Vector3.up, up), Is.EqualTo(Mathf.Abs(degrees)).Within(.002f));
                Assert.That(Vector3.Distance(lean, towardCamera * Mathf.Sign(degrees)), Is.LessThan(.0001f));

                const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
                Type type = typeof(ElementalVisuals);
                var render = type.GetMethod("RenderBuilding", hidden);
                var properties = (MaterialPropertyBlock)type.GetField("spaceFacilityProperties", hidden).GetValue(visuals);
                Assert.That(properties, Is.Not.Null);
                var position = new System.Numerics.Vector2(310, 310);
                var core = new BuildingView(1, 1, BuildingKind.Base, position, 6, 100, 100, towerElement: -1, ghostEndTick: 0);
                render.Invoke(visuals, new object[] { core, 1, 1.25f });
                Assert.That(properties.GetVector("_FacilityRotation"), Is.EqualTo(new Vector4(rotation.x, rotation.y, rotation.z, rotation.w)));

                var shield = new BuildingView(2, 1, BuildingKind.Dome, position, 12, 100, 100, towerElement: -1, ghostEndTick: 0);
                render.Invoke(visuals, new object[] { shield, 1, 1.25f });
                Assert.That(properties.GetVector("_FacilityRotation"), Is.EqualTo(new Vector4(0f, 0f, 0f, 1f)));
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [Test]
        public void FacilityKindsRenderWithIndependentCameraTilt()
        {
            var scene = EditorSceneManager.OpenPreviewScene(ClientSceneBuilder.ScenePath);
            try
            {
                var visuals = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<ElementalVisuals>(true)).Single();
                visuals.TargetCamera.transform.rotation = Quaternion.Euler(60f, 120f, 0f);
                var settings = new SerializedObject(visuals);
                var angles = new[]
                {
                    (BuildingKind.Base, "baseCameraTilt", 5f), (BuildingKind.NatureForge, "natureForgeCameraTilt", -10f),
                    (BuildingKind.EnergyForge, "energyForgeCameraTilt", 0f), (BuildingKind.Collector, "collectorCameraTilt", 20f),
                    (BuildingKind.NatureTower, "natureTowerCameraTilt", 30f), (BuildingKind.EnergyTower, "energyTowerCameraTilt", -45f)
                };
                foreach (var (_, field, degrees) in angles)
                {
                    var property = settings.FindProperty(field);
                    Assert.That(property, Is.Not.Null, field);
                    property.floatValue = degrees;
                }
                settings.ApplyModifiedPropertiesWithoutUndo();
                visuals.Initialize();

                const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
                Type type = typeof(ElementalVisuals);
                var render = type.GetMethod("RenderBuilding", hidden);
                var properties = (MaterialPropertyBlock)type.GetField("spaceFacilityProperties", hidden).GetValue(visuals);
                Vector3 facing = Vector3.ProjectOnPlane(visuals.TargetCamera.transform.forward, Vector3.up);
                Vector3 axis = Vector3.Cross(facing, Vector3.up).normalized;
                var position = new System.Numerics.Vector2(310, 310);
                foreach (var (kind, _, degrees) in angles.Concat(angles))
                {
                    var building = new BuildingView(1, 1, kind, position, 6, 100, 100, towerElement: -1, ghostEndTick: 0);
                    render.Invoke(visuals, new object[] { building, 1, 1.25f });
                    Vector4 actual = properties.GetVector("_FacilityRotation");
                    Quaternion expected = Quaternion.AngleAxis(degrees, axis);
                    Assert.That(Vector4.Distance(actual, new Vector4(expected.x, expected.y, expected.z, expected.w)),
                        Is.LessThan(.0001f), kind.ToString());
                }
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [TestCase(BuildingKind.NatureTower, "fire", true)]
        [TestCase(BuildingKind.EnergyTower, "dark_matter", true)]
        [TestCase(BuildingKind.NatureTower, "water", false)]
        public void CompletedSpaceTowerFloatsItsSelectedElementAboveTheTiltedCrystal(BuildingKind kind, string elementId, bool imported)
        {
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            var scene = EditorSceneManager.OpenPreviewScene(ClientSceneBuilder.ScenePath);
            try
            {
                var visuals = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<ElementalVisuals>(true)).Single();
                visuals.TargetCamera.transform.rotation = Quaternion.Euler(60f, 110f, 0);
                var settings = new SerializedObject(visuals);
                settings.FindProperty(kind == BuildingKind.NatureTower ? "natureTowerCameraTilt" : "energyTowerCameraTilt").floatValue = 26;
                var models = settings.FindProperty("spaceFacilityModels");
                if (!imported) models.objectReferenceValue = null;
                settings.ApplyModifiedPropertiesWithoutUndo();
                visuals.Initialize();

                var rules = new GameRules(new GameDataDocument(AssetDatabase.LoadAssetAtPath<TextAsset>(
                    "Packages/com.elementallegion.shared/Data/gamedata.json").text));
                int element = rules.ElementIndex(elementId);
                float radius = rules.BuildingRadius(kind);
                var position = new System.Numerics.Vector2(320, 315);
                const int id = 1;
                var ready = new BuildingView(id, 1, kind, position, radius, 100, 100, element, 0);
                var building = new BuildingView(id, 1, kind, position, radius, 25, 100, element, 0, constructionEndTick: 200);
                var ghost = new BuildingView(id, 1, kind, position, radius, 100, 100, element, ghostEndTick: 200);
                var type = typeof(ElementalVisuals);
                var render = type.GetMethod("RenderBuilding", hidden);
                var counts = (int[])type.GetField("counts", hidden).GetValue(visuals);
                var bodies = (Matrix4x4[][])type.GetField("matrices", hidden).GetValue(visuals);
                var profiles = (ElementArtProfile[])type.GetField("profiles", hidden).GetValue(visuals);
                var hover = type.GetMethod("SpaceFacilityVisualY", hidden);
                Vector3 up = visuals.FacilityRotation(kind) * Vector3.up;
                float visualRadius = (float)type.GetMethod("SpaceFacilityVisualRadius", hidden).Invoke(visuals, new object[] { kind, radius });
                float crystalTop = .745f * visualRadius;
                if (imported)
                {
                    var catalog = (FacilityModelCatalog)models.objectReferenceValue;
                    Assert.That(catalog.TryGet(kind, out var model), Is.True);
                    crystalTop = Mathf.Min(model.Height * .5f * visualRadius / model.HorizontalRadius, .94f * visualRadius);
                }

                render.Invoke(visuals, new object[] { building, 1, 0f });
                render.Invoke(visuals, new object[] { ghost, 1, 0f });
                Assert.That(counts[element], Is.Zero);

                float Clearance(float seconds, int slot)
                {
                    render.Invoke(visuals, new object[] { ready, 1, seconds });
                    Assert.That(counts[element], Is.EqualTo(slot + 1), "완공된 위성은 지정 원소를 한 개 표시해야 합니다.");
                    Matrix4x4 pose = bodies[element][slot];
                    var center = new Vector3(position.X, (float)hover.Invoke(visuals, new object[] { position.X, position.Y, seconds }), position.Y);
                    Vector3 relative = (Vector3)pose.GetColumn(3) - center;
                    float localHeight = Vector3.Dot(relative, up);
                    Assert.That(Vector3.Distance(relative, up * localHeight), Is.LessThan(.001f));
                    return localHeight + profiles[element].Mesh.bounds.min.y * pose.GetColumn(1).magnitude - crystalTop;
                }

                float highTime = (Mathf.PI * .5f - id * .63f) / 2.6f;
                float high = Clearance(highTime, 0);
                float low = Clearance(highTime + Mathf.PI / 2.6f, 1);
                Assert.That(low, Is.GreaterThan(0));
                Assert.That(high - low, Is.EqualTo(2 * settings.FindProperty("towerElementLift").floatValue).Within(.001f));
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [TestCase(BuildingKind.Base, "PrimordialNucleus", 12000)]
        [TestCase(BuildingKind.NatureForge, "CohesionHearth", 10500)]
        [TestCase(BuildingKind.EnergyForge, "IgnitionHearth", 10000)]
        [TestCase(BuildingKind.Collector, "CollectingApparatus", 12000)]
        [TestCase(BuildingKind.NatureTower, "GuardingSatellite", 14000)]
        [TestCase(BuildingKind.EnergyTower, "GuardingSatellite", 14000)]
        public void SpacePrefabUsesOptimizedTexturedModels(BuildingKind kind, string fileName, int triangles)
        {
            const string folder = "Assets/_Project/Art/Facilities/SpaceModeled/";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ClientSceneBuilder.PrefabPath);
            var visuals = new SerializedObject(prefab.GetComponent<ElementalVisuals>());
            var catalog = visuals.FindProperty("spaceFacilityModels").objectReferenceValue as FacilityModelCatalog;
            Assert.That(catalog, Is.Not.Null);
            Assert.That(AssetDatabase.GetAssetPath(catalog), Is.EqualTo(FacilityModelCatalog.SpaceAssetPath));
            Assert.That(catalog.Count, Is.EqualTo(5));
            Assert.That(catalog.TryGet(BuildingKind.Dome, out _), Is.False);
            Assert.That(catalog.TryGet(kind, out var model), Is.True);
            Assert.That(model.HorizontalRadius, Is.GreaterThan(0));
            Assert.That(model.Height, Is.GreaterThan(0));
            Assert.That(model.Parts, Has.Length.EqualTo(1));
            var part = model.Parts[0];
            Assert.That(AssetDatabase.GetAssetPath(part.Mesh), Is.EqualTo(folder + fileName + ".fbx"));
            Assert.That(part.Mesh.GetIndexCount(part.Submesh), Is.EqualTo(triangles * 3));
            Assert.That(part.Mesh.isReadable, Is.False);
            Assert.That(part.Material.GetFloat("_UseSourceColor"), Is.EqualTo(1f));
            Assert.That(AssetDatabase.GetAssetPath(part.Material.GetTexture("_BaseMap")), Is.EqualTo(folder + fileName + "_BaseColor.png"));
            Assert.That(AssetDatabase.GetAssetPath(part.Material.GetTexture("_NormalMap")), Is.EqualTo(folder + fileName + "_Normal.png"));
            Assert.That(part.Material.GetFloat("_SpaceSurfaceEnabled"), Is.EqualTo(1f));
            Assert.That(part.Material.HasColor("_FacilityBodyColor"), Is.True);
            Assert.That(part.Material.GetColor("_FacilityBodyColor").a, Is.Zero);
            string maskPath = AssetDatabase.GetAssetPath(part.Material.GetTexture("_SpaceSurfaceMask"));
            Assert.That(maskPath, Is.EqualTo(folder + fileName + "_SurfaceMask.png"));
            var maskImporter = (TextureImporter)AssetImporter.GetAtPath(maskPath);
            Assert.That(maskImporter.sRGBTexture, Is.False);
            Assert.That(maskImporter.mipmapEnabled, Is.True);
            Assert.That(maskImporter.alphaSource, Is.EqualTo(TextureImporterAlphaSource.FromInput));
            var accents = visuals.FindProperty("spaceFacilityAccents").objectReferenceValue as Material;
            Assert.That(accents, Is.Not.Null);
            Assert.That(accents.shader.name, Is.EqualTo("ElementalLegion/SpaceFacilityAccents"));
            Assert.That(ShaderUtil.ShaderHasError(accents.shader), Is.False);
        }

        [TestCase("spaceFacilityBody", "SpaceFacility")]
        [TestCase("spaceFacilityShield", "SpaceFacilityShield")]
        [TestCase("spaceFacilityVortex", "SpaceFacilityVortex")]
        public void RuntimePrefabUsesProceduralSpaceFacilityMaterials(string field, string asset)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ClientSceneBuilder.PrefabPath);
            var property = new SerializedObject(prefab.GetComponent<ElementalVisuals>()).FindProperty(field);
            Assert.That(property, Is.Not.Null);
            var material = AssetDatabase.LoadAssetAtPath<Material>($"Assets/_Project/Materials/{asset}.mat");
            Assert.That(material, Is.Not.Null);
            Assert.That(property.objectReferenceValue, Is.SameAs(material));
            Assert.That(ShaderUtil.ShaderHasError(material.shader), Is.False);
            Assert.That(material.HasFloat("_FacilityShapePreview"), Is.True);
            Assert.That(material.GetFloat("_FacilityShapePreview"), Is.Zero);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TowerProjectileStartsAtTheTiltedModelSocket(bool useImportedModel)
        {
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            var root = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ClientSceneBuilder.PrefabPath));
            try
            {
                var visuals = root.GetComponent<ElementalVisuals>();
                var serialized = new SerializedObject(visuals);
                serialized.FindProperty("natureTowerCameraTilt").floatValue = 15f;
                serialized.FindProperty("energyTowerCameraTilt").floatValue = -25f;
                if (!useImportedModel)
                    serialized.FindProperty("facilityModels").objectReferenceValue = null;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                visuals.Initialize();
                var rules = new GameRules(new GameDataDocument(AssetDatabase.LoadAssetAtPath<TextAsset>("Packages/com.elementallegion.shared/Data/gamedata.json").text));
                var frame = (GameplayFrame)Activator.CreateInstance(typeof(GameplayFrame), hidden, null, new object[] { rules }, null);
                var buffer = (BuildingView[])typeof(GameplayFrame).GetField("BuildingBuffer", hidden).GetValue(frame);
                buffer[0] = new BuildingView(73, 1, BuildingKind.EnergyTower, new System.Numerics.Vector2(100), 1.5f);
                typeof(GameplayFrame).GetField("BuildingCount", hidden).SetValue(frame, 1);
                typeof(GameplayFrame).GetProperty("SpatialReady").SetValue(frame, true);
                visuals.Observe(frame);
                var source = new System.Numerics.Vector2(100);
                var target = new System.Numerics.Vector2(103, 100);
                var data = (SimEvent)Activator.CreateInstance(typeof(SimEvent), hidden, null,
                    new object[] { SimEventKind.Attack, 1, 73, 90, target, 1f, 0, 0UL, rules.ElementIndex("lightning"), source, true, 90, ObservedEntityKind.Unit, ObservedEntityKind.Building, ObservedEntityKind.Unit }, null);
                var entry = (NetworkEvent)Activator.CreateInstance(typeof(NetworkEvent), hidden, null, new object[] { 1UL, 1L, data }, null);
                visuals.Play(entry);
                float localHeight;
                if (useImportedModel)
                {
                    var catalog = AssetDatabase.LoadAssetAtPath<FacilityModelCatalog>(FacilityModelCatalog.AssetPath);
                    catalog.TryGet(BuildingKind.EnergyTower, out var model);
                    localHeight = model.Height * 1.5f / model.HorizontalRadius + .35f - .08f;
                }
                else
                {
                    float height = new SerializedObject(visuals).FindProperty("towerHeight").floatValue;
                    localHeight = height * .725f;
                }
                Vector3 expected = new Vector3(100, .08f, 100) + visuals.FacilityRotation(BuildingKind.EnergyTower) * Vector3.up * localHeight;
                bool found = false;
                foreach (object effect in (IEnumerable)typeof(ElementalVisuals).GetField("pool", hidden).GetValue(visuals))
                {
                    Type type = effect.GetType();
                    if (!(bool)type.GetField("Projectile").GetValue(effect)) continue;
                    Vector3 from = (Vector3)type.GetField("From").GetValue(effect);
                    Assert.That(Vector3.Distance(from, expected), Is.LessThan(.001f));
                    found = true;
                }
                Assert.That(found, Is.True);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
    }
}

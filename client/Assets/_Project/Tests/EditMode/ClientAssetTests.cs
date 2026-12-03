using System;
using System.Linq;
using ElementalLegion.Client.Bootstrap;
using ElementalLegion.Client.Editor;
using ElementalLegion.Client.Legion;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;

namespace ElementalLegion.Client.Tests
{
    /// <summary>실제 가져온 공유 자산·입력·프리팹 참조와 빌드 진입점을 검사한다. Play 검증을 대신하지 않는다.</summary>
    public sealed class ClientAssetTests
    {
        [Test]
        public void SharedDataAndMovedInputAreImportedWithOriginalActionIdentity()
        {
            var asset = AssetDatabase.LoadAssetAtPath<TextAsset>("Packages/com.elementallegion.shared/Data/gamedata.json");
            Assert.That(asset, Is.Not.Null);
            Assert.DoesNotThrow(() => new GameRules(new GameDataDocument(asset.text)));
            string inputPath = AssetDatabase.GUIDToAssetPath("052faaac586de48259a63d0c4782560b");
            Assert.That(inputPath, Is.EqualTo("Assets/_Project/Settings/Input/InputSystem_Actions.inputactions"));
            var actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(inputPath);
            Assert.That(actions.FindAction("Player/Move"), Is.Not.Null); Assert.That(actions.FindAction("UI/Click"), Is.Not.Null);
            Assert.That(typeof(ClientBootstrap).Assembly.GetReferencedAssemblies().Any(name => name.Name.StartsWith("UnityEditor", StringComparison.Ordinal)), Is.False);
        }

        [Test]
        public void ClientPrefabHasPersistentRequiredReferencesAndNoMissingScripts()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ClientSceneBuilder.PrefabPath);
            Assert.That(prefab, Is.Not.Null);
            foreach (var transform in prefab.GetComponentsInChildren<Transform>(true))
                Assert.That(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(transform.gameObject), Is.Zero, transform.name);
            var serialized = new SerializedObject(prefab.GetComponent<ClientBootstrap>());
            foreach (string field in new[] { "gameData", "input", "presentation", "legionCamera", "fog" })
                Assert.That(serialized.FindProperty(field).objectReferenceValue, Is.Not.Null, field);
            var module = prefab.GetComponentInChildren<InputSystemUIInputModule>(true);
            Assert.That(module.point, Is.Not.Null); Assert.That(module.point.action, Is.Not.Null); Assert.That(AssetDatabase.Contains(module.point), Is.True);
            Assert.That(module.leftClick.action, Is.Not.Null); Assert.That(module.move.action, Is.Not.Null);
            Assert.That(module.submit.action, Is.Not.Null); Assert.That(module.cancel.action, Is.Not.Null);
            Assert.That(module.point.action.actionMap.name, Is.EqualTo("UI"));
        }

        [Test]
        public void UnitOwnershipRingCarriesHealthWithAnInstancedMaterial()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ClientSceneBuilder.PrefabPath);
            var visuals = prefab.GetComponentInChildren<ElementalVisuals>(true);
            var ring = new SerializedObject(visuals).FindProperty("unitHealthRing").objectReferenceValue as Material;
            Assert.That(ring, Is.Not.Null);
            Assert.That(ring.shader.name, Is.EqualTo("Elemental Legion/Unit Health Ring"));
            Assert.That(ring.shader.isSupported, Is.True);
            Assert.That(ring.enableInstancing, Is.True);
        }

        [Test]
        public void BootstrapIsBuildEntryAndLegionUiFontCoversDataNames()
        {
            const string bootstrapPath = "Assets/_Project/Scenes/Bootstrap.unity";
            Assert.That(EditorBuildSettings.scenes, Is.Not.Empty);
            Assert.That(EditorBuildSettings.scenes[0].path, Is.EqualTo(bootstrapPath));
            Assert.That(EditorBuildSettings.scenes[0].enabled, Is.True);
            Assert.That(AssetDatabase.LoadAssetAtPath<SceneAsset>(bootstrapPath), Is.Not.Null);
            Assert.That(EditorBuildSettings.scenes.Any(scene => scene.path == ClientSceneBuilder.ScenePath && scene.enabled), Is.True);
            Assert.That(AssetDatabase.LoadAssetAtPath<SceneAsset>(ClientSceneBuilder.ScenePath), Is.Not.Null);
            var data = new GameDataDocument(AssetDatabase.LoadAssetAtPath<TextAsset>("Packages/com.elementallegion.shared/Data/gamedata.json").text);
            var rules = new GameRules(data);
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/_Project/Settings/UI/LegionUiSDF.asset");
            Assert.That(font, Is.Not.Null);
            foreach (int element in rules.StartingElements)
                Assert.That(font.HasCharacters((string)data.Root["elements"][element]["displayName"]), Is.True);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ClientSceneBuilder.PrefabPath);
            foreach (var label in prefab.GetComponentsInChildren<TMP_Text>(true)) Assert.That(font.HasCharacters(label.text), Is.True, label.text);
        }

        [Test]
        public void BootstrapReferencesStreamingMenuMusic()
        {
            var scene = EditorSceneManager.OpenPreviewScene("Assets/_Project/Scenes/Bootstrap.unity");
            try
            {
                var flow = scene.GetRootGameObjects().Select(root => root.GetComponent<ClientFlow>())
                    .Single(component => component != null);
                var serialized = new SerializedObject(flow);
                var clip = serialized.FindProperty("menuBackgroundMusic").objectReferenceValue as AudioClip;
                Assert.That(clip, Is.Not.Null);
                Assert.That(AssetDatabase.GetAssetPath(clip), Is.EqualTo("Assets/_Project/Audio/Music/space_menu_bgm.mp3"));
                Assert.That(clip.loadType, Is.EqualTo(AudioClipLoadType.Streaming));
                Assert.That(clip.length, Is.GreaterThan(0f));
                Assert.That(serialized.FindProperty("menuMusicFadeSeconds").floatValue, Is.GreaterThanOrEqualTo(0f));
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        [Test]
        public void MainLegionBindsBothStreamingBattlefieldMusicClips()
        {
            var scene = EditorSceneManager.OpenPreviewScene(ClientSceneBuilder.ScenePath);
            try
            {
                var client = scene.GetRootGameObjects().Single(root => root.GetComponent<ClientBootstrap>() != null);
                var serialized = new SerializedObject(client.GetComponent<ClientBootstrap>());
                foreach ((string field, string file) in new[]
                {
                    ("battlefieldExplorationMusic", "ingame_exploration_bgm.mp3"),
                    ("battlefieldCombatMusic", "ingame_combat_bgm.wav")
                })
                {
                    var property = serialized.FindProperty(field);
                    Assert.That(property, Is.Not.Null, field);
                    var clip = property.objectReferenceValue as AudioClip;
                    Assert.That(clip, Is.Not.Null, field);
                    Assert.That(AssetDatabase.GetAssetPath(clip), Is.EqualTo("Assets/_Project/Audio/Music/" + file));
                    Assert.That(clip.loadType, Is.EqualTo(AudioClipLoadType.Streaming));
                    Assert.That(clip.length, Is.GreaterThan(0));
                }
                var combatClip = (AudioClip)serialized.FindProperty("battlefieldCombatMusic").objectReferenceValue;
                Assert.That(combatClip.samples, Is.EqualTo(76 * combatClip.frequency));
                Assert.That(serialized.FindProperty("combatMusicHoldSeconds").floatValue, Is.EqualTo(5f));
                Assert.That(serialized.FindProperty("battlefieldMusicFadeSeconds").floatValue, Is.EqualTo(1f));
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        [Test]
        public void MainLegionPlaysOnlyNewElementalAttackSounds()
        {
            var scene = EditorSceneManager.OpenPreviewScene(ClientSceneBuilder.ScenePath);
            try
            {
                var client = scene.GetRootGameObjects().Single(root => root.GetComponent<ClientBootstrap>() != null);
                var audio = client.GetComponent<CombatAudio>();
                Assert.That(client.GetComponent<ClientBootstrap>().BattlefieldAudioEnabled, Is.False);
                Assert.That(audio.ElementalAttackSoundsEnabled, Is.True);
                var settings = new SerializedObject(audio);
                var catalog = (VarcoAudioCatalog)settings.FindProperty("elementalAttackCatalog").objectReferenceValue;
                var clips = new SerializedObject(catalog).FindProperty("clips");
                Assert.That(clips.arraySize, Is.EqualTo(20));
                for (int index = 0; index < clips.arraySize; index++)
                {
                    var clip = clips.GetArrayElementAtIndex(index).objectReferenceValue as AudioClip;
                    Assert.That(clip, Is.Not.Null, $"클립 {index}");
                    Assert.That(AssetDatabase.GetAssetPath(clip), Does.StartWith("Assets/_Project/Audio/ElementAttacks/"));
                    Assert.That(clip.channels, Is.EqualTo(1));
                    Assert.That(clip.length, Is.InRange(.139f, .451f));
                }

                audio.Initialize();
                audio.Click();
                audio.DefenseAlert();
                var unit = new ObservedEntityId(ObservedEntityKind.Unit, 4);
                audio.Play(SimEventKind.Attack, Vector3.zero, unit);
                audio.SetMusic("battlefield_exploration_music");
                audio.SetAmbience("nebula_battlefield_background_loop");

                Assert.That(audio.PlayUi("battlefield_entered"), Is.False);
                Assert.That(audio.PlayWorld("unit_took_damage", Vector3.zero, unit), Is.False);
                var sources = client.GetComponentsInChildren<AudioSource>(true);
                Assert.That(sources, Is.Not.Empty);
                Assert.That(sources.All(source => source.clip == null), Is.True);
                Vector3 listener = client.GetComponentInChildren<AudioListener>(true).transform.position;
                Assert.That(audio.PlayElementalAttack("earth_attack_heavy_impact", listener + Vector3.right * 1000f, unit), Is.False);
                Assert.That(audio.PlayElementalAttack("earth_attack_heavy_impact", listener, unit), Is.True);
                var voice = sources.Single(source => source.clip != null);
                Assert.That(voice.clip, Is.SameAs(catalog.Find("earth_attack_heavy_impact")));
                Assert.That(voice.outputAudioMixerGroup.name, Is.EqualTo("SFX"));
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        [Test]
        public void MainLegionRendersSpaceWithItsOwnCameraAndKeepsTheClientPrefabReusable()
        {
            var scene = EditorSceneManager.OpenPreviewScene(ClientSceneBuilder.ScenePath);
            try
            {
                var client = scene.GetRootGameObjects().Single(root => root.GetComponent<ClientBootstrap>() != null);
                var camera = client.GetComponent<ElementalVisuals>().TargetCamera;
                Assert.That(camera.orthographic, Is.False);
                var sky = camera.GetComponent<MapTestSpacePreview>();
                Assert.That(sky, Is.Not.Null);
                var skySettings = new SerializedObject(sky);
                Assert.That(skySettings.FindProperty("centerOnWorld").boolValue, Is.True);
                Assert.That(skySettings.FindProperty("controlCamera").boolValue, Is.False);
                var mapTestSpace = AssetDatabase.LoadAssetAtPath<Material>(
                    "Assets/_Project/Art/MapTestSpace/MapTestSpace.mat");
                Assert.That(mapTestSpace, Is.Not.Null);
                Assert.That(sky.SpaceMaterial, Is.Not.Null);
                Assert.That(sky.SpaceMaterial.parent, Is.SameAs(mapTestSpace));
                const string particleKeyword = "_LEGION_BURST_CROSS_PARTICLES";
                Assert.That(mapTestSpace.IsKeywordEnabled(particleKeyword), Is.False);
                Assert.That(sky.SpaceMaterial.IsKeywordEnabled(particleKeyword), Is.True);
                Assert.That(sky.SpaceMaterial.FindPass("LegionBurstParticles"), Is.GreaterThanOrEqualTo(0));
                Assert.That(sky.SpaceMaterial.GetVector("_BurstParticleSettings").x, Is.GreaterThan(0f));
                Assert.That(sky.SpaceMaterial.GetFloat("_DistantStars"), Is.EqualTo(1f));
                Assert.That(mapTestSpace.GetFloat("_StarIntensity"), Is.EqualTo(1.3f));
                float battlefieldStarIntensity = sky.SpaceMaterial.GetFloat("_StarIntensity");
                Assert.That(battlefieldStarIntensity, Is.EqualTo(2f));

                var beforeOpening = sky.CaptureFrame(camera);
                sky.SetOpeningSeconds(.81f);
                Assert.That(sky.CaptureFrame(camera).Opening.y, Is.GreaterThan(beforeOpening.Opening.y));
                sky.SetOpeningSeconds(null);
                var afterOpening = sky.CaptureFrame(camera);
                Assert.That(afterOpening.Opening.x, Is.GreaterThanOrEqualTo(10f));
                Assert.That(afterOpening.Opening.y, Is.EqualTo(beforeOpening.Opening.y));
                Assert.That(afterOpening.Stars, Is.EqualTo(beforeOpening.Stars));
                Assert.That(sky.SpaceMaterial.GetFloat("_StarIntensity"), Is.EqualTo(battlefieldStarIntensity));

                var presentation = new SerializedObject(client.GetComponent<LegionPresentation>());
                Assert.That(presentation.FindProperty("groundMaterial").objectReferenceValue, Is.Null);
                Assert.That(presentation.FindProperty("battlefield").objectReferenceValue, Is.Null);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ClientSceneBuilder.PrefabPath);
                var prefabCamera = prefab.GetComponent<ElementalVisuals>().TargetCamera;
                Assert.That(prefabCamera.GetComponent<MapTestSpacePreview>(), Is.Null);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        [Test]
        public void MainLegionUsesMapTestBattlefieldBackgroundPlacement()
        {
            const string mapTestPath = "Assets/_Project/Scenes/Preview/MapTest.unity";
            var reference = ReadFrame(mapTestPath);
            var main = ReadFrame(ClientSceneBuilder.ScenePath);
            Assert.That(main.Sphere, Is.EqualTo(reference.Sphere));
            Assert.That(main.Burst, Is.EqualTo(reference.Burst));
            Assert.That(main.Stars, Is.EqualTo(reference.Stars));
            Assert.That(main.FogSteps, Is.EqualTo(reference.FogSteps));

            static MapTestSpacePreview.Frame ReadFrame(string path)
            {
                var scene = EditorSceneManager.OpenPreviewScene(path);
                try
                {
                    var client = scene.GetRootGameObjects().Single(root => root.GetComponent<ClientBootstrap>() != null);
                    var camera = client.GetComponent<ElementalVisuals>().TargetCamera;
                    return camera.GetComponent<MapTestSpacePreview>().CaptureFrame(camera);
                }
                finally
                {
                    EditorSceneManager.ClosePreviewScene(scene);
                }
            }
        }
    }
}

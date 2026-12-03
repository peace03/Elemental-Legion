using System;
using System.Reflection;
using ElementalLegion.Client.Editor;
using ElementalLegion.Client.Legion;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;
using Point = System.Numerics.Vector2;

namespace ElementalLegion.Client.Tests
{
    /// <summary>현재 표시 유닛만 공유 점광원을 사용하고 시야 해제 시 소등하는지 검증한다.</summary>
    public sealed class ElementLocalLightingTests
    {
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        private GameObject root;
        private ElementalVisuals visuals;

        [SetUp]
        public void SetUp()
        {
            root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ClientSceneBuilder.PrefabPath));
            visuals = root.GetComponent<ElementalVisuals>();
            visuals.Initialize();
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(root);

        [Test]
        public void PoolSelectsAtMostSixCurrentlyDisplayedNonGhostEmitters()
        {
            var profiles = Read<ElementArtProfile[]>("profiles");
            int fire = Array.FindIndex(profiles, profile => profile.ElementId == "fire");
            int ice = Array.FindIndex(profiles, profile => profile.ElementId == "ice");
            for (int index = 0; index < 8; index++) Display(index, index + 1, fire, false);
            Display(8, 99, fire, true);
            Display(9, 100, ice, false);
            UpdateLocalLights(10);
            var lights = Read<Light[]>("localLights");
            var sources = Read<ObservedEntityId[]>("localLightSources");
            int active = 0;
            for (int slot = 0; slot < lights.Length; slot++)
            {
                if (lights[slot] == null || !lights[slot].enabled) continue;
                active++;
                var source = sources[slot];
                Assert.That(source.Kind, Is.EqualTo(ObservedEntityKind.Unit));
                Assert.That(source.Id, Is.InRange(1, 8));
                Assert.That(lights[slot].type, Is.EqualTo(LightType.Point));
                Assert.That(lights[slot].shadows, Is.EqualTo(LightShadows.None));
                Assert.That(lights[slot].transform.position, Is.EqualTo(new Vector3(source.Id - 1, Read<float>("bodyHeight"), 0)));
                for (int other = 0; other < slot; other++) Assert.That(sources[other], Is.Not.EqualTo(source));
            }
            Assert.That(active, Is.EqualTo(6));
            UpdateLocalLights(0);
            AssertLightsOff();
        }

        [TestCase("light")]
        [TestCase("fire")]
        [TestCase("lightning")]
        [TestCase("decay")]
        [TestCase("magnetism")]
        [TestCase("life")]
        [TestCase("crystal")]
        [TestCase("water")]
        public void EveryEmittingElementLightsItsSurroundings(string id)
        {
            int element = Array.FindIndex(Read<ElementArtProfile[]>("profiles"), profile => profile.ElementId == id);
            Display(0, 5, element, false);
            UpdateLocalLights(1);
            var light = Array.Find(Read<Light[]>("localLights"), item => item != null && item.enabled);
            Assert.That(light, Is.Not.Null, id);
            // 붕괴는 베이지 알베도가 아니라 우라늄 초록으로 비춰야 한다.
            if (id == "decay") Assert.That(light.color.g, Is.GreaterThan(Mathf.Max(light.color.r, light.color.b) * 2));
        }

        [Test]
        public void ForgetClearAndReinitializationReleaseLightSourcesWithoutDuplicatingPool()
        {
            int fire = Array.FindIndex(Read<ElementArtProfile[]>("profiles"), profile => profile.ElementId == "fire");
            Display(0, 77, fire, false);
            UpdateLocalLights(1);
            visuals.Forget(new ObservedEntityId(ObservedEntityKind.Core, 77));
            Assert.That(Array.Exists(Read<Light[]>("localLights"), light => light != null && light.enabled), Is.True);
            visuals.Forget(new ObservedEntityId(ObservedEntityKind.Unit, 77));
            AssertLightsOff();
            UpdateLocalLights(1);
            visuals.Clear();
            AssertLightsOff();
            Invoke("InitializeLocalLights");
            Invoke("InitializeLocalLights");
            Assert.That(Read<GameObject>("poolRoot").GetComponentsInChildren<Light>(true).Length, Is.EqualTo(6));
            root.SetActive(false);
            root.SetActive(true);
            visuals.Initialize();
            Assert.That(Read<GameObject>("poolRoot").GetComponentsInChildren<Light>(true).Length, Is.EqualTo(6));
            AssertLightsOff();
        }

        // 리플렉션에서 null을 전달하면 값 타입 QuantumPull의 기본값(철수 연출 없음)을 사용한다.
        private void UpdateLocalLights(int displayCount) => Invoke("UpdateLocalLights", displayCount, 1, null);

        private void Display(int index, int id, int element, bool ghost)
        {
            var units = Read<Array>("displayUnits");
            Type type = units.GetType().GetElementType();
            object item = Activator.CreateInstance(type);
            var position = new Point(index, 0);
            type.GetField("Unit", Hidden).SetValue(item, new NetworkUnit(id, 1, element, position, false, 100, 0, false, 0, ghost));
            type.GetField("Position", Hidden).SetValue(item, position);
            units.SetValue(item, index);
        }

        private void AssertLightsOff()
        {
            foreach (var light in Read<Light[]>("localLights")) if (light != null) Assert.That(light.enabled, Is.False);
            foreach (var source in Read<ObservedEntityId[]>("localLightSources")) Assert.That(source, Is.EqualTo(default(ObservedEntityId)));
        }

        private T Read<T>(string field) => (T)typeof(ElementalVisuals).GetField(field, Hidden).GetValue(visuals);
        private void Invoke(string method, params object[] args) => typeof(ElementalVisuals).GetMethod(method, Hidden).Invoke(visuals, args);
    }
}

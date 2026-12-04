using System;
using System.Linq;
using System.Reflection;
using ElementalLegion.Client.Legion;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ElementalLegion.Client.Tests
{
    public sealed class CoreRingTests
    {
        [Test]
        public void RingsAlignOnlyOncePerPeriod()
        {
            const float period = 8;
            for (int step = 0; step < 800; step++)
            {
                float seconds = step * period / 800;
                bool aligned = true;
                for (int ring = 1; ring < ElementalVisuals.CoreRingCount; ring++)
                    aligned &= Mathf.Abs(Mathf.DeltaAngle(ElementalVisuals.CoreRingAngle(seconds, period, 1, 0),
                        ElementalVisuals.CoreRingAngle(seconds, period, 1, ring))) < .5f;
                Assert.That(aligned, Is.EqualTo(step == 0), $"{seconds}초");
            }
            for (int ring = 0; ring < ElementalVisuals.CoreRingCount; ring++)
                Assert.That(Mathf.DeltaAngle(ElementalVisuals.CoreRingAngle(period * 3, period, 1, ring), 0), Is.EqualTo(0).Within(.01f));
        }

        [Test]
        public void PhaseStaysSmoothAfterLongUptimeAndLargeIds()
        {
            const double week = 7 * 24 * 3600, frame = 1.0 / 60;
            ElementalVisuals.CorePhase(week, 10_000_000, 8, 24, out float seconds, out float yaw);
            ElementalVisuals.CorePhase(week + frame, 10_000_000, 8, 24, out float nextSeconds, out float nextYaw);
            Assert.That(Mathf.Repeat(nextSeconds - seconds, 8), Is.EqualTo((float)frame).Within(.0001f));
            Assert.That(Mathf.DeltaAngle(yaw, nextYaw), Is.EqualTo(24 * (float)frame).Within(.001f));
        }

        [Test]
        public void WarningBlinkGetsFaster()
        {
            var hz = new Vector2(1, 6);
            int Switches(float from, float to)
            {
                int count = 0;
                bool last = ElementalVisuals.CoreBlinkOn(from, 10, hz);
                for (float remaining = from; remaining > to; remaining -= .005f)
                {
                    bool on = ElementalVisuals.CoreBlinkOn(remaining, 10, hz);
                    if (on != last) count++;
                    last = on;
                }
                return count;
            }
            Assert.That(Switches(3, 0), Is.GreaterThan(Switches(10, 7) * 2));
        }

        // 묶음 하나(1023개)를 넘는 수와 프로토콜 상한(4096개)에서 예외 없이 모두 제출해야 한다.
        [TestCase(171)]
        [TestCase(1023)]
        [TestCase(1024)]
        [TestCase(GameplayCodec.MaxObjects)]
        public void RendersMoreCoresThanOneInstanceBatch(int count)
        {
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            var rules = new GameRules(new GameDataDocument(AssetDatabase.LoadAssetAtPath<TextAsset>("Packages/com.elementallegion.shared/Data/gamedata.json").text));
            var root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/LegionClient.prefab"));
            try
            {
                var visuals = root.GetComponent<ElementalVisuals>();
                visuals.Initialize();
                var frame = (GameplayFrame)Activator.CreateInstance(typeof(GameplayFrame), hidden, null, new object[] { rules }, null);
                var cores = (CoreView[])typeof(GameplayFrame).GetField("CoreBuffer", hidden).GetValue(frame);
                // 평상시와 만료 경고 핵을 섞는다.
                for (int index = 0; index < count; index++)
                    cores[index] = new CoreView(index + 1, 1, new System.Numerics.Vector2(index % 64, index / 64), index % 2 == 0 ? 100000 : 30);
                typeof(GameplayFrame).GetField("CoreCount", hidden).SetValue(frame, count);

                Assert.DoesNotThrow(() => typeof(ElementalVisuals).GetMethod("RenderCores", hidden).Invoke(visuals, new object[] { frame, 0d }));

                var states = (int[])typeof(ElementalVisuals).GetField("coreStateCounts", hidden).GetValue(visuals);
                Assert.That(states.Sum(), Is.EqualTo(count));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void ClientPrefabShipsCoreAssets()
        {
            const string prefab = "Assets/_Project/Prefabs/LegionClient.prefab";
            var visuals = AssetDatabase.LoadAssetAtPath<GameObject>(prefab).GetComponent<ElementalVisuals>();
            var data = new SerializedObject(visuals);
            foreach (string field in new[] { "coreRingMesh", "coreQuad", "coreRingMaterial", "coreLightMaterial", "coreHaloMaterial" })
                Assert.That(data.FindProperty(field).objectReferenceValue, Is.Not.Null, field);
            // 프리팹 의존성에 있어야 Player 빌드에 셰이더가 포함된다.
            string[] dependencies = AssetDatabase.GetDependencies(prefab);
            foreach (string shader in new[] { "CoreRing", "CoreGlow" })
            {
                string path = $"Assets/_Project/Shaders/{shader}.shader";
                Assert.That(dependencies, Does.Contain(path));
                Assert.That(ShaderUtil.ShaderHasError(AssetDatabase.LoadAssetAtPath<Shader>(path)), Is.False, shader);
            }
        }
    }
}

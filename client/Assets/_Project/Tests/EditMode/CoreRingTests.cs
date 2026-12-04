using System;
using System.Linq;
using System.Reflection;
using ElementalLegion.Client.Legion;
using ElementalLegion.Shared.Data;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using NUnit.Framework;
using UnityEngine.TestTools.Constraints;
using Unity.Collections;
using Unity.Jobs;
using UnityEditor;
using UnityEngine;
using Is = UnityEngine.TestTools.Constraints.Is;
using Object = UnityEngine.Object;

namespace ElementalLegion.Client.Tests
{
    public sealed class CoreRingTests
    {
        // 각도값이 아니라 눈에 보이는 면(법선의 앞뒤 구분 없음)으로 판정한다.
        [Test]
        public void RingsLookParallelOnlyOncePerPeriod()
        {
            const float period = 8, tilt = 32;
            for (int step = 0; step < 1600; step++)
            {
                float seconds = step * period / 1600;
                float spread = 0;
                for (int a = 0; a < ElementalVisuals.CoreRingCount; a++)
                    for (int b = a + 1; b < ElementalVisuals.CoreRingCount; b++)
                    {
                        float angle = Vector3.Angle((Quaternion)CorePoseJob.RingRotation(seconds, period, 1, a, tilt) * Vector3.forward,
                            (Quaternion)CorePoseJob.RingRotation(seconds, period, 1, b, tilt) * Vector3.forward);
                        spread = Mathf.Max(spread, Mathf.Min(angle, 180 - angle));
                    }
                if (step == 0) Assert.That(spread, Is.LessThan(.1f));
                // 정렬 앞뒤 0.5초 밖에서는 반 바퀴 지점을 포함해 크게 어긋나 있어야 한다.
                else if (seconds > .5f && seconds < period - .5f) Assert.That(spread, Is.GreaterThan(45), $"{seconds}초");
            }
        }

        [Test]
        public void PrefabRingsShrinkWithoutOverlapAndClearTheLight()
        {
            var data = new SerializedObject(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/LegionClient.prefab").GetComponent<ElementalVisuals>());
            float outer = data.FindProperty("coreSize").floatValue, inner = data.FindProperty("coreInnerSize").floatValue;
            float line = ((Material)data.FindProperty("coreRingMaterial").objectReferenceValue).GetFloat("_LineRadius");
            for (int ring = 1; ring < ElementalVisuals.CoreRingCount; ring++)
            {
                float gap = (CorePoseJob.RingDiameter(outer, inner, ring - 1) - CorePoseJob.RingDiameter(outer, inner, ring)) / 2;
                Assert.That(gap, Is.GreaterThan(line * 4), "이웃 고리 사이");
            }
            Assert.That(inner, Is.GreaterThan(data.FindProperty("coreLightSize").floatValue), "중심광이 안쪽 고리 안에 들어야 합니다.");
        }

        // 기준값은 Burst로 옮기기 전의 UnityEngine 계산 그대로다.
        [TestCase(0.0)]
        [TestCase(123.4567)]
        [TestCase(7 * 24 * 3600.0)]
        public void BurstJobMatchesTheManagedPose(double time)
        {
            const int count = 64, stride = 100, turns = 1;
            const float outer = 1.45f, inner = .5f, electron = .18f, speed = .55f, tilt = 32, elevation = 45, period = 8, spin = 24;
            double[] rates = { 1, 1.37, .81, 1.19, .67, 1.53 }, starts = { 0, .47, .81, .23, .62, .09 };
            var cores = new NativeArray<CorePoseJob.Core>(count, Allocator.TempJob);
            var rings = new NativeArray<Matrix4x4>(stride * ElementalVisuals.CoreRingCount, Allocator.TempJob);
            var electrons = new NativeArray<Matrix4x4>(rings.Length, Allocator.TempJob);
            try
            {
                for (int i = 0; i < count; i++)
                    cores[i] = new CorePoseJob.Core { Center = new Vector3(i * 3.1f, .85f, 900 - i * 7.7f), Id = i * 156_007 + 1 };
                new CorePoseJob
                {
                    Cores = cores, Rings = rings, Electrons = electrons, Time = time, Stride = stride, RingTurns = turns,
                    OuterSize = outer, InnerSize = inner, ElectronSize = electron, ElectronSpeed = speed, Tilt = tilt,
                    AxisElevation = elevation, AlignSeconds = period, SpinDegrees = spin
                }.Schedule(count, 16).Complete();
                for (int i = 0; i < count; i++)
                {
                    int id = cores[i].Id;
                    Vector3 center = cores[i].Center;
                    float seconds = (float)((time + id * 1.37) % period), yaw = (float)((time * spin + id * 47.0) % 360);
                    for (int ring = 0; ring < ElementalVisuals.CoreRingCount; ring++)
                    {
                        float turn = (float)((time * speed * rates[ring] + starts[ring] + id * .382) % 1);
                        Quaternion rotation = Quaternion.Euler(-elevation, yaw, 0)
                            * (Quaternion.AngleAxis(Mathf.Repeat(seconds / period, 1) * (turns + ring) * 360, Vector3.forward) * Quaternion.AngleAxis(-tilt, Vector3.right))
                            * Quaternion.AngleAxis(turn * 360, Vector3.forward);
                        float diameter = Mathf.Lerp(outer, inner, ring / 5f);
                        Matrix4x4 expectedRing = Matrix4x4.TRS(center, rotation, Vector3.one * diameter);
                        Matrix4x4 expectedElectron = Matrix4x4.TRS(center + rotation * new Vector3(diameter * .5f, 0, 0), Quaternion.identity, Vector3.one * electron);
                        for (int element = 0; element < 16; element++)
                        {
                            Assert.That(rings[ring * stride + i][element], Is.EqualTo(expectedRing[element]).Within(.0005f), $"고리 핵{i} {ring} [{element}]");
                            Assert.That(electrons[ring * stride + i][element], Is.EqualTo(expectedElectron[element]).Within(.0005f), $"빛 핵{i} {ring} [{element}]");
                        }
                    }
                }
            }
            finally { cores.Dispose(); rings.Dispose(); electrons.Dispose(); }
        }

        [Test]
        public void CenterLightGrowsOnlyNearMaximumZoomOut()
        {
            var data = new SerializedObject(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/LegionClient.prefab").GetComponent<ElementalVisuals>());
            float near = data.FindProperty("coreLightSize").floatValue, far = data.FindProperty("coreLightFarSize").floatValue;
            Vector2 view = data.FindProperty("coreLightFarView").vector2Value;
            // 중간(13m) 이하는 그대로, 최대 축소(16:9 22.49m, 21:9 17.26m)는 최대 크기다.
            foreach (float size in new[] { 5f, 6.7f, 13f })
                Assert.That(ElementalVisuals.CoreLightDiameter(near, far, view, size), Is.EqualTo(near));
            foreach (float size in new[] { 17.26f, 22.49f })
                Assert.That(ElementalVisuals.CoreLightDiameter(near, far, view, size), Is.EqualTo(far).Within(.0001f));
            float last = near;
            for (float size = 13; size < 23; size += .05f)
            {
                float next = ElementalVisuals.CoreLightDiameter(near, far, view, size);
                Assert.That(next - last, Is.InRange(0f, (far - near) * .05f), $"{size}m에서 튑니다.");
                last = next;
            }
        }

        [Test]
        public void ElectronsSpreadAndMoveSmoothly()
        {
            const double week = 7 * 24 * 3600, frame = 1.0 / 60;
            var turns = new float[ElementalVisuals.CoreRingCount];
            for (int ring = 0; ring < ElementalVisuals.CoreRingCount; ring++)
            {
                turns[ring] = CorePoseJob.ElectronTurn(week, 10_000_000, ring, .55f);
                float next = CorePoseJob.ElectronTurn(week + frame, 10_000_000, ring, .55f);
                // 1초에 최대 한 바퀴 미만으로 같은 방향으로 움직인다.
                Assert.That(Mathf.Repeat(next - turns[ring], 1), Is.GreaterThan(0).And.LessThan((float)frame));
            }
            Assert.That(turns.Distinct().Count(), Is.EqualTo(turns.Length), "고리마다 위치가 달라야 합니다.");
        }

        [Test]
        public void TrailEndsWhereTheElectronWasHalfASecondAgo()
        {
            for (int ring = 0; ring < ElementalVisuals.CoreRingCount; ring++)
            {
                float moved = Mathf.Repeat(CorePoseJob.ElectronTurn(100.5, 7, ring, .55f) - CorePoseJob.ElectronTurn(100, 7, ring, .55f), 1);
                Assert.That(ElementalVisuals.CoreTrailTurns(.5f, .55f, ring), Is.EqualTo(moved).Within(.0001f));
                Assert.That(moved, Is.LessThan(.5f), "고리 대부분은 보이지 않아야 합니다.");
            }
        }

        [Test]
        public void PhaseStaysSmoothAfterLongUptimeAndLargeIds()
        {
            const double week = 7 * 24 * 3600, frame = 1.0 / 60;
            CorePoseJob.Phase(week, 10_000_000, 8, 24, out float seconds, out float yaw);
            CorePoseJob.Phase(week + frame, 10_000_000, 8, 24, out float nextSeconds, out float nextYaw);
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
        [TestCase(0)]
        [TestCase(171)]
        [TestCase(1023)]
        [TestCase(1024)]
        [TestCase(GameplayCodec.MaxObjects)]
        public void RendersMoreCoresThanOneInstanceBatch(int count)
        {
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            var rules = new GameRules(new GameDataDocument(AssetDatabase.LoadAssetAtPath<TextAsset>("Packages/com.elementallegion.shared/Data/gamedata.json").text));
            var root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/LegionClient.prefab"));
            ElementalVisuals destroyed = root.GetComponent<ElementalVisuals>();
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

                var render = (Action<GameplayFrame, double>)typeof(ElementalVisuals).GetMethod("RenderCores", hidden)
                    .CreateDelegate(typeof(Action<GameplayFrame, double>), visuals);
                Assert.DoesNotThrow(() => render(frame, 0d));
                // 첫 호출 뒤에는 프레임마다 GC 할당이 없어야 한다.
                Assert.That(() => render(frame, 0d), Is.Not.AllocatingGCMemory());

                var states = (int[])typeof(ElementalVisuals).GetField("coreStateCounts", hidden).GetValue(visuals);
                Assert.That(states.Sum(), Is.EqualTo(count));
                // 원소핵이 몇 개든 주변을 비추는 빛은 예산 안에 머문다.
                Assert.That(Shader.GetGlobalFloat("_LegionCoreLightCount"), Is.EqualTo(Mathf.Min(count, ElementalVisuals.CoreLightBudget)));
            }
            finally { Object.DestroyImmediate(root); }
            // 네이티브 버퍼는 파괴(OnDisable)에서 모두 풀려야 한다.
            foreach (string field in new[] { "coreInputs", "coreRings", "coreElectrons", "coreLights" })
            {
                object buffer = typeof(ElementalVisuals).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(destroyed);
                Assert.That(buffer.GetType().GetProperty("IsCreated").GetValue(buffer), Is.False, field);
            }
        }

        // 관측이 끊겨 원소핵을 그리지 않는 프레임에는 직전의 주변 비춤도 남지 않아야 한다.
        [Test]
        public void SpillDoesNotOutliveTheCoresThatCastIt()
        {
            var root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/LegionClient.prefab"));
            try
            {
                var visuals = root.GetComponent<ElementalVisuals>();
                visuals.Initialize();
                Shader.SetGlobalFloat("_LegionCoreLightCount", 3);
                visuals.Render(new SnapshotTimeline(4), 1, default, 0);
                Assert.That(Shader.GetGlobalFloat("_LegionCoreLightCount"), Is.Zero, "관측 없는 프레임");

                Shader.SetGlobalFloat("_LegionCoreLightCount", 3);
                root.SetActive(false);
                Assert.That(Shader.GetGlobalFloat("_LegionCoreLightCount"), Is.Zero, "비활성화");
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void ClientPrefabShipsCoreAssets()
        {
            const string prefab = "Assets/_Project/Prefabs/LegionClient.prefab";
            var visuals = AssetDatabase.LoadAssetAtPath<GameObject>(prefab).GetComponent<ElementalVisuals>();
            var data = new SerializedObject(visuals);
            foreach (string field in new[] { "coreRingMesh", "coreQuad", "coreRingMaterial", "coreLightMaterial", "coreElectronMaterial" })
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

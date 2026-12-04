using ElementalLegion.Client.Legion;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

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

using System.Reflection;
using System.Linq;
using ElementalLegion.Client.Editor;
using ElementalLegion.Client.Legion;
using ElementalLegion.Shared.Data;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object=UnityEngine.Object;

namespace ElementalLegion.Client.Tests
{
    /// <summary>사실주의 생성 메시와 이동 시 늘어남·공유 입자 상한을 검증한다.</summary>
    public sealed class ElementRealismTests
    {
        [Test]
        public void LiveBodiesSelectDedicatedMaterialsWithoutRethemingCombatAndGhostAssets()
        {
            var root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ClientSceneBuilder.PrefabPath));
            try
            {
                var visuals = root.GetComponent<ElementalVisuals>();
                var profiles = new SerializedObject(visuals).FindProperty("profiles");
                var dedicated = new System.Collections.Generic.HashSet<Material>();
                for (int index = 0; index < profiles.arraySize; index++)
                {
                    var profile = (ElementArtProfile)profiles.GetArrayElementAtIndex(index).objectReferenceValue;
                    Assert.That(profile.UnitBody, Is.Not.SameAs(profile.Body), profile.ElementId);
                    Assert.That(dedicated.Add(profile.UnitBody), Is.True, profile.ElementId);
                    Assert.That(profile.UnitBody.enableInstancing, Is.True, profile.ElementId);
                    Assert.That(profile.UnitBody.shader, Is.SameAs(profile.Body.shader), profile.ElementId);
                    Assert.That(profile.UnitBody.GetFloat("_BodyRealism"), Is.GreaterThan(0), profile.ElementId);
                    // 대지의 굳은 흙 재질은 유령·시설·파편에도 같은 표면을 쓴다.
                    float shared = profile.ElementId == "earth" ? 1 : 0;
                    Assert.That(profile.Body.GetFloat("_BodyRealism"), Is.EqualTo(shared), profile.ElementId);
                    Assert.That(profile.FacilityBody.GetFloat("_BodyRealism"), Is.EqualTo(shared), profile.ElementId);

                    // 대지·붕괴·생명·자기장(크롬 구)은 불투명 고체다.
                    bool opaque = profile.Style is 5 or 9 or 12 or 13;
                    // 사실풍 얼음·물방울·결정은 굴절된 배경까지 담아 알파 1로 그리므로 앞면만 남도록 깊이를 기록한다.
                    bool writesDepth = opaque || profile.Style == 4 || profile.Style == 0 || profile.Style == 8;
                    Assert.That(profile.UnitBody.GetFloat("_DepthWrite"), Is.EqualTo(writesDepth ? 1 : 0), profile.ElementId);
                    if (opaque) Assert.That(profile.UnitBody.renderQueue, Is.EqualTo((int)RenderQueue.Geometry), profile.ElementId);
                }
                Assert.That(dedicated.Count, Is.EqualTo(14));

                visuals.Initialize();
                foreach (string id in new[] { "fire", "wind", "smoke" })
                {
                    var profile = AssetDatabase.LoadAssetAtPath<ElementArtProfile>(M3SceneSetup.ArtFolder + "/" + id + ".asset");
                    var layer = root.GetComponentsInChildren<ParticleSystemRenderer>(true).Single(renderer => renderer.name == id + " Body Particles");
                    Assert.That(layer.sharedMaterial, Is.Not.SameAs(profile.Particles), id);
                    Assert.That(layer.sharedMaterial.shader, Is.SameAs(profile.Particles.shader), id);
                    Assert.That(layer.sharedMaterial.GetFloat("_BodyRealism"), Is.GreaterThan(0), id);
                    Assert.That(profile.Particles.GetFloat("_BodyRealism"), Is.Zero, id);
                    var facility = root.GetComponentsInChildren<ParticleSystemRenderer>(true)
                        .Single(renderer => renderer.name == id + " Facility Body Particles");
                    Assert.That(facility.sharedMaterial, Is.SameAs(profile.Particles), id);
                }
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void CosmicElementsDrawTheirAuthoredMeshesWithTheElementBodyShader()
        {
            // Phase 2: 빛·암흑물질·중력·자기장은 2D 판(ElementCosmicBody) 대신 3D 메시 + 본체 셰이더로 그린다.
            Assert.That(Shader.Find("ElementalLegion/ElementCosmicBody"), Is.Null);
            Assert.That(AssetDatabase.FindAssets("CosmicBody t:Material"), Is.Empty);
            Assert.That(typeof(ElementArtProfile).GetField("proceduralUnitBody", BindingFlags.Instance | BindingFlags.NonPublic), Is.Null);
            foreach (string id in new[] { "light", "dark_matter", "gravity", "magnetism" })
            {
                var profile = AssetDatabase.LoadAssetAtPath<ElementArtProfile>(M3SceneSetup.ArtFolder + "/" + id + ".asset");
                Assert.That(AssetDatabase.GetAssetPath(profile.Mesh), Does.EndWith("Battle.fbx"), id);
                Assert.That(AssetDatabase.GetAssetPath(profile.DetailMesh), Does.EndWith("Detail.fbx"), id);
                Material live = profile.UnitBody;
                Assert.That(live.shader.name, Is.EqualTo("ElementalLegion/ElementBody"), id);
                Assert.That(live.enableInstancing, Is.True, id);
                Assert.That(live.GetFloat("_Element"), Is.EqualTo(profile.Style), id);
                Assert.That(live.GetFloat("_BodyRealism"), Is.EqualTo(1), id);
            }
        }

        // (원소 ID, 폴더, LOD1 상한, LOD0 상한, 정점색 R 부위 값)
        [TestCase("earth", "Earth", 650, 2500, new[] { .20f, .50f, .85f })]
        [TestCase("water", "Water", 500, 1800, new[] { .20f, .85f })]
        [TestCase("light", "Light", 650, 2200, new[] { .20f, .85f, .95f })]
        [TestCase("dark_matter", "DarkMatter", 680, 2400, new[] { .20f, .55f, .85f })]
        [TestCase("gravity", "Gravity", 680, 2400, new[] { .20f, .55f, .85f, .95f })]
        [TestCase("magnetism", "Magnetism", 650, 2400, new[] { .20f, .85f })]
        public void PhaseTwoMeshesKeepTheirBudgetImportAndVertexContract(string id, string folder, int battleMax, int detailMax, float[] parts)
        {
            var profile = AssetDatabase.LoadAssetAtPath<ElementArtProfile>(M3SceneSetup.ArtFolder + "/" + id + ".asset");
            foreach (var entry in new[] { (mesh: profile.Mesh, lod: "Battle", max: battleMax), (mesh: profile.DetailMesh, lod: "Detail", max: detailMax) })
            {
                string path = "Assets/_Project/Art/Elements/" + folder + "/" + folder + entry.lod + ".fbx";
                Assert.That(AssetDatabase.GetAssetPath(entry.mesh), Is.EqualTo(path));
                var importer = (ModelImporter)AssetImporter.GetAtPath(path);
                Assert.That(importer.bakeAxisConversion && importer.isReadable, Is.True, path);
                Assert.That(importer.importTangents, Is.EqualTo(ModelImporterTangents.CalculateMikk), path);
                // 중심 구 → 바깥 부품 순서로 그려야 하는 메시는 면 순서를 바꾸지 않는다.
                if (folder is "Light" or "DarkMatter" or "Gravity")
                    Assert.That((int)importer.meshOptimizationFlags, Is.Zero, path);
                Mesh mesh = entry.mesh;
                Assert.That(mesh.triangles.Length / 3, Is.LessThanOrEqualTo(entry.max), path);
                Vector3[] points = mesh.vertices;
                Color[] colors = mesh.colors;
                Assert.That(new[] { colors.Length, mesh.uv.Length, mesh.uv2.Length, mesh.uv3.Length, mesh.tangents.Length }, Is.All.EqualTo(points.Length), path);
                var seen = new System.Collections.Generic.HashSet<float>();
                for (int index = 0; index < points.Length; index++)
                {
                    // 소유 링 안: 수평 반경 0.62m 이하.
                    Assert.That(new Vector2(points[index].x, points[index].z).magnitude, Is.LessThanOrEqualTo(.62f), path);
                    float part = parts.OrderBy(value => Mathf.Abs(value - colors[index].r)).First();
                    Assert.That(colors[index].r, Is.EqualTo(part).Within(.02f), path);
                    seen.Add(part);
                }
                Assert.That(seen, Is.EquivalentTo(parts), path);
            }
        }

        [Test]
        public void WaterSatellitesCarryTheirOwnLensAndTheMainDropMatchesTheShaderSphere()
        {
            var profile = AssetDatabase.LoadAssetAtPath<ElementArtProfile>(M3SceneSetup.ArtFolder + "/water.asset");
            // ElementBody.shader의 WaterDropletCenterOS(0,-.0479,0)·WaterDropletRadiusOS(.3868)
            var center = new Vector3(0, -.0479f, 0);
            foreach (Mesh mesh in new[] { profile.Mesh, profile.DetailMesh })
            {
                Vector3[] points = mesh.vertices;
                Color[] colors = mesh.colors;
                Vector2[] uv2 = mesh.uv2, uv3 = mesh.uv3;
                float sum = 0;
                int main = 0, satellites = 0;
                for (int index = 0; index < points.Length; index++)
                {
                    if (colors[index].r < .5f)
                    {
                        float radius = Vector3.Distance(points[index], center);
                        Assert.That(radius, Is.InRange(.32f, .46f), mesh.name);
                        sum += radius; main++;
                        continue;
                    }
                    satellites++;
                    // 위성: UV3.y = 반지름(m), 피벗은 자기 정점에서 반지름 안팎(축 변환이 틀리면 멀어진다).
                    Vector3 pivot = new Vector3(uv2[index].x, uv2[index].y, uv3[index].x) * 2 - Vector3.one;
                    Assert.That(uv3[index].y, Is.InRange(.04f, .07f), mesh.name);
                    Assert.That(Vector3.Distance(points[index], pivot), Is.LessThan(uv3[index].y * 1.2f), mesh.name);
                }
                Assert.That(sum / main, Is.EqualTo(.3868f).Within(.012f), mesh.name);
                Assert.That(satellites, Is.GreaterThan(0), mesh.name);
            }
        }

        [Test]
        public void PhaseTwoLiveBodiesUseTheSharedKeyLightAndKeepTheirSpecifiedLook()
        {
            Material Live(string id) => AssetDatabase.LoadAssetAtPath<ElementArtProfile>(M3SceneSetup.ArtFolder + "/" + id + ".asset").UnitBody;
            var earth = AssetDatabase.LoadAssetAtPath<ElementArtProfile>(M3SceneSetup.ArtFolder + "/earth.asset");
            Assert.That(earth.HoverAmplitude, Is.EqualTo(.03f).Within(.001f));
            Assert.That(earth.UnitBody.GetFloat("_KeyLightGain"), Is.GreaterThan(0));
            Assert.That(earth.UnitBody.GetFloat("_BacklightAlbedoMix"), Is.EqualTo(.7f).Within(.001f));
            Assert.That(earth.UnitBody.GetFloat("_ReadabilityFill"), Is.EqualTo(.2f).Within(.001f));
            var magnetism = Live("magnetism");
            Assert.That(magnetism.GetFloat("_Metallic"), Is.EqualTo(1));
            Assert.That(magnetism.GetFloat("_KeyLightGain"), Is.GreaterThan(0));
            // 붕괴 탄화 현무암도 공용 키라이트로 입체 암석 명암을 세운다(반려 수정 8.6절).
            Assert.That(Live("decay").GetFloat("_KeyLightGain"), Is.GreaterThan(0));
            // 공용 키라이트는 고체 표면만 받는다. 스스로 빛나는 원소와 투명 원소는 기존 색·명암을 유지한다.
            foreach (string id in new[] { "water", "fire", "wind", "smoke", "ice", "lightning", "light", "crystal", "dark_matter", "gravity", "life" })
                Assert.That(Live(id).GetFloat("_KeyLightGain"), Is.Zero, id);
            Color water = Live("water").GetColor("_BaseColor");
            Assert.That(new[] { water.r, water.g, water.b }, Is.EqualTo(new[] { .055f, .561f, .639f }).Within(.002f));
            // 셰이더 전역 키라이트는 ElementalVisuals가 넘긴다(방향 길이가 0이면 셰이더가 기본 방향을 쓴다).
            var root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ClientSceneBuilder.PrefabPath));
            try
            {
                root.GetComponent<ElementalVisuals>().Initialize();
                Vector4 direction = Shader.GetGlobalVector("_LegionElementKeyDir");
                Assert.That(((Vector3)direction).magnitude, Is.EqualTo(1).Within(.001f));
                Assert.That(direction.y, Is.GreaterThan(0));
                Assert.That(Shader.GetGlobalVector("_LegionElementKeyColor").x, Is.GreaterThan(0));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void GalleryBodyMaterialUsesTheSameActionStagesAsTheExistingEffects()
        {
            var root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ClientSceneBuilder.PrefabPath));
            try
            {
                var visuals = root.GetComponent<ElementalVisuals>();
                visuals.Initialize();
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var states = (Vector4[][])typeof(ElementalVisuals).GetField("bodyActionStates", flags).GetValue(visuals);

                visuals.RenderGallery(14, 2.7f, false);
                Assert.That(states.All(group => group[0].x == 0 && group[0].y == 0 && group[0].z > 0), Is.True);
                visuals.RenderGallery(14, 4.07f, false);
                Assert.That(states.All(group => group[0].x > 0 && group[0].y == 0), Is.True);
                visuals.RenderGallery(14, 6.14f, false);
                Assert.That(states.All(group => group[0].x == 0 && group[0].y > 0), Is.True);
                visuals.RenderGallery(14, 7.25f, false);
                Assert.That(states.All(group => group[0] == Vector4.zero), Is.True);
            }
            finally { Object.DestroyImmediate(root); }
        }

        [TestCase("life", "Life")]
        [TestCase("decay", "Decay")]
        public void FlowerAndFractureMeshesKeepTheShaderVertexContract(string id, string name)
        {
            var profile = AssetDatabase.LoadAssetAtPath<ElementArtProfile>(M3SceneSetup.ArtFolder + "/" + id + ".asset");
            foreach (var entry in new[] { (mesh: profile.Mesh, lod: "Battle"), (mesh: profile.DetailMesh, lod: "Detail") })
            {
                string path = "Assets/_Project/Art/Elements/" + name + "/" + name + entry.lod + ".fbx";
                Assert.That(AssetDatabase.GetAssetPath(entry.mesh), Is.EqualTo(path));
                var importer = (ModelImporter)AssetImporter.GetAtPath(path);
                Assert.That(importer.bakeAxisConversion && importer.isReadable, Is.True, path);
                Mesh mesh = entry.mesh;
                Vector3[] points = mesh.vertices;
                Color[] colors = mesh.colors;
                Vector2[] uv2 = mesh.uv2, uv3 = mesh.uv3;
                Assert.That(new[] { colors.Length, uv2.Length, uv3.Length }, Is.All.EqualTo(points.Length), path);
                Assert.That(mesh.tangents.Length, Is.EqualTo(points.Length), path);
                for (int index = 0; index < points.Length; index++)
                {
                    Assert.That(points[index].magnitude, Is.LessThanOrEqualTo(.641f), path);
                    if (id == "decay")
                    {
                        // 축이 뒤집히면 조각 피벗이 자기 정점에서 멀어진다.
                        if (colors[index].r > .75f) { Assert.That(uv3[index].y, Is.Zero.Within(.001f)); continue; }
                        Vector3 pivot = new Vector3(uv2[index].x, uv2[index].y, uv3[index].x) * 2 - Vector3.one;
                        Assert.That(uv3[index].y, Is.InRange(.49f, 1.001f), path);
                        // 반려 수정의 두꺼운 파쇄암은 피벗에서 정점까지 최대 약 .363m다. 축이 뒤집히면 이보다 훨씬 멀어진다.
                        Assert.That(Vector3.Distance(points[index], pivot), Is.LessThan(.37f), path);
                    }
                    else if (colors[index].r < .75f && uv2[index].x > .9f)
                    {
                        Vector2 outward = uv3[index] * 2 - Vector2.one;
                        Assert.That(Vector2.Dot(outward, new Vector2(points[index].x, points[index].z)), Is.GreaterThan(0), path);
                    }
                }
            }
        }

        [TestCase("Battle")]
        [TestCase("Detail")]
        public void CrystalAxisDecodesPerpendicularToItsPrismSides(string lod)
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/_Project/Art/Elements/Crystal/Crystal" + lod + ".fbx");
            Vector3[] points = mesh.vertices;
            Vector2[] shape = mesh.uv2, encoded = mesh.uv3;
            int[] triangles = mesh.triangles;
            float weighted = 0, total = 0;
            for (int index = 0; index < triangles.Length; index += 3)
            {
                int a = triangles[index], b = triangles[index + 1], c = triangles[index + 2];
                // 반경 비율이 세 꼭짓점 모두 1인 면이 육각 기둥의 측면이다.
                if (shape[a].y < .99f || shape[b].y < .99f || shape[c].y < .99f) continue;
                Vector3 cross = Vector3.Cross(points[b] - points[a], points[c] - points[a]);
                // ElementBody.shader의 c-축 해석과 같은 식이다.
                float x = 2 * encoded[a].x - 1, z = 1 - 2 * encoded[a].y;
                var axis = new Vector3(x, Mathf.Sqrt(Mathf.Clamp01(1 - x * x - z * z)), z);
                weighted += Mathf.Abs(Vector3.Dot(cross, axis));
                total += cross.magnitude;
            }
            Assert.That(total, Is.GreaterThan(0));
            Assert.That(weighted / total, Is.LessThan(.1f));
        }

        [Test]
        public void CrystalAndDecayTintTheBigBangBacklightWithTheirOwnColor()
        {
            Material Live(string id) => AssetDatabase.LoadAssetAtPath<ElementArtProfile>(M3SceneSetup.ArtFolder + "/" + id + ".asset").UnitBody;
            var crystal = Live("crystal");
            Assert.That(crystal.HasProperty("_BacklightAlbedoMix") && crystal.HasProperty("_CrystalSigma"), Is.True);
            Assert.That(crystal.GetFloat("_BacklightAlbedoMix"), Is.InRange(.7f, 1f));
            // 모암의 스튜디오 HDR 반사는 우주에서 회색 막이 된다.
            Assert.That(crystal.GetFloat("_ReflectionStrength"), Is.Zero);
            // 자수정: 녹색을 가장 강하게 흡수하고 적·청은 비슷하게 통과시켜야 보라가 된다.
            Vector4 sigma = crystal.GetVector("_CrystalSigma");
            Assert.That(sigma.y, Is.GreaterThan(2 * Mathf.Max(sigma.x, sigma.z)));
            Assert.That(Mathf.Abs(sigma.x - sigma.z), Is.LessThan(1f));
            Assert.That(Mathf.Min(sigma.x, sigma.z), Is.GreaterThan(0));

            var decay = Live("decay");
            Assert.That(decay.GetFloat("_BacklightAlbedoMix"), Is.InRange(.7f, 1f));
            // 반려 수정 8.6절: 공용 키라이트가 입체 명암을 세우므로 고른 보조광을 낮췄다(칠흑 구멍 방지 하한은 유지).
            // 2차 반려 수정 8.7절: 시안보다 약간 밝게 뜨던 암회색을 소폭 눌렀다(보조광 .08, 환경광 .11, 키라이트 1.3 유지).
            Assert.That(decay.GetFloat("_ReadabilityFill"), Is.InRange(.06f, .09f));
            Assert.That(decay.GetFloat("_AmbientFill"), Is.InRange(.08f, .12f));
            Assert.That(decay.GetFloat("_KeyLightGain"), Is.InRange(1.2f, 1.5f));
            // 물·얼음·바람은 시안 역광이 정체성과 맞으므로 혼합하지 않는다. 빛은 역광 대신 스스로 빛난다.
            foreach (string id in new[] { "water", "ice", "wind", "light" })
                Assert.That(Live(id).GetFloat("_BacklightAlbedoMix"), Is.Zero, id);
        }

        [Test]
        public void LegionSceneLeavesBloomToTheElementGlowVolume()
        {
            // Bloom 원본은 ElementalVisuals.Glow.cs 하나다. 씬에 켜진 Bloom 볼륨이 남으면 우선순위로 그 값을 덮는다.
            var scene = EditorSceneManager.OpenPreviewScene(ClientSceneBuilder.ScenePath);
            try
            {
                var active = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Volume>(true))
                    .Where(volume => volume.enabled && volume.gameObject.activeSelf && volume.sharedProfile != null
                        && volume.sharedProfile.TryGet<Bloom>(out var bloom) && bloom.active)
                    .Select(volume => volume.name).ToArray();
                Assert.That(active, Is.Empty);
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [TestCase("Battle")]
        [TestCase("Detail")]
        public void DecayGeodeShowsItsCoreToTheBattleCameraAtEveryYaw(string lod)
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/_Project/Art/Elements/Decay/Decay" + lod + ".fbx");
            Vector3[] points = mesh.vertices;
            Color[] colors = mesh.colors;
            int[] triangles = mesh.triangles;
            Assert.That(triangles.Length / 3, Is.LessThanOrEqualTo(lod == "Battle" ? 600 : 2400));
            float coreRadius = 0, outerLow = 1, outerHigh = 0;
            for (int index = 0; index < points.Length; index++)
            {
                float part = colors[index].r, mask = colors[index].b;
                if (part > .75f) { coreRadius = Mathf.Max(coreRadius, points[index].magnitude); Assert.That(mask, Is.EqualTo(1).Within(.002f)); }
                else if (part > .3f) Assert.That(mask, Is.LessThanOrEqualTo(.251f), "파편");
                else
                {
                    // 파쇄암: 바깥 껍질 0~.25(균열 모서리 반사광만, 나머지 발광 0), 안쪽 균열벽·핵 쪽 면 .6~1
                    Assert.That(mask is >= -.001f and <= .251f or >= .599f and <= 1.001f, Is.True, "B=" + mask);
                    if (mask < .5f) { outerLow = Mathf.Min(outerLow, mask); outerHigh = Mathf.Max(outerHigh, mask); }
                }
            }
            Assert.That(outerLow, Is.LessThan(.01f), "균열에서 먼 바깥 껍질은 발광 마스크가 0이어야 한다");
            Assert.That(outerHigh - outerLow, Is.GreaterThan(.15f), "바깥 껍질 균열 마스크가 변해야 한다");

            // 프리팹 카메라의 내려다보는 각도로 yaw 8방향에서 핵 원판을 향해 광선을 쏜다. 첫 교차가 핵이면 보인다.
            var rig = new SerializedObject(AssetDatabase.LoadAssetAtPath<GameObject>(ClientSceneBuilder.PrefabPath)
                .GetComponentInChildren<ElementalLegion.Client.Camera.LegionCamera>(true));
            Vector3 look = new Vector3(0, -rig.FindProperty("height").floatValue, rig.FindProperty("backward").floatValue).normalized;
            for (int yaw = 0; yaw < 360; yaw += 45)
            {
                Vector3 direction = Quaternion.Euler(0, yaw, 0) * look;
                Vector3 right = Vector3.Cross(direction, Vector3.up).normalized, up = Vector3.Cross(right, direction);
                int inside = 0, visible = 0;
                for (int i = 0; i < 20; i++)
                    for (int j = 0; j < 20; j++)
                    {
                        float x = (i + .5f) / 10 - 1, y = (j + .5f) / 10 - 1;
                        if (x * x + y * y > 1) continue;
                        inside++;
                        int hit = FirstHit((right * x + up * y) * coreRadius - direction * 2, direction, points, triangles);
                        if (hit >= 0 && colors[triangles[hit]].r > .75f) visible++;
                    }
                // 이전 메시는 yaw 225°에서 약 2%만 보여 검은 구멍으로 읽혔다. 반려 수정 메시는 27~46%다.
                Assert.That(visible / (float)inside, Is.GreaterThan(.25f), lod + " yaw " + yaw);

                // 시안처럼 실루엣의 대부분은 어두운 파쇄암이다: 처음 닿는 면이 핵·깊은 균열벽(B ≥ .8, 라임~백녹으로 빛나는 곳)인
                // 비율 ≤ 25%(반려 수정 메시 14~18%). 얕은 균열벽(B .6~.8)은 셰이더가 짙은 에메랄드 반사광만 주는 암석이다.
                int body = 0, glowing = 0;
                for (int i = 0; i < 30; i++)
                    for (int j = 0; j < 30; j++)
                    {
                        float x = (i + .5f) / 15 - 1, y = (j + .5f) / 15 - 1;
                        int hit = FirstHit((right * x + up * y) * .7f - direction * 2, direction, points, triangles);
                        if (hit < 0) continue;
                        body++;
                        Color color = colors[triangles[hit]];
                        if (color.r > .75f || (color.r < .3f && color.b >= .8f)) glowing++;
                    }
                Assert.That(glowing / (float)body, Is.LessThanOrEqualTo(.25f), lod + " yaw " + yaw + " 발광 면적");
            }
        }

        [TestCase("Battle")]
        [TestCase("Detail")]
        public void GravityLensRingIsOneClosedLoopAroundTheShadow(string lod)
        {
            // 반려 수정 8.6절: 예전 위·아래 반쪽 호(좌우 53°씩 끊김)를 ψ 0~360° 한 바퀴로 닫은 고리로 바꿨다.
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/_Project/Art/Elements/Gravity/Gravity" + lod + ".fbx");
            Vector3[] points = mesh.vertices;
            Color[] colors = mesh.colors;
            Vector2[] uv = mesh.uv;
            var ring = Enumerable.Range(0, points.Length).Where(i => Mathf.Abs(colors[i].r - .85f) < .02f).ToArray();
            Assert.That(ring.Length, Is.GreaterThan(0));
            // 끝을 자르는 페이드 정보(G)가 없다.
            Assert.That(ring.Select(i => colors[i].g), Is.All.EqualTo(.5f).Within(.01f));
            // 둘레 좌표 u = ψ/2π가 0과 1을 모두 지나고 빈 구간이 없다(가장 큰 틈 ≤ 1/90 바퀴).
            float[] around = ring.Select(i => uv[i].y).Distinct().OrderBy(u => u).ToArray();
            Assert.That(around.First(), Is.EqualTo(0).Within(1e-4f));
            Assert.That(around.Last(), Is.EqualTo(1).Within(1e-4f));
            Assert.That(around.Zip(around.Skip(1), (a, b) => b - a).Max(), Is.LessThanOrEqualTo(1f / 90f + 1e-4f));
            // u = 0과 u = 1의 단면은 같은 위치다(이음매에서 맞물려 닫힌다).
            foreach (float f in new[] { 0f, 1f })
            {
                int start = ring.First(i => uv[i].y < 1e-4f && Mathf.Abs(uv[i].x - f) < 1e-3f);
                int end = ring.First(i => uv[i].y > 1 - 1e-4f && Mathf.Abs(uv[i].x - f) < 1e-3f);
                Assert.That(Vector3.Distance(points[start], points[end]), Is.LessThan(1e-4f), "f=" + f);
            }
            // 사건의 지평선(구 반지름 .1739m)을 덮지 않고 감싼다.
            Assert.That(ring.Select(i => points[i].magnitude).Min(), Is.GreaterThan(.18f));
        }

        [TestCase("Battle")]
        [TestCase("Detail")]
        public void GravityLensShellIsDrawnFirstAsACameraFacingDiscAroundTheWholeBlackHole(string lod)
        {
            // 2차 반려 수정 8.7절: 실시간 슈바르츠실트 렌즈 원판(R .95)이 휜 배경을 먼저 깔고 지평선·원반·고리가 그 위에 얹힌다.
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/_Project/Art/Elements/Gravity/Gravity" + lod + ".fbx");
            Vector3[] points = mesh.vertices;
            Color[] colors = mesh.colors;
            Vector2[] uv = mesh.uv;
            int[] triangles = mesh.triangles;
            bool Lens(int i) => Mathf.Abs(colors[i].r - .95f) < .02f;
            var lens = Enumerable.Range(0, points.Length).Where(Lens).ToArray();
            Assert.That(lens.Length, Is.GreaterThan(0));
            // 면 순서: 렌즈 원판 삼각형이 인덱스 버퍼 맨 앞에 모여 있다(meshOptimizationFlags 0이 순서를 지킨다).
            int lensTriangles = Enumerable.Range(0, triangles.Length / 3).Count(t => Lens(triangles[3 * t]));
            for (int t = 0; t < triangles.Length / 3; t++)
                Assert.That(Lens(triangles[3 * t]) && Lens(triangles[3 * t + 1]) && Lens(triangles[3 * t + 2]), Is.EqualTo(t < lensTriangles), "삼각형 " + t);
            // 중심을 지나는 한 평면 위의 원판이고, 그 평면은 닫힌 렌즈 고리와 같다(시선에 수직).
            var ring = Enumerable.Range(0, points.Length).Where(i => Mathf.Abs(colors[i].r - .85f) < .02f).ToArray();
            Vector3 rim = lens.Select(i => points[i]).OrderByDescending(p => p.magnitude).First();
            Vector3 normal = Vector3.Cross(rim, lens.Select(i => points[i]).OrderByDescending(p => Vector3.Cross(rim, p).magnitude).First()).normalized;
            foreach (int i in lens.Concat(ring))
                Assert.That(Mathf.Abs(Vector3.Dot(points[i], normal)), Is.LessThan(.002f), "평면");
            // UV.x = 반경 비율(중심 0 → 가장자리 1). 가장자리는 지평선·원반·고리를 모두 덮는 반지름(.6m, 수평 ≤ .62m)이다.
            foreach (int i in lens)
            {
                Assert.That(uv[i].x, Is.EqualTo(points[i].magnitude / .6f).Within(.01f));
                Assert.That(new Vector2(points[i].x, points[i].z).magnitude, Is.LessThanOrEqualTo(.62f));
            }
            float ringOuter = ring.Max(i => points[i].magnitude);
            Assert.That(lens.Max(i => points[i].magnitude), Is.GreaterThan(1.5f * ringOuter));
            // 둘레 ψ/2π가 한 바퀴를 덮는다.
            float[] around = lens.Where(i => uv[i].x > .99f).Select(i => uv[i].y).Distinct().OrderBy(u => u).ToArray();
            Assert.That(around.First(), Is.EqualTo(0).Within(1e-4f));
            Assert.That(around.Last(), Is.EqualTo(1).Within(1e-4f));
            Assert.That(around.Zip(around.Skip(1), (a, b) => b - a).Max(), Is.LessThanOrEqualTo(1f / 32f + 1e-4f));
            // 셰이더 렌즈 세기 노출값(0이면 끔)이 기본 1이다.
            var material = AssetDatabase.LoadAssetAtPath<ElementArtProfile>(M3SceneSetup.ArtFolder + "/gravity.asset").UnitBody;
            Assert.That(material.HasProperty("_LensStrength"), Is.True);
            Assert.That(material.GetFloat("_LensStrength"), Is.EqualTo(1).Within(.001f));
        }

        [TestCase("Battle")]
        [TestCase("Detail")]
        public void DarkMatterFilamentsSwirlAroundTheVoidInsteadOfStraightSpikes(string lod)
        {
            // 2차 반려 수정 8.7절: 핵 밖으로 곧게 뻗던 방사형 가시를 핵을 휘감으며 가늘어지는 나선 가닥 + 이음 나선 호로 바꿨다.
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/_Project/Art/Elements/DarkMatter/DarkMatter" + lod + ".fbx");
            Vector3[] points = mesh.vertices;
            Color[] colors = mesh.colors;
            Vector2[] uv = mesh.uv, uv3 = mesh.uv3;
            var filament = Enumerable.Range(0, points.Length).Where(i => Mathf.Abs(colors[i].r - .55f) < .02f).ToArray();
            // 고리(ring) 메시가 없다: 필라멘트 외의 부위는 핵(.2)·껍질(.85)뿐이다.
            Assert.That(points.Length - filament.Length, Is.EqualTo(Enumerable.Range(0, points.Length).Count(i => colors[i].r < .3f || colors[i].r > .8f)));
            var mains = filament.Where(i => colors[i].b < .1f).GroupBy(i => Mathf.Round(colors[i].g * 1000)).ToArray();
            Assert.That(mains.Length, Is.InRange(8, 12), "주 가닥 수");
            int swirling = 0;
            foreach (var strand in mains)
            {
                Vector3 Center(float u) => strand.Where(i => Mathf.Abs(uv[i].x - u) < 1e-3f).Aggregate(Vector3.zero, (sum, i) => sum + points[i])
                    / strand.Count(i => Mathf.Abs(uv[i].x - u) < 1e-3f);
                Vector3 root = Center(0), tip = Center(1);
                // 접선 성분: 뿌리와 끝이 핵에서 본 방향으로 35° 이상 돌아가 있다(예전 직선 가시는 약 10° 이하).
                if (Vector3.Angle(root, tip) > 35) swirling++;
                Assert.That(tip.magnitude, Is.GreaterThan(root.magnitude + .2f), "바깥으로 풀린다");
                // 끝으로 갈수록 가늘어진다(관 반경 UV3.y).
                float rootRadius = strand.Where(i => uv[i].x < 1e-3f).Max(i => uv3[i].y);
                float tipRadius = strand.Where(i => uv[i].x > 1 - 1e-3f).Max(i => uv3[i].y);
                Assert.That(tipRadius, Is.LessThan(rootRadius * .4f));
            }
            Assert.That(swirling, Is.GreaterThanOrEqualTo(mains.Length - 1), "휘감는 가닥 수");
            // 이음 가닥이 이웃 가닥을 핵 둘레로 잇되, 한 바퀴를 감는 원형 고리는 아니다(각 호 ≤ 150°).
            Assert.That(filament.Count(i => colors[i].b > .9f), Is.GreaterThan(0));
            foreach (int i in filament.Where(i => colors[i].b > .9f && uv[i].x < 1e-3f))
            {
                int end = filament.Where(j => colors[j].b > .9f && uv[j].x > 1 - 1e-3f && Mathf.Abs(colors[j].g - colors[i].g) < 1e-3f)
                    .OrderBy(j => Vector3.Distance(points[j], points[i])).First();
                Assert.That(Vector3.Angle(points[i], points[end]), Is.LessThan(150f));
            }
        }

        [Test]
        public void MovingLightKeepsItsRoundPhotosphereAndCorona()
        {
            // 2차 반려 수정 8.7절: movementStretch 1.15는 이동 중 가로를 .46배로 눌러 코로나 판(가로 배율만 읽었다)이
            // 늘어난 광구 안으로 삼켜졌다. .2로 완화하고, 셰이더는 빛·암흑물질·중력의 판 크기를 세 축 중 가장 큰 배율로 잡는다.
            var light = AssetDatabase.LoadAssetAtPath<ElementArtProfile>(M3SceneSetup.ArtFolder + "/light.asset");
            Assert.That(light.MovementStretch, Is.EqualTo(.2f).Within(.001f));
            // Phase 3 대상 불·연기는 그대로다.
            foreach (string id in new[] { "fire", "smoke" })
                Assert.That(AssetDatabase.LoadAssetAtPath<ElementArtProfile>(M3SceneSetup.ArtFolder + "/" + id + ".asset").MovementStretch, Is.EqualTo(1.15f).Within(.001f), id);
            GameObject root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ClientSceneBuilder.PrefabPath));
            try
            {
                var visuals = root.GetComponent<ElementalVisuals>();
                visuals.Initialize();
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var rules = new GameRules(new GameDataDocument(AssetDatabase.LoadAssetAtPath<TextAsset>("Packages/com.elementallegion.shared/Data/gamedata.json").text));
                int index = rules.ElementIndex("light");
                var pose = typeof(ElementalVisuals).GetMethod("BodyPose", flags);
                float footprint = (float)typeof(ElementalVisuals).GetField("unitFootprintRadius", flags).GetValue(visuals);
                Vector3 Scale(Vector3 velocity)
                {
                    var m = (Matrix4x4)pose.Invoke(visuals, new object[] { index, 1, Vector3.zero, velocity, 3f, footprint, 0f, 0f, 0f, null });
                    return new Vector3(((Vector3)m.GetColumn(0)).magnitude, ((Vector3)m.GetColumn(1)).magnitude, ((Vector3)m.GetColumn(2)).magnitude);
                }
                Vector3 still = Scale(Vector3.zero), moving = Scale(new Vector3(6, 0, 0));
                // 정지 모습은 균일 배율 그대로다.
                Assert.That(still.x, Is.EqualTo(still.z).Within(1e-4f));
                // 이동 중에도 광구가 납작하게 찌그러지지 않는다(가로/깊이 ≥ .8, 예전 .46).
                Assert.That(moving.x / moving.z, Is.GreaterThanOrEqualTo(.8f));
                // 셰이더가 쓰는 가장 큰 축 배율은 정지 때보다 작아지지 않아 코로나 판이 광구 바깥·앞쪽에 남는다.
                Assert.That(Mathf.Max(moving.x, moving.y, moving.z), Is.GreaterThanOrEqualTo(still.x * .98f));
            }
            finally { Object.DestroyImmediate(root); }
            string shader = System.IO.File.ReadAllText("Assets/_Project/Shaders/ElementBody.shader");
            Assert.That(shader, Does.Contain("if(_Element==7 || _Element==10 || _Element==11)"));
        }

        [TestCase("Battle")]
        [TestCase("Detail")]
        public void LightStarDrawsRibbonsAroundItsPhotosphereWithoutSpikePlates(string lod)
        {
            // 반려 수정 8.6절: 6갈래 평면 빛살 판을 없애고 광구를 휘감는 3D 궤도 리본으로 바꿨다.
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/_Project/Art/Elements/Light/Light" + lod + ".fbx");
            Vector3[] points = mesh.vertices;
            Color[] colors = mesh.colors;
            Vector2[] uv3 = mesh.uv3;
            var plate = Enumerable.Range(0, points.Length).Where(i => colors[i].r > .9f).ToArray();
            // 판은 코로나 정사각 판(B 1, 꼭짓점 4개) 하나뿐이다.
            Assert.That(plate.Length, Is.EqualTo(4));
            Assert.That(plate.Select(i => colors[i].b), Is.All.EqualTo(1f).Within(.01f));
            var ribbon = Enumerable.Range(0, points.Length).Where(i => colors[i].r > .8f && colors[i].r < .9f).ToArray();
            Assert.That(ribbon.Select(i => colors[i].g).Distinct().Count(), Is.InRange(3, 4), "리본 수");
            foreach (int i in ribbon)
            {
                // UV3.x = 반폭(셰이더가 중심선을 되찾는다). 리본은 광구(.28m) 밖에서 감아 돈다.
                Assert.That(uv3[i].x, Is.InRange(.001f, .03f));
                Assert.That(points[i].magnitude, Is.InRange(.28f, .56f));
            }
        }

        // 가장 가까운 교차 삼각형의 첫 인덱스 위치(Möller–Trumbore). 없으면 -1.
        private static int FirstHit(Vector3 origin, Vector3 direction, Vector3[] points, int[] triangles)
        {
            int best = -1;
            float nearest = float.MaxValue;
            for (int index = 0; index < triangles.Length; index += 3)
            {
                Vector3 a = points[triangles[index]], ab = points[triangles[index + 1]] - a, ac = points[triangles[index + 2]] - a;
                Vector3 p = Vector3.Cross(direction, ac);
                float det = Vector3.Dot(ab, p);
                if (Mathf.Abs(det) < 1e-9f) continue;
                Vector3 s = origin - a;
                float u = Vector3.Dot(s, p) / det;
                if (u < 0 || u > 1) continue;
                Vector3 q = Vector3.Cross(s, ab);
                float v = Vector3.Dot(direction, q) / det;
                if (v < 0 || u + v > 1) continue;
                float t = Vector3.Dot(ac, q) / det;
                if (t > 0 && t < nearest) { nearest = t; best = index; }
            }
            return best;
        }

        [Test]
        public void WindUsesItsAuthoredVortexAsTheMainBodyWithRoomForTheTrailingTop()
        {
            var profile = AssetDatabase.LoadAssetAtPath<ElementArtProfile>(M3SceneSetup.ArtFolder + "/wind.asset");
            Assert.That(profile.ParticleBody, Is.False);
            Assert.That(profile.UnitBody.GetFloat("_Element"), Is.EqualTo(2));
            Assert.That(profile.UnitBody.GetFloat("_BodyRealism"), Is.EqualTo(1));
            Assert.That(profile.UnitBody.GetTexture("_NoiseTex").wrapMode, Is.EqualTo(TextureWrapMode.Repeat));
            foreach (var entry in new[] { (mesh: profile.Mesh, lod: "Battle"), (mesh: profile.DetailMesh, lod: "Detail") })
            {
                string path = "Assets/_Project/Art/Elements/Wind/Wind" + entry.lod + ".fbx";
                Assert.That(AssetDatabase.GetAssetPath(entry.mesh), Is.EqualTo(path));
                var importer = (ModelImporter)AssetImporter.GetAtPath(path);
                Assert.That(importer.bakeAxisConversion && importer.isReadable, Is.True, path);
                Mesh mesh = entry.mesh;
                Vector3[] points = mesh.vertices;
                Vector2[] shape = mesh.uv2;
                Color[] colors = mesh.colors;
                Assert.That(new[] { shape.Length, colors.Length }, Is.All.EqualTo(points.Length), path);
                var layers = new System.Collections.Generic.HashSet<float>();
                for (int index = 0; index < points.Length; index++)
                {
                    Assert.That(shape[index].x, Is.InRange(-.001f, 1.001f), path);
                    // uv2.x는 높이다. 축 변환이 틀리면 높이 대응이 깨진다.
                    Assert.That(shape[index].x, Is.EqualTo((points[index].y + .46f) / .94f).Within(.01f), path);
                    layers.Add(Mathf.Round(shape[index].y * 2) / 2);
                }
                Assert.That(layers, Is.EquivalentTo(new[] { 0f, .5f, 1f }), path);
                // COLOR.r은 띠 끝의 알파 페이드다.
                Assert.That(colors.Min(color => color.r), Is.InRange(0f, .05f), path);
                Assert.That(colors.Max(color => color.r), Is.InRange(.95f, 1.001f), path);
                Bounds body = mesh.GetSubMesh(0).bounds;
                Assert.That(mesh.bounds.extents.x, Is.GreaterThan(body.extents.x + .8f), path);
                Assert.That(mesh.bounds.extents.z, Is.GreaterThan(body.extents.z + .8f), path);
            }
        }

        [Test]
        public void EarthSoilMeshesKeepTheCrumbPivotAndPartContract()
        {
            var profile = AssetDatabase.LoadAssetAtPath<ElementArtProfile>(M3SceneSetup.ArtFolder + "/earth.asset");
            foreach (var entry in new[] { (mesh: profile.Mesh, lod: "Battle"), (mesh: profile.DetailMesh, lod: "Detail") })
            {
                string path = "Assets/_Project/Art/Elements/Earth/Earth" + entry.lod + ".fbx";
                Assert.That(AssetDatabase.GetAssetPath(entry.mesh), Is.EqualTo(path));
                var importer = (ModelImporter)AssetImporter.GetAtPath(path);
                Assert.That(importer.bakeAxisConversion && importer.isReadable, Is.True, path);
                Mesh mesh = entry.mesh;
                Vector3[] points = mesh.vertices;
                Color[] colors = mesh.colors;
                Vector2[] uv2 = mesh.uv2, uv3 = mesh.uv3;
                Assert.That(new[] { colors.Length, uv2.Length, uv3.Length, mesh.tangents.Length }, Is.All.EqualTo(points.Length), path);
                var parts = new System.Collections.Generic.HashSet<int>();
                for (int index = 0; index < points.Length; index++)
                {
                    Assert.That(points[index].magnitude, Is.LessThanOrEqualTo(.641f), path);
                    float r = colors[index].r;
                    // COLOR.r: 0.20 윗면 / 0.50 층리면·뿌리 / 0.85 부유 자갈.
                    int part = r < .35f ? 0 : r < .70f ? 1 : 2;
                    parts.Add(part);
                    Assert.That(r, Is.EqualTo(new[] { .20f, .50f, .85f }[part]).Within(.02f), path);
                    if (part < 2) { Assert.That(uv3[index].y, Is.Zero.Within(.001f), path); continue; }
                    // 부유 자갈: 진폭 0.6~1.0, 피벗은 자기 정점 가까이(축이 뒤집히면 멀어진다).
                    Vector3 pivot = new Vector3(uv2[index].x, uv2[index].y, uv3[index].x) * 2 - Vector3.one;
                    Assert.That(uv3[index].y, Is.InRange(.59f, 1.001f), path);
                    Assert.That(Vector3.Distance(points[index], pivot), Is.LessThan(.2f), path);
                }
                Assert.That(parts, Is.EquivalentTo(new[] { 0, 1, 2 }), path);
            }
        }

        [Test]
        public void OnlyWindPassesItsTrailingTopOffsetToTheBodyShader()
        {
            GameObject root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ClientSceneBuilder.PrefabPath));
            try
            {
                var visuals = root.GetComponent<ElementalVisuals>();
                visuals.Initialize();
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var type = typeof(ElementalVisuals);
                var rules = new GameRules(new GameDataDocument(AssetDatabase.LoadAssetAtPath<TextAsset>("Packages/com.elementallegion.shared/Data/gamedata.json").text));
                var lags = (Vector4[])type.GetField("drawBodyLags", flags).GetValue(visuals);
                var counts = (int[])type.GetField("counts", flags).GetValue(visuals);
                var live = (int[])type.GetField("liveBodyCounts", flags).GetValue(visuals);
                var add = type.GetMethod("AddBodyPose", flags);
                var draw = type.GetMethod("DrawBodyMeshes", flags);
                var lag = new Vector3(-.4f, 0, .2f);
                foreach (string id in new[] { "wind", "earth" })
                {
                    System.Array.Clear(counts, 0, counts.Length);
                    System.Array.Clear(live, 0, live.Length);
                    add.Invoke(visuals, new object[] { rules.ElementIndex(id), 1, Matrix4x4.identity, 1f, false, (byte)0, new Vector4(0, 0, .6f, 0), false, lag });
                    draw.Invoke(visuals, new object[] { 0f, false });
                    Vector4 expected = id == "wind" ? new Vector4(lag.x, lag.y, lag.z, .6f) : new Vector4(0, 0, 0, .6f);
                    Assert.That(lags[0], Is.EqualTo(expected), id);
                }
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void EveryGeneratedMeshHasFiniteSurfaceTangentsAndReservedBounds()
        {
            var build=typeof(ElementVisualArtSetup).GetMethod("BuildMesh",BindingFlags.NonPublic|BindingFlags.Static);
            for(int style=0;style<14;style++)
            {
                Mesh mesh=(Mesh)build.Invoke(null,new object[]{"realism-test-"+style,style});
                try
                {
                    Assert.That(mesh.vertexCount,Is.InRange(3,2500),"style "+style);
                    Assert.That(mesh.subMeshCount,Is.EqualTo(1));
                    Assert.That(mesh.tangents.Length,Is.EqualTo(mesh.vertexCount));
                    Assert.That(mesh.triangles.Length,Is.GreaterThan(0));
                    Vector3[] points=mesh.vertices;
                    Vector4[] tangents=mesh.tangents;
                    var phases=new System.Collections.Generic.HashSet<float>();
                    if(style==11)foreach(Color color in mesh.colors)phases.Add(color.g);
                    if(style==11)Assert.That(phases.Count,Is.GreaterThanOrEqualTo(4),"공전 암편의 위상은 부품마다 달라야 합니다.");
                    for(int index=0;index<points.Length;index++)
                    {
                        Assert.That(float.IsFinite(points[index].sqrMagnitude),Is.True);
                        Assert.That(float.IsFinite(tangents[index].sqrMagnitude),Is.True);
                        Assert.That(mesh.bounds.Contains(points[index]+Vector3.right*.179f),Is.True,"GPU displacement: "+style);
                        Assert.That(mesh.bounds.Contains(points[index]-Vector3.right*.179f),Is.True,"GPU displacement: "+style);
                        if(style==11)
                        {
                            float radius=new Vector2(points[index].x,points[index].z).magnitude+.179f;
                            Assert.That(mesh.bounds.extents.x,Is.GreaterThanOrEqualTo(radius));
                            Assert.That(mesh.bounds.extents.z,Is.GreaterThanOrEqualTo(radius));
                        }
                    }
                }
                finally{Object.DestroyImmediate(mesh);}
            }
        }

        [Test]
        public void WaterHasABroadCoreAndTwoSurfacesAroundItsRollingCrest()
        {
            var build=typeof(ElementVisualArtSetup).GetMethod("BuildMesh",BindingFlags.NonPublic|BindingFlags.Static);
            Mesh mesh=(Mesh)build.Invoke(null,new object[]{"water-volume-test",0});
            try
            {
                Vector3[] points=mesh.vertices;
                Color[] details=mesh.colors;
                var core=new Bounds();
                var crest=new Bounds();
                bool hasCore=false,hasCrest=false;
                var surfaces=new System.Collections.Generic.HashSet<float>();
                for(int index=0;index<points.Length;index++)
                {
                    if(details[index].r<.1f)
                    {
                        if(!hasCore){core=new Bounds(points[index],Vector3.zero);hasCore=true;}
                        core.Encapsulate(points[index]);
                    }
                    if(details[index].r<.6f||details[index].r>.75f)continue;
                    if(!hasCrest){crest=new Bounds(points[index],Vector3.zero);hasCrest=true;}
                    crest.Encapsulate(points[index]);surfaces.Add(details[index].g);
                }
                Assert.That(hasCore&&hasCrest,Is.True);
                Assert.That(core.size.x,Is.GreaterThan(.55f),"주 유체가 외곽 물방울보다 얇아지면 안 됩니다.");
                Assert.That(core.size.z,Is.GreaterThan(.55f));
                Assert.That(crest.size.x,Is.GreaterThan(.55f));
                Assert.That(crest.size.y,Is.GreaterThan(.4f));
                Assert.That(crest.size.z,Is.GreaterThan(.4f));
                Assert.That(surfaces.Count,Is.EqualTo(2),"말린 마루는 서로 구분된 두 표면을 가져야 합니다.");
            }
            finally{Object.DestroyImmediate(mesh);}
        }

        [TestCase(.08f)]
        [TestCase(.35f)]
        [TestCase(1f)]
        public void LargeParticlesAndMovingTrailsRemainInsideTheirAssignedFootprint(float footprint)
        {
            var root=new GameObject("Body particle boundary fixture");
            try
            {
                var visuals=root.AddComponent<ElementalVisuals>();
                var write=typeof(ElementalVisuals).GetMethod("WriteBodyParticles",BindingFlags.NonPublic|BindingFlags.Instance);
                var particles=(ParticleSystem.Particle[])typeof(ElementalVisuals).GetField("bodyParticles",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(visuals);
                var rules=new GameRules(new GameDataDocument(AssetDatabase.LoadAssetAtPath<TextAsset>("Packages/com.elementallegion.shared/Data/gamedata.json").text));
                Vector3 center=new Vector3(7,2,-3);
                Matrix4x4 pose=Matrix4x4.TRS(center,Quaternion.Euler(0,37,0),new Vector3(.8f,2,1.6f));
                foreach(var element in rules.Elements)
                {
                    var profile=Object.Instantiate(AssetDatabase.LoadAssetAtPath<ElementArtProfile>(M3SceneSetup.ArtFolder+"/"+element.Id+".asset"));
                    try
                    {
                        var settings=new SerializedObject(profile);
                        settings.FindProperty("bodyParticleSize").floatValue=2;
                        settings.FindProperty("particleTrailLength").floatValue=1.5f;
                        settings.ApplyModifiedPropertiesWithoutUndo();
                        foreach(float seconds in new[]{.01f,.4f,11.9f})
                        {
                            object[] arguments={profile,pose,int.MaxValue,24,seconds,footprint,Vector3.right,Vector3.up,0,new Vector4(.85f,.65f,0,0)};
                            write.Invoke(visuals,arguments);
                            Assert.That((int)arguments[8],Is.EqualTo(24));
                            for(int index=0;index<24;index++)
                            {
                                Vector3 offset=particles[index].position-center;
                                Vector3 size=particles[index].startSize3D;
                                float cornerRadius=Mathf.Sqrt(size.x*size.x+size.y*size.y)*.5f;
                                Assert.That(float.IsFinite(offset.sqrMagnitude+size.sqrMagnitude),Is.True,element.Id);
                                Assert.That(size.x,Is.GreaterThan(0));
                                Assert.That(size.y,Is.GreaterThan(0));
                                Assert.That(new Vector2(offset.x,offset.z).magnitude+cornerRadius,
                                    Is.LessThanOrEqualTo(footprint+.0001f),element.Id+": "+index);
                            }
                        }
                    }
                    finally{Object.DestroyImmediate(profile);}
                }
            }
            finally{Object.DestroyImmediate(root);}
        }

        [Test]
        public void LightningSideBranchesConnectAlongAWideMainDischarge()
        {
            var fork=typeof(ElementVisualArtSetup).GetMethod("LightningFork",BindingFlags.NonPublic|BindingFlags.Static);
            Vector3 Point(float time,int branch)=>(Vector3)fork.Invoke(null,new object[]{time,branch});
            Assert.That((Point(1,0)-Point(0,0)).magnitude,Is.GreaterThan(.85f));
            var roots=new Bounds(Point(0,1),Vector3.zero);
            for(int branch=1;branch<9;branch++)
            {
                Vector3 root=Point(0,branch),end=Point(1,branch);
                roots.Encapsulate(root);
                Assert.That(float.IsFinite(root.sqrMagnitude+end.sqrMagnitude),Is.True);
                Assert.That((end-root).magnitude,Is.GreaterThan(.18f));
                float nearest=float.MaxValue;
                for(int sample=0;sample<=100;sample++)
                    nearest=Mathf.Min(nearest,(Point(sample*.01f,0)-root).magnitude);
                Assert.That(nearest,Is.LessThan(.015f),"분기는 주 방전에서 끊어지면 안 됩니다.");
            }
            Assert.That(roots.size.x,Is.GreaterThan(.5f),"모든 가지를 한 핵에 모으면 작은 전선 공처럼 보입니다.");
        }

        [Test]
        public void SmokeBodyPuffsRiseAndExpandOverTheirLifetime()
        {
            GameObject root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ClientSceneBuilder.PrefabPath));
            try
            {
                var visuals = root.GetComponent<ElementalVisuals>();
                visuals.Initialize();
                var smokeProfile = AssetDatabase.LoadAssetAtPath<ElementArtProfile>(M3SceneSetup.ArtFolder + "/smoke.asset");
                Assert.That(smokeProfile.ParticleBody, Is.True);
                visuals.RenderGallery(14, .4f, false);
                var smoke = root.GetComponentsInChildren<ParticleSystem>(true).Single(layer => layer.name == "smoke Body Particles");
                var first = new ParticleSystem.Particle[smokeProfile.BodyParticleCount];
                var second = new ParticleSystem.Particle[first.Length];
                int initialCount = smoke.GetParticles(first);
                Assert.That(initialCount, Is.GreaterThanOrEqualTo(8));

                visuals.RenderGallery(14, .72f, false);
                int nextCount = smoke.GetParticles(second);
                int risingAndGrowing = 0;
                for (int i = 0; i < initialCount; i++)
                {
                    for (int j = 0; j < nextCount; j++)
                    {
                        if (first[i].randomSeed != second[j].randomSeed || first[i].remainingLifetime <= second[j].remainingLifetime) continue;
                        if (second[j].position.y > first[i].position.y + .02f && second[j].startSize > first[i].startSize)
                            risingAndGrowing++;
                        break;
                    }
                }
                Assert.That(risingAndGrowing, Is.GreaterThanOrEqualTo(2), "연기 입자가 수명 동안 상승하며 팽창해야 합니다.");
            }
            finally { Object.DestroyImmediate(root); }
        }

        [TestCase(64)]
        [TestCase(96)]
        [TestCase(32768)]
        public void MovingBodiesElongateAndTheirParticlesRespectTheSharedBudget(int budget)
        {
            GameObject root=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ClientSceneBuilder.PrefabPath));
            try
            {
                var visuals=root.GetComponent<ElementalVisuals>();
                visuals.Initialize();
                var settings=new SerializedObject(visuals);
                settings.FindProperty("maxParticles").intValue=budget;
                settings.ApplyModifiedPropertiesWithoutUndo();
                var layers=(ParticleSystem[])typeof(ElementalVisuals).GetField("bodyLayers",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(visuals);
                Assert.That(layers.Length,Is.EqualTo(14));
                visuals.RenderGallery(14,3,false);
                var matrices=(Matrix4x4[][])typeof(ElementalVisuals).GetField("matrices",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(visuals);
                for(int element=0;element<14;element++)
                {
                    float width=((Vector3)matrices[element][0].GetColumn(0)).magnitude;
                    float length=((Vector3)matrices[element][0].GetColumn(2)).magnitude;
                    Assert.That(length,Is.GreaterThan(width),"element "+element);
                }
                Assert.That(visuals.ActiveParticles,Is.InRange(1,budget));
                visuals.RenderGallery(988,3,false);
                Assert.That(visuals.ActiveParticles,Is.InRange(0,budget));
                visuals.Clear();
                Assert.That(visuals.ActiveParticles,Is.Zero);
            }
            finally{Object.DestroyImmediate(root);}
        }

        [TestCase("fire",16,4)]
        [TestCase("smoke",8,8)]
        public void ReusedEffectsResetDebrisRenderingBeforePlayingFlipbooks(string id,int columns,int rows)
        {
            GameObject root=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ClientSceneBuilder.PrefabPath));
            try
            {
                var visuals=root.GetComponent<ElementalVisuals>();
                var settings=new SerializedObject(visuals);
                settings.FindProperty("maxEffects").intValue=1;
                settings.ApplyModifiedPropertiesWithoutUndo();
                visuals.Initialize();
                var rules=new GameRules(new GameDataDocument(AssetDatabase.LoadAssetAtPath<TextAsset>("Packages/com.elementallegion.shared/Data/gamedata.json").text));
                visuals.GalleryOutcome(rules.ElementIndex("earth"),false);
                ParticleSystem active=null;
                foreach(var system in root.GetComponentsInChildren<ParticleSystem>(true))if(system.particleCount>0)active=system;
                Assert.That(active,Is.Not.Null);
                var renderer=active.GetComponent<ParticleSystemRenderer>();
                Assert.That(renderer.renderMode,Is.EqualTo(ParticleSystemRenderMode.Mesh));
                Assert.That(renderer.mesh,Is.Not.Null);
                Assert.That(active.main.gravityModifier.constant,Is.GreaterThan(0));
                visuals.Clear();
                visuals.GalleryOutcome(rules.ElementIndex(id),false);
                Assert.That(active.particleCount,Is.GreaterThan(0));
                Assert.That(renderer.renderMode,Is.EqualTo(ParticleSystemRenderMode.Billboard));
                Assert.That(renderer.mesh,Is.Null);
                Assert.That(active.main.gravityModifier.constant,Is.Zero);
                Assert.That(active.rotationOverLifetime.enabled,Is.False);
                Assert.That(active.main.startSize3D,Is.EqualTo(id=="fire"));
                var sample=new ParticleSystem.Particle[256];int samples=active.GetParticles(sample);
                if(id=="fire")for(int index=0;index<samples;index++)
                    Assert.That(sample[index].startSize3D.x/sample[index].startSize3D.y,Is.EqualTo(.5f).Within(.001f));
                Assert.That(active.textureSheetAnimation.enabled,Is.True);
                Assert.That(active.textureSheetAnimation.numTilesX,Is.EqualTo(columns));
                Assert.That(active.textureSheetAnimation.numTilesY,Is.EqualTo(rows));
                if(id=="fire")
                {
                    visuals.Clear();visuals.GalleryOutcome(rules.ElementIndex("smoke"),false);
                    Assert.That(active.main.startSize3D,Is.False,"불의 세로 크기 모드가 연기로 새면 안 됩니다.");
                    samples=active.GetParticles(sample);
                    for(int index=0;index<samples;index++)
                        Assert.That(sample[index].startSize3D.x,Is.EqualTo(sample[index].startSize3D.y).Within(.001f));
                }
            }
            finally{Object.DestroyImmediate(root);}
        }

        [Test]
        public void OnlyTheLastThirdOfObservedBodyParticlesTrailBehindAndFade()
        {
            GameObject root=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ClientSceneBuilder.PrefabPath));
            ElementArtProfile profile=null;
            try
            {
                var visuals=root.GetComponent<ElementalVisuals>();
                var settings=new SerializedObject(visuals);
                var entry=settings.FindProperty("profiles").GetArrayElementAtIndex(0);
                profile=Object.Instantiate((ElementArtProfile)entry.objectReferenceValue);
                entry.objectReferenceValue=profile;settings.ApplyModifiedPropertiesWithoutUndo();
                var art=new SerializedObject(profile);art.FindProperty("particleTrailLength").floatValue=0;art.ApplyModifiedPropertiesWithoutUndo();
                visuals.Initialize();visuals.RenderGallery(14,3,false);
                ParticleSystem layer=null;
                foreach(var system in root.GetComponentsInChildren<ParticleSystem>(true))
                    if(system.name==profile.ElementId+" Body Particles")layer=system;
                Assert.That(layer,Is.Not.Null);
                var before=new ParticleSystem.Particle[12];int count=layer.GetParticles(before);
                Assert.That(count,Is.GreaterThan(2));
                art.Update();art.FindProperty("particleTrailLength").floatValue=1;art.ApplyModifiedPropertiesWithoutUndo();
                visuals.RenderGallery(14,3,false);
                var after=new ParticleSystem.Particle[12];Assert.That(layer.GetParticles(after),Is.EqualTo(count));
                var matrices=(Matrix4x4[][])typeof(ElementalVisuals).GetField("matrices",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(visuals);
                Vector3 forward=((Vector3)matrices[0][0].GetColumn(2)).normalized;
                int tailStart=count-Mathf.Max(1,count/3);
                for(int index=0;index<count;index++)
                {
                    Vector3 delta=after[index].position-before[index].position;
                    if(index<tailStart)Assert.That(delta.sqrMagnitude,Is.LessThan(.000001f));
                    else
                    {
                        Assert.That(Vector3.Dot(delta,forward),Is.LessThan(0));
                        Assert.That(delta.magnitude,Is.LessThanOrEqualTo(1));
                        Assert.That(after[index].startColor.a,Is.LessThanOrEqualTo(before[index].startColor.a));
                        Assert.That(after[index].startSize,Is.LessThan(before[index].startSize));
                    }
                }
            }
            finally{Object.DestroyImmediate(root);if(profile!=null)Object.DestroyImmediate(profile);}
        }

        [Test]
        public void SavedMeshesRenderTheSameSilhouetteAsTheirCpuChannels()
        {
            var fixture=new GameObject("Mesh GPU regression fixture");
            Material white=null;
            RenderTexture target=null;
            Texture2D pixels=null;
            RenderTexture previousTarget=RenderTexture.active;
            try
            {
                var cameraObject=new GameObject("Mesh GPU regression camera");
                cameraObject.transform.SetParent(fixture.transform,false);
                var camera=cameraObject.AddComponent<UnityEngine.Camera>();
                camera.enabled=false;camera.orthographic=true;camera.orthographicSize=1.1f;
                camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;camera.cullingMask=1<<31;
                camera.transform.position=new Vector3(1,.55f,-2.5f);camera.transform.LookAt(Vector3.zero);
                target=new RenderTexture(64,64,24,RenderTextureFormat.ARGB32);target.Create();
                pixels=new Texture2D(64,64,TextureFormat.RGB24,false);
                white=new Material(Shader.Find("Universal Render Pipeline/Unlit"));white.SetColor("_BaseColor",Color.white);
                var body=new GameObject("Mesh GPU regression body");body.layer=31;
                body.transform.SetParent(fixture.transform,false);
                var filter=body.AddComponent<MeshFilter>();body.AddComponent<MeshRenderer>().sharedMaterial=white;
                var rules=new GameRules(new GameDataDocument(AssetDatabase.LoadAssetAtPath<TextAsset>("Packages/com.elementallegion.shared/Data/gamedata.json").text));
                foreach(var definition in rules.Elements)
                {
                    Mesh asset=AssetDatabase.LoadAssetAtPath<ElementArtProfile>(M3SceneSetup.ArtFolder+"/"+definition.Id+".asset").Mesh;
                    var rebuilt=new Mesh();
                    try
                    {
                        rebuilt.vertices=asset.vertices;rebuilt.normals=asset.normals;rebuilt.tangents=asset.tangents;
                        rebuilt.uv=asset.uv;rebuilt.colors=asset.colors;rebuilt.triangles=asset.triangles;rebuilt.bounds=asset.bounds;
                        filter.sharedMesh=asset;
                        bool[] expected=Silhouette(camera,target,pixels);
                        filter.sharedMesh=rebuilt;
                        bool[] actual=Silhouette(camera,target,pixels);
                        Assert.That(actual,Is.EqualTo(expected),definition.Id+"의 CPU 채널과 GPU 형상이 다릅니다.");
                    }
                    finally{filter.sharedMesh=null;Object.DestroyImmediate(rebuilt);}
                }
            }
            finally
            {
                RenderTexture.active=previousTarget;
                Object.DestroyImmediate(fixture);
                if(pixels!=null)Object.DestroyImmediate(pixels);
                if(target!=null){target.Release();Object.DestroyImmediate(target);}
                if(white!=null)Object.DestroyImmediate(white);
            }
        }

        private static bool[] Silhouette(UnityEngine.Camera camera,RenderTexture target,Texture2D pixels)
        {
            RenderPipeline.SubmitRenderRequest(camera,new RenderPipeline.StandardRequest{destination=target});
            RenderTexture.active=target;pixels.ReadPixels(new Rect(0,0,64,64),0,0);pixels.Apply();
            Color32[] colors=pixels.GetPixels32();var mask=new bool[colors.Length];
            int visible=0;
            for(int index=0;index<colors.Length;index++)
            {
                mask[index]=colors[index].r>20;
                if(mask[index])visible++;
            }
            Assert.That(visible,Is.GreaterThan(0),"검증 카메라가 메시를 보지 못했습니다.");
            return mask;
        }
    }
}

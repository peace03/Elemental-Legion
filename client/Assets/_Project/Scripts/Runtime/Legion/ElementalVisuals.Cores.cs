using System;
using ElementalLegion.Shared.Net;
using ElementalLegion.Shared.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace ElementalLegion.Client.Legion
{
    /// <summary>
    /// 바닥 원소핵 시안(요청 9번). 기본값 Current는 기존 표현 그대로다.
    /// ponytail: 시안용이라 메시·재질을 실행 중에 만든다. 확정 구현에서 에셋과 프리팹 참조로 옮긴다.
    /// </summary>
    public sealed partial class ElementalVisuals
    {
        internal enum CoreStyle { Current, Cluster, Orbit, Beacon }

        [SerializeField, Tooltip("원소핵 시안입니다. Current는 기존 표현입니다.")] private CoreStyle coreStyle;
        [SerializeField, Min(1), Tooltip("만료 경고를 시작하는 남은 시간(초)입니다.")] private float coreWarningSeconds = 10;
        private float coreTickSeconds;

        internal float? CoreClock;

        private const int CorePartCount = 6;
        private Mesh[] coreMeshes;
        private Material[] coreMaterials;
        private Matrix4x4[][] coreMatrices;
        private readonly int[] coreCounts = new int[CorePartCount];
        private CoreStyle builtStyle;

        internal void SetCoreStyle(CoreStyle style) => coreStyle = style;

        private void RenderCores(GameplayFrame frame)
        {
            if (coreStyle == CoreStyle.Current)
            {
                foreach (CoreView core in frame.Cores)
                    matrices[17][counts[17]++] = Matrix4x4.TRS(
                        new Vector3(core.Position.X, GroundHeight(core.Position.X, core.Position.Y) + 0.7f + Mathf.Sin(Time.time * 2 + core.Id) * 0.1f, core.Position.Y),
                        Quaternion.Euler(0, Time.time * 40, 15), Vector3.one * coreSize);
                return;
            }
            BuildCoreAssets();
            Array.Clear(coreCounts, 0, coreCounts.Length);
            float time = CoreClock ?? Time.time;
            foreach (CoreView core in frame.Cores)
            {
                float remaining = Mathf.Max(0, (core.EndTick - frame.Tick) * coreTickSeconds);
                bool warning = remaining < coreWarningSeconds;
                float urgency = warning ? 1 - remaining / coreWarningSeconds : 0;
                // 수량 단계: 1 / 2~4 / 5~12 / 13 이상
                int tier = core.Amount <= 1 ? 0 : core.Amount <= 4 ? 1 : core.Amount <= 12 ? 2 : 3;
                var ground = new Vector3(core.Position.X, GroundHeight(core.Position.X, core.Position.Y), core.Position.Y);
                float bob = Mathf.Sin(time * 2 + core.Id) * .08f;
                if (coreStyle == CoreStyle.Cluster) Cluster(core.Id, tier, ground, bob, time, warning, urgency);
                else if (coreStyle == CoreStyle.Orbit) Orbit(core.Id, tier, ground, bob, time, warning, urgency);
                else Beacon(core.Id, tier, ground, bob, time, warning, urgency);
            }
            for (int part = 0; part < CorePartCount; part++) DrawCorePart(part);
        }

        // 시안 A: 수량만큼 결정이 늘어나는 결정 무더기. 만료 직전에는 붉은 결정으로 점멸한다.
        private void Cluster(int id, int tier, Vector3 ground, float bob, float time, bool warning, float urgency)
        {
            bool alert = warning && Mathf.Repeat(time * Mathf.Lerp(2, 6, urgency), 1) < .6f;
            int body = alert ? 1 : 0;
            float size = coreSize * (.95f + tier * .1f);
            AddCorePart(body, ground + Vector3.up * (.75f + bob), Quaternion.Euler(0, time * 30 + id * 47, 8), Vector3.one * size);
            int shards = tier * 2;
            for (int index = 0; index < shards; index++)
            {
                float angle = index * Mathf.PI * 2 / shards + id;
                var offset = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * (size * .85f);
                Quaternion lean = Quaternion.AngleAxis(32, Vector3.Cross(Vector3.up, offset));
                AddCorePart(body, ground + offset + Vector3.up * (.24f * size), lean, new Vector3(.45f, .55f, .45f) * size);
            }
            AddCorePart(alert ? 3 : 2, ground + Vector3.up * .04f, Quaternion.Euler(90, 0, 0), Vector3.one * (size * 3.1f));
        }

        // 시안 B: 빛나는 구체와 궤도 고리. 고리 수·구체 크기가 수량, 줄어드는 붉은 바닥 고리가 남은 시간이다.
        private void Orbit(int id, int tier, Vector3 ground, float bob, float time, bool warning, float urgency)
        {
            float size = coreSize * (.75f + tier * .13f);
            Vector3 center = ground + Vector3.up * (.85f + bob);
            AddCorePart(0, center, Quaternion.identity, Vector3.one * size);
            int rings = 1 + Mathf.Min(tier, 2);
            for (int index = 0; index < rings; index++)
                AddCorePart(1, center, Quaternion.Euler(0, time * (70 + index * 25) + index * 120 + id * 31, 0) * Quaternion.Euler(26 + index * 24, 0, 0),
                    Vector3.one * (size * (.95f + index * .14f)));
            AddCorePart(2, ground + Vector3.up * .04f, Quaternion.Euler(90, 0, 0), Vector3.one * (size * 3.4f));
            if (!warning) return;
            // 남은 시간에 비례해 구체 쪽으로 조여든다.
            AddCorePart(3, ground + Vector3.up * .08f, Quaternion.identity, Vector3.one * Mathf.Lerp(1.7f, .55f, urgency));
            if (Mathf.Repeat(time * Mathf.Lerp(2, 6, urgency), 1) < .5f)
                AddCorePart(4, center, Quaternion.identity, Vector3.one * (size * 1.08f));
        }

        // 시안 C: 작은 보석 위로 선 빛기둥. 기둥 높이·굵기가 수량, 붉은 점멸 기둥이 만료 경고다.
        private void Beacon(int id, int tier, Vector3 ground, float bob, float time, bool warning, float urgency)
        {
            bool visible = !warning || Mathf.Repeat(time * Mathf.Lerp(2, 6, urgency), 1) < .6f;
            float size = coreSize * (.8f + tier * .1f);
            AddCorePart(warning ? 1 : 0, ground + Vector3.up * (.65f + bob), Quaternion.Euler(0, time * 60 + id * 47, 0), new Vector3(size, size * 1.25f, size));
            AddCorePart(warning ? 3 : 2, ground + Vector3.up * .04f, Quaternion.Euler(90, 0, 0), Vector3.one * (1.5f + tier * .35f));
            if (!visible) return;
            float half = 2f + tier * .8f;
            AddCorePart(warning ? 5 : 4, ground + Vector3.up * half, Quaternion.identity, new Vector3(.4f + tier * .09f, half, .4f + tier * .09f));
        }

        private void AddCorePart(int part, Vector3 position, Quaternion rotation, Vector3 scale)
        {
            if (coreCounts[part] < coreMatrices[part].Length)
                coreMatrices[part][coreCounts[part]++] = Matrix4x4.TRS(position, rotation, scale);
        }

        private void DrawCorePart(int part)
        {
            for (int offset = 0; offset < coreCounts[part]; offset += draw.Length)
            {
                int count = Math.Min(draw.Length, coreCounts[part] - offset);
                Array.Copy(coreMatrices[part], offset, draw, 0, count);
                Graphics.DrawMeshInstanced(coreMeshes[part], 0, coreMaterials[part], draw, count, null, ShadowCastingMode.Off, false, gameObject.layer, targetCamera);
            }
        }

        private void BuildCoreAssets()
        {
            if (coreMaterials != null && builtStyle == coreStyle) return;
            ReleaseCoreAssets();
            builtStyle = coreStyle;
            coreMeshes = new Mesh[CorePartCount];
            coreMaterials = new Material[CorePartCount];
            coreMatrices = new Matrix4x4[CorePartCount][];
            // 핵 하나가 한 부품을 최대 7개(결정 무더기) 쓴다.
            for (int index = 0; index < CorePartCount; index++) coreMatrices[index] = new Matrix4x4[GameplayCodec.MaxObjects * 7];
            Mesh quad = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            if (coreStyle == CoreStyle.Cluster)
            {
                Mesh gem = Gem();
                Part(0, gem, Solid(new Color(1f, .66f, .08f), 4));
                Part(1, gem, Solid(new Color(1f, .10f, .05f), 4));
                Part(2, quad, Additive(new Color(.55f, .36f, .05f), 1));
                Part(3, quad, Additive(new Color(.9f, .07f, .03f), 1));
            }
            else if (coreStyle == CoreStyle.Orbit)
            {
                Mesh sphere = Resources.GetBuiltinResource<Mesh>("New-Sphere.fbx");
                Mesh torus = Torus(.82f, .045f);
                Part(0, sphere, Solid(new Color(.14f, .95f, .66f), 0));
                Part(1, torus, Solid(new Color(.55f, 1f, .82f), 3));
                Part(2, quad, Additive(new Color(.08f, .65f, .42f), 1));
                Part(3, Torus(1, .07f), Solid(new Color(1f, .12f, .06f), 3));
                Part(4, sphere, Solid(new Color(1f, .12f, .05f), 0));
            }
            else
            {
                Mesh cylinder = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");
                Mesh gem = Gem();
                Part(0, gem, Solid(new Color(.78f, .86f, 1f), 4));
                Part(1, gem, Solid(new Color(1f, .14f, .08f), 4));
                Part(2, quad, Additive(new Color(.7f, .64f, .42f), 1));
                Part(3, quad, Additive(new Color(1f, .08f, .03f), 1));
                Part(4, cylinder, Additive(new Color(1.05f, .92f, .52f), 2));
                Part(5, cylinder, Additive(new Color(2f, .14f, .05f), 2));
            }
        }

        private void Part(int part, Mesh mesh, Material material) { coreMeshes[part] = mesh; coreMaterials[part] = material; }

        private static Material NewMaterial(string shader)
        {
            Shader found = Shader.Find(shader);
            if (found == null) throw new InvalidOperationException(shader + " 셰이더가 없습니다.");
            return new Material(found) { enableInstancing = true, hideFlags = HideFlags.HideAndDontSave };
        }

        private static Material Solid(Color color, int mode)
        {
            Material material = NewMaterial("ElementalLegion/CoreGlow");
            material.SetColor("_Color", color);
            material.SetFloat("_Mode", mode);
            material.renderQueue = (int)RenderQueue.Geometry;
            return material;
        }

        private static Material Additive(Color color, int mode)
        {
            Material material = NewMaterial("ElementalLegion/CoreGlow");
            material.SetColor("_Color", color);
            material.SetFloat("_Mode", mode);
            material.SetFloat("_Dst", (float)BlendMode.One);
            material.SetFloat("_ZWrite", 0);
            return material;
        }

        // 높이 1.5, 폭 1의 육각 쌍뿔. 면마다 정점을 따로 둬 법선이 평평하다.
        private static Mesh Gem()
        {
            const int sides = 6;
            var vertices = new Vector3[sides * 6];
            var triangles = new int[sides * 6];
            for (int index = 0; index < sides; index++)
            {
                float u = index * Mathf.PI * 2 / sides, v = (index + 1) * Mathf.PI * 2 / sides;
                var a = new Vector3(Mathf.Cos(u) * .5f, 0, Mathf.Sin(u) * .5f);
                var b = new Vector3(Mathf.Cos(v) * .5f, 0, Mathf.Sin(v) * .5f);
                new[] { a, Vector3.up * .75f, b, b, Vector3.down * .75f, a }.CopyTo(vertices, index * 6);
            }
            for (int index = 0; index < triangles.Length; index++) triangles[index] = index;
            var mesh = new Mesh { name = "Core gem", vertices = vertices, triangles = triangles, hideFlags = HideFlags.HideAndDontSave };
            mesh.RecalculateNormals();
            return mesh;
        }

        private static Mesh Torus(float radius, float tube)
        {
            const int around = 48, across = 8;
            var vertices = new Vector3[around * across];
            var triangles = new int[around * across * 6];
            for (int i = 0; i < around; i++)
                for (int j = 0; j < across; j++)
                {
                    float u = i * Mathf.PI * 2 / around, v = j * Mathf.PI * 2 / across;
                    float r = radius + Mathf.Cos(v) * tube;
                    vertices[i * across + j] = new Vector3(Mathf.Cos(u) * r, Mathf.Sin(v) * tube, Mathf.Sin(u) * r);
                    int a = i * across + j, b = (i + 1) % around * across + j;
                    int c = i * across + (j + 1) % across, d = (i + 1) % around * across + (j + 1) % across;
                    new[] { a, c, b, b, c, d }.CopyTo(triangles, a * 6);
                }
            var mesh = new Mesh { name = "Core ring", vertices = vertices, triangles = triangles, hideFlags = HideFlags.HideAndDontSave };
            mesh.RecalculateNormals();
            return mesh;
        }

        private void ReleaseCoreAssets()
        {
            if (coreMaterials == null) return;
            foreach (Material material in coreMaterials) if (material != null) DestroyImmediate(material);
            foreach (Mesh mesh in coreMeshes) if (mesh != null && mesh.name.StartsWith("Core ")) DestroyImmediate(mesh);
            coreMaterials = null;
        }

        private void OnDestroy() => ReleaseCoreAssets();
    }
}

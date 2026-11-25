using UnityEngine;

namespace ElementalLegion.Client.Legion
{
    public sealed partial class ElementalVisuals
    {
        internal const string CosmicBodyShader = "ElementalLegion/ElementCosmicBody";
        private const float CosmicDiameterPerFootprint = 2.35f;
        private static readonly int CosmicTime = Shader.PropertyToID("_CosmicTime");
        private static readonly int CosmicScale = Shader.PropertyToID("_CosmicScale");
        private Mesh cosmicBodyMesh;
        [System.NonSerialized] private Material[] cosmicBodyMaterials;
        private MaterialPropertyBlock cosmicBodyProperties;

        private void InitializeCosmicBodies()
        {
            if (!SystemInfo.supportsInstancing) return;
            for (int element = 0; element < profiles.Length; element++)
            {
                Material material = profiles[element].ProceduralUnitBody;
                if (material == null) continue;
                if (material.shader.name != CosmicBodyShader || !material.shader.isSupported || !material.enableInstancing)
                {
                    Debug.LogWarning($"{profiles[element].ElementId}의 절차적 본체 재질을 그릴 수 없어 기존 본체를 사용합니다.", this);
                    continue;
                }
                cosmicBodyMaterials ??= new Material[profiles.Length];
                cosmicBodyMaterials[element] = material;
            }
            if (cosmicBodyMaterials == null) return;

            cosmicBodyMesh = new Mesh
            {
                name = "Element Cosmic Body Quad",
                hideFlags = HideFlags.HideAndDontSave,
                vertices = new[] { new Vector3(-.5f, -.5f), new Vector3(-.5f, .5f),
                    new Vector3(.5f, .5f), new Vector3(.5f, -.5f) },
                triangles = new[] { 0, 1, 2, 0, 2, 3 },
                // 쿼드가 회전하고 커져도 모서리를 포함하도록 모든 축의 컬링 범위를 넓힌다.
                bounds = new Bounds(Vector3.zero, Vector3.one * 2.05f)
            };
            cosmicBodyMesh.UploadMeshData(true);
            cosmicBodyProperties = new MaterialPropertyBlock();
        }

        private void CopyCosmicBodyBatch(int element, int start, int count)
        {
            for (int index = 0; index < count; index++)
            {
                int source = start + index;
                Vector3 center = matrices[element][source].GetColumn(3);
                float diameter = bodyFootprints[element][source] * CosmicDiameterPerFootprint;
                draw[index] = Matrix4x4.TRS(center, Quaternion.identity, Vector3.one * diameter);
                Vector4 action = bodyActionStates[element][source];
                uint hash = unchecked((uint)bodyUnitIds[element][source] * 2654435761u);
                action.w = (hash & 0xffffu) / 65535f;
                drawBodyActions[index] = action;
            }
        }

        private Bounds ProjectedCosmicBodyBounds(int element, int unit, float scale)
        {
            Vector3 center = matrices[element][unit].GetColumn(3);
            // 후광의 가장자리까지 포함하면 번호판이 실제 몸체보다 너무 멀어져 중심 형태까지만 잡는다.
            float radius = bodyFootprints[element][unit] * CosmicDiameterPerFootprint * Mathf.Clamp(scale, .7f, 1.25f) * .43f;
            var axes = targetCamera.transform;
            Vector3 diagonal = (axes.right + axes.up) * radius;
            var bounds = new Bounds(targetCamera.WorldToScreenPoint(center - diagonal), Vector3.zero);
            bounds.Encapsulate(targetCamera.WorldToScreenPoint(center + diagonal));
            return bounds;
        }

        private void ReleaseCosmicBodies()
        {
            if (cosmicBodyMesh != null)
            {
                if (Application.isPlaying) Destroy(cosmicBodyMesh);
                else DestroyImmediate(cosmicBodyMesh);
            }
            cosmicBodyMesh = null;
            cosmicBodyProperties = null;
            cosmicBodyMaterials = null;
        }
    }
}

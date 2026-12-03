using UnityEditor;
using UnityEngine;

namespace ElementalLegion.Client.Editor
{
    /// <summary>
    /// 바람 회오리 FBX의 bounds를 수평으로 넓힌다. 셰이더의 상단 지연(_UnitBodyLag)은 CPU 컬링이 모르기 때문이다.
    /// 서브메시 bounds는 실제 몸체 크기를 유지한다. 지연 상한(windMaxLag)을 크게 올리면 여백도 함께 늘린다.
    /// </summary>
    internal sealed class ElementWindImport : AssetPostprocessor
    {
        private const float LagMargin = .9f; // 물체 단위, 한쪽 방향

        public override uint GetVersion() => 1;

        private void OnPostprocessModel(GameObject model)
        {
            if (!assetPath.StartsWith("Assets/_Project/Art/Elements/Wind/")) return;
            foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>(true))
            {
                Bounds bounds = filter.sharedMesh.bounds;
                bounds.Expand(new Vector3(LagMargin * 2, 0, LagMargin * 2));
                filter.sharedMesh.bounds = bounds;
            }
        }
    }
}

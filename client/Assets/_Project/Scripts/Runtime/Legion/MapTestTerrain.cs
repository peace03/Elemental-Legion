using UnityEngine;

namespace ElementalLegion.Client.Legion
{
    /// <summary>MapTest의 1m 높이 격자를 한 종류의 메시로 덮고, 같은 높이를 군단 표시에 연결한다.</summary>
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class MapTestTerrain : MonoBehaviour
    {
        private const int MapSize = 1680;
        private const int TileSize = 56;
        private const string TilesName = "Basalt tiles";
        [SerializeField, Tooltip("56m 정사각형을 1m 간격으로 나눈 공용 메시입니다.")] private Mesh tile;
        [SerializeField, Tooltip("월드 좌표에서 R16 높이를 읽는 지면 재질입니다.")] private Material surface;

        [Header("용암 반사광")]
        [SerializeField, ColorUsage(false, true), Tooltip("열린 용암이 시설·유닛의 아래쪽 면에 비추는 빛의 색입니다.")]
        private Color lavaBounceColor = new(1f, .35f, .06f);
        [SerializeField, Range(0, 3), Tooltip("용암 반사광의 세기입니다. 0이면 계산을 끕니다.")] private float lavaBounceStrength = 1.2f;
        [SerializeField, Range(.5f, 10), Tooltip("지면에서 이 높이(m)까지 반사광이 줄어들며 닿습니다.")] private float lavaBounceHeight = 5;
        [SerializeField, Range(0, 6), Tooltip("용암 지도를 번지게 읽는 밉 단계입니다. 3이면 약 8m, 4.5면 약 22m 범위의 용암을 모읍니다.")] private float lavaBounceBlurMip = 4.5f;

        private static readonly int HeatMapId = Shader.PropertyToID("_LavaHeatMap");
        private static readonly int GroundMapId = Shader.PropertyToID("_LavaGroundMap");
        private static readonly int HeatRectId = Shader.PropertyToID("_LavaHeatRect");
        private static readonly int BounceId = Shader.PropertyToID("_LavaBounce");
        private static readonly int GroundId = Shader.PropertyToID("_LavaGround");
        private static readonly int BounceColorId = Shader.PropertyToID("_LavaBounceColor");
        private GameObject tiles;

        private void OnEnable()
        {
            if (tile == null || surface == null) return;
            PrepareTiles();
            tiles.SetActive(true);
            PublishLavaBounce();
        }

        private void OnValidate()
        {
            if (isActiveAndEnabled && surface != null) PublishLavaBounce();
        }

        /// <summary>지면의 열린 용암과 높이를 전역으로 공개해 시설·유닛 셰이더가 용암 반사광을 계산하게 한다.</summary>
        private void PublishLavaBounce()
        {
            Shader.SetGlobalTexture(HeatMapId, surface.GetTexture("_FlowField"));
            Shader.SetGlobalTexture(GroundMapId, surface.GetTexture("_HeightMap"));
            Shader.SetGlobalVector(HeatRectId, new Vector4(0, 0, 1f / MapSize, 1f / MapSize));
            // 지면 셰이더의 HeightAt과 같은 변환이다: r * 9 - 4
            Shader.SetGlobalVector(GroundId, new Vector4(9, -4, 0, 0));
            Shader.SetGlobalVector(BounceId, new Vector4(lavaBounceStrength, lavaBounceHeight, lavaBounceBlurMip, 0));
            Shader.SetGlobalColor(BounceColorId, lavaBounceColor);
        }

        private void PrepareTiles()
        {
            if (tiles == null) tiles = transform.Find(TilesName)?.gameObject;
            if (tiles != null) return;
            tiles = new GameObject(TilesName) { hideFlags = HideFlags.HideInHierarchy | HideFlags.DontSave };
            tiles.transform.SetParent(transform, false);
            for (int z = 0; z < MapSize; z += TileSize)
            for (int x = 0; x < MapSize; x += TileSize)
            {
                var section = new GameObject($"Basalt {x}, {z}", typeof(MeshFilter), typeof(MeshRenderer))
                {
                    hideFlags = tiles.hideFlags,
                    layer = gameObject.layer
                };
                section.transform.SetParent(tiles.transform, false);
                section.transform.localPosition = new Vector3(x, 0, z);
                section.GetComponent<MeshFilter>().sharedMesh = tile;
                var renderer = section.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = surface;
                renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            }
        }

        private void OnDisable()
        {
            if (tiles != null) tiles.SetActive(false);
            // 다른 씬의 시설·유닛이 MapTest의 용암 지도를 읽지 않게 끈다.
            Shader.SetGlobalVector(BounceId, Vector4.zero);
        }

        private void OnDestroy()
        {
            if (tiles == null) return;
            if (Application.isPlaying) Destroy(tiles);
            else DestroyImmediate(tiles);
        }

        /// <summary>지면을 그릴 때 읽는 높이 텍스처를 발·명령 표식·클릭 투영에도 사용한다.</summary>
        public void Bind(ElementalVisuals visuals)
        {
            var height = surface.GetTexture("_HeightMap") as Texture2D;
            if (height == null || height.width != MapSize + 1 || height.height != MapSize + 1)
                throw new System.InvalidOperationException("MapTest 지면에는 1m마다 표본이 있는 1681×1681 높이 맵이 필요합니다.");
            PrepareTiles();
            visuals.SetPreviewGround(tiles, height, new Rect(0, 0, MapSize, MapSize), -4, 5, hasSurroundingPlane: false);
        }
    }
}

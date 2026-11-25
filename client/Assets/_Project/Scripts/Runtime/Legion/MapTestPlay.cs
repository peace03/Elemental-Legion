using ElementalLegion.Client.Bootstrap;
using UnityEngine;

namespace ElementalLegion.Client.Legion
{
    /// <summary>MapTest의 편집용 카메라를 실제 군단 클라이언트와 교대한다.</summary>
    public sealed class MapTestPlay : MonoBehaviour
    {
        [SerializeField, Tooltip("Play가 시작되면 끌 편집용 카메라입니다.")] private GameObject previewCamera;
        [SerializeField, Tooltip("군단 표시와 입력을 담당하는 씬의 LegionClient 프리팹입니다.")] private ElementalVisuals client;
        [SerializeField, Tooltip("유닛과 표식을 놓을 지면입니다. 우주 맵에서는 비워 둡니다.")] private MapTestTerrain terrain;
        [SerializeField, Range(0, ushort.MaxValue), Tooltip("로컬 데모 서버의 UDP 포트입니다. 0이면 자동 접속을 끕니다.")]
        private int localPreviewPort;
        private ClientBootstrap bootstrap;

        private void Awake()
        {
            if (previewCamera == null || client == null ||
                (localPreviewPort != 0 && !client.TryGetComponent(out bootstrap)))
            {
                Debug.LogError("MapTestPlay에 편집용 카메라와 ClientBootstrap이 있는 LegionClient를 연결하세요.", this);
                enabled = false;
                return;
            }

            previewCamera.SetActive(false);
            client.gameObject.SetActive(true);
            if (terrain != null) terrain.Bind(client);
        }

        private void Start()
        {
            if (bootstrap != null) bootstrap.ConnectLocalPreview(localPreviewPort);
        }
    }
}

# 미니맵 카메라 시야 테두리

- 메인 전장과 MapTest는 같은 전투 HUD를 사용한다. 화면 네 모서리를 월드의 이동 기준면에 투영하고 미니맵의 XZ 좌표로 변환해 네 변을 그린다.
- 카메라 이동과 줌이 끝난 뒤 HUD를 갱신한다. 별도 그래픽으로 테두리만 갱신하고 기존 미니맵의 마스크를 사용한다. 테두리는 입력을 받지 않고, 색과 두께는 CombatHud 인스펙터에서 조절한다.
- Editor에서 카메라 이동과 확대에 따라 표시가 바뀌며, 미니맵을 초기화하면 테두리가 사라지는지 확인한다.

2026-11-26에 Unity의 [카메라 투영 API](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Camera.ViewportPointToRay.html)와 [지면 교차 API](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Plane.Raycast.html)를 확인했다. [UnitySimpleMiniMap](https://github.com/bilal-arikan/UnitySimpleMiniMap)은 Unity 6에서 uGUI 좌표 변환을 제공한다. [Map and Minimap](https://assetstore.unity.com/packages/tools/gui/map-and-minimap-187588)은 Unity Asset Store 표준 라이선스로 배포하는 전체 지도 도구다. 기존 HUD에 좌표계와 마스크가 있어 Unity API와 프로젝트 코드로 테두리만 추가한다.

## 검증

- Unity Editor 컴파일과 카메라·미니맵·HUD 관련 EditMode 테스트 29개가 통과했다. 전체 362개 중 360개가 통과했고 기존 조명 테스트 2개가 실패했다. [EditMode 결과](../../.artifacts/2026-11-26-minimap-camera-outline/editmode-final.json)
- 메인 `Legion` 씬의 카메라와 HUD를 사용한 Editor 프리뷰에서 이동·줌에 따른 테두리 변화, 기존 표식과의 구분, 지도 경계에서 잘리는 선을 확인했다. Unity 전장 Play는 실행하지 않았다. [기본 시야](../../.artifacts/2026-11-26-minimap-camera-outline/legion-main-minimap.png) · [이동 및 확대](../../.artifacts/2026-11-26-minimap-camera-outline/legion-pan-zoom-minimap.png) · [지도 경계](../../.artifacts/2026-11-26-minimap-camera-outline/legion-edge-minimap.png)

## 직사각형 표시

화면 네 모서리의 지면 좌표를 감싸는 직사각형을 그린다. 지도 가장자리에서는 직사각형을 지도 안으로 잘라 네 변을 유지한다. 원근 카메라에서도 네 모서리가 직각이고 이동·줌에 따라 위치와 크기가 갱신되는지 검사한다.

직사각형을 검사하는 회귀 테스트는 이전 구현에서 실패했고 수정 후 통과했다. 관련 EditMode 테스트 29개가 통과했고, 전체 검사에서 실패한 두 항목은 기존 조명 테스트와 같다. [EditMode 결과](../../.artifacts/2026-11-26-minimap-camera-outline/rectangle/editmode.json)

메인 전장 Editor 프리뷰에서 직사각형의 이동·축소와 지도 모서리에서 이어지는 네 변을 확인했다. [기본 시야](../../.artifacts/2026-11-26-minimap-camera-outline/rectangle/legion-main-minimap.png) · [이동 및 확대](../../.artifacts/2026-11-26-minimap-camera-outline/rectangle/legion-pan-zoom-minimap.png) · [지도 경계](../../.artifacts/2026-11-26-minimap-camera-outline/rectangle/legion-edge-minimap.png)

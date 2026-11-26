# 붕괴·빛·암흑 물질·중력·자기장 본체 검증

다섯 원소는 `ElementCosmicBody`의 인스턴스 배치에서 그린다. 원소별 HLSL이 균열, 방사광, 입자 후광, 강착 원반, 자기력선을 생성한다. 본체 재질에서 크기, 움직임 속도, HDR 발광을 조절한다. [구현 계획](../Plans/2026-11-24-procedural-cosmic-elements.md)

## 확인한 결과

- Unity 6000.6.0f1의 별도 Editor 프로젝트에서 RTX 3060 Ti와 Direct3D 11로 갤러리·개별 확대·동작 표본 44장을 렌더링했다. 최종 셰이더의 컴파일 메시지는 0건이다. 고정 카메라와 배치에서 시간을 바꿨을 때 다섯 원소의 픽셀 변화가 모두 확인됐다. [확대 캡처](../../.artifacts/procedural-cosmic-elements/render/shader-detail.png) · [움직임](../../.artifacts/procedural-cosmic-elements/render/motion.webp) · [프레임 비교 수치](../../.artifacts/procedural-cosmic-elements/render/motion-check.json)
- EditMode 315개가 통과했다. 다섯 프로필의 셰이더 분기, 투명 렌더 큐, 인스턴싱과 재질 참조를 검사했다. [테스트 결과](../../.artifacts/procedural-cosmic-elements/editmode.xml)
- 기존 전투 표시 경로에 28기를 투입해 100틱, 공격 121회의 표시를 확인했다. 혼전에서 붕괴의 가는 끝선과 자기장의 바깥 곡선은 다른 효과나 소유 표시와 겹치면 흐려진다. 빛의 외곽에서 색이 갈라지는 정도는 첨부 이미지보다 낮다. [전투 캡처](../../.artifacts/procedural-cosmic-elements/render/combat.png) · [전투 표본](../../.artifacts/procedural-cosmic-elements/render/combat.json)

검증은 Editor의 오프스크린 카메라에서 진행했다. Windows Player 빌드와 실사용 조작 검증은 미실행이다.

## 붕괴와 자기장의 최소 줌 보정

- 붕괴는 주 균열 세 갈래의 틈을 넓히고 어긋난 단면을 추가했다. 화면에서 작아질수록 단면과 짧은 모서리 반사의 대비가 높아진다.
- 자기장의 곡선 수를 약 16% 줄이고 선을 굵게 했다. 여러 선이 한 픽셀에 겹치는 부분은 두 가닥 중 한 가닥으로 부드럽게 전환한다.
- 실행 중인 MapTest의 카메라를 복제해 1920×1080, 화각 52도, 최대로 축소한 화면 반높이 22.49m에서 전후를 캡처했다. 두 원소 모두 시간을 바꾼 프레임에서 움직임을 확인했고 셰이더 컴파일 메시지는 0건이었다. [최소 줌 전후](../../.artifacts/element-rift-field-zoom/far-comparison.png) · [캡처 조건](../../.artifacts/element-rift-field-zoom/capture.json)

## 세로 균열과 자기장 밝기 보정

- 붕괴를 비스듬한 세로 균열로 교체했다. 양쪽 금빛 경계와 바깥으로 뻗는 잔가지, 틈 안쪽의 성운과 별은 HLSL로 그린다. 밝은 바탕 위에서 균열 옆 두 구간의 색 차이가 8비트 기준으로 최대 1이었다. [확대 화면](../../.artifacts/element-cosmic-tear/detail.png) · [배경 비교 수치](../../.artifacts/element-cosmic-tear/image-check.json)
- 자기장은 좌우의 두 주요 곡선을 밝은 은청색으로 강조했다. 편집 모드에서 이전에 측정한 MapTest 최대 축소 설정을 재현해 형상과 움직임을 확인했다. 셰이더 컴파일 메시지는 0건이었다. [최소 줌 전후](../../.artifacts/element-cosmic-tear/far-comparison.png) · [캡처 조건](../../.artifacts/element-cosmic-tear/capture.json)
- 붕괴의 카메라 색 텍스처 입력과 관련 C# 경로를 제거했다. 원소 본체와 재질을 검사하는 EditMode 테스트 17개가 통과했다. [테스트 결과](../../.artifacts/element-cosmic-tear/editmode.xml)

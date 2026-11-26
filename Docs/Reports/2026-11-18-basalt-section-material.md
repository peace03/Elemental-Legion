# 본진 앞 현무암 대표 구간의 재질

Unity Editor에서 전장에 접속한 뒤 `Elemental Legion → Art → Preview Basalt Section A`를 실행하면 본진 앞 112×72m 구간에 [원시 지각 프리팹](../../client/Assets/_Project/Prefabs/PrimordialBasalt.prefab)이 나타난다. 중앙을 대각선으로 가로지르던 평탄한 띠를 걷어내고, 방향이 서로 다른 암반과 얕은 분지를 배치했다. 왼쪽 파단면과 오른쪽 아래 용암 틈은 보존했다.

[지면 셰이더](../../client/Assets/_Project/Shaders/PrimordialBasalt.shader)는 월드 XZ 좌표의 돌결을 세 가지 크기로 계산하고 마루와 화산재의 광택을 구분한다. 프로젝트의 URP 조명·그림자 관례를 사용한 자체 구현이다. 같은 최소 줌에서 촬영한 셰이더 적용 화면과 단색 대조 화면, 다섯 목적지 이동 기록은 `.artifacts/terrain-baseline-20261118/primordial/verified/`에 보관한다. 이전 회색 시안의 화면은 `.artifacts/terrain-baseline-20261118/ridge3/delivered/`에 있다.

## A 시안에서 다시 만든 암판과 용암

군단 아래는 넓은 판으로 두고 왼쪽에는 중간중간 끊기는 파단면을 겹쳤다. 오른쪽 아래에는 얇은 껍질이 벌어진 바닥을 남겼다. 메시는 높이 맵과 같은 격자를 사용한다. [게임 카메라와 A안 비교](../../.artifacts/terrain-baseline-20261118/plateA/compare.jpg)

표면에는 A안의 암석을 참고해 만든 구간 고유의 돌결, 반복 가능한 미세 질감, Rock Face 04의 단면 노멀을 겹쳤다. 구간 질감의 알파 채널에는 현재 높이 맵에서 열두 방향으로 계산한 차폐도를 기록했다. 용암에서는 사용자가 제공한 `getDistortedTexture`의 두 위상과 국소 기울기 계산, `blackbody`의 온도색 수식을 HLSL로 구현했다. Shadertoy의 외부 노이즈 버퍼는 프로젝트의 3옥타브 노이즈로 대체했고, 이동 방향은 이 지형의 흐름 지도를 사용한다.

1920×1080, 카메라 직교 반높이 30m에서 [발광을 끈 화면](../../.artifacts/terrain-baseline-20261118/plateA/verified/no-emission.png)과 [용암이 흐르는 영상](../../.artifacts/terrain-baseline-20261118/plateA/verified/flow.mp4)을 기록했다. 수직 표본 201,600개와 카메라 방향 표본 8,064개가 모두 지면에 닿았다. 군단이 다섯 목적지에 도착했을 때 위치 오차는 최대 0.076m였다.

## 이전 시도의 용암 흐름

이전 시도에서는 높이 맵에서 여러 폭의 오목한 골을 추출하고 오른쪽 아래의 벌어진 바닥을 포함했다. 빨강 채널은 용암의 노출 정도이고 초록·파랑 채널은 골을 따라 흐르는 방향이다. 밝은 무늬가 움직이는 동안 암판의 가장자리는 고정된다.

최소 줌에서 카메라를 고정하고 1920×1080으로 약 7초간 119프레임을 촬영했다. [영상](../../.artifacts/terrain-baseline-20261118/flow4/verified/minimum-flow.mp4)과 [원본 화면](../../.artifacts/terrain-baseline-20261118/flow4/verified/minimum.png)에서 확인할 수 있다. 지면을 수직으로 검사한 201,600개 지점과 카메라 방향으로 검사한 8,064개 지점에서 누락이 없었다. 군단은 용암 노출부를 포함한 다섯 목적지에 모두 도착했다.

## 오른쪽 아래 주름 합류부

구간 중심에서 동쪽 31m, 남쪽 16m 지점의 껍질을 비대칭으로 벌리고, 그 사이에 양쪽 턱보다 낮은 바닥을 만들었다. 한쪽에서 식은 껍질이 바닥 일부를 덮는다. 발광은 경사진 벽에서 줄이고 안쪽에 집중시켰다.

직교 카메라 반높이 30m에서 회색 단색, 발광을 끈 재질, 발광을 켠 재질을 같은 위치에서 촬영했다. 회색만으로도 입구의 폭 변화와 바깥 턱이 보인다. 작은 안쪽 암편과 확대 시 턱에 남는 계단 모양은 `.artifacts/terrain-baseline-20261118/aperture/verified/`의 원본과 비교 이미지에서 확인할 수 있다. 지면 201,600칸에서 표면을 찾았고, 최소 줌 방향의 8,064개 표본에서 클릭 오차는 모두 1mm 미만이었다. 군단은 틈 바닥을 포함한 다섯 목적지를 통과했다.

## 재조형한 맵의 4단계 재질

[현무암 재질](../../client/Assets/_Project/Materials/BasaltFlowSurfaceA.mat)은 3단계 메시와 높이 맵을 공유한다. 메시에 표면 좌표(UV)를 추가해 2K 텍스처 세 장을 같은 위치에 맞췄다. 색 텍스처의 알파 채널로 재가 쌓인 곳의 반사를 줄이고 오른쪽 용암 주름의 마루에는 약한 광택을 남겼다. Rock Face 04에서 가져온 미세한 돌결을 겹치고, 잔열은 골 일부에만 가늘게 이어지다 끊어지도록 했다.

최소 줌의 잔열 켜짐·꺼짐 비교, 확대 화면, 군단 횡단 영상과 좌표 기록은 `.artifacts/terrain-baseline-20261118/sculpt4/final/`에 있다. 본진 왼쪽 평지에 선처럼 보이던 잔열은 제거했다. 가장 가까운 줌에서는 오른쪽 고랑의 어두운 가장자리에 계단 모양이 일부 보인다.

## 3단계 회색 지형

[3단계 회색 지형](../../client/Assets/_Project/Prefabs/BasaltFlowStudy.prefab)은 Rock Face 04에서 복원한 높이를 바탕으로 왼쪽 암판에 기울어진 윗면과 깨져 내려앉은 앞턱을 만들었다. 오른쪽 아래에는 휘어지면서 일부가 주변 바위에 묻히는 용암 주름을 조형했다. 최소 줌에서 뒤쪽 지면도 클릭할 수 있도록 카메라를 등지는 급경사를 완화했다.

최종 화면과 다섯 목적지를 잇는 이동 기록은 `.artifacts/terrain-baseline-20261118/sculpt3/verified/`에 보관한다. Unity에서 0.2m 격자 201,600칸의 중심마다 지면을 찾았고, 최소 줌 카메라 방향으로 1m 간격의 8,064점을 투영해 목표 위치와의 최대 차이가 0.2mm 미만임을 확인했다. 이전 회색 시안은 `.artifacts/terrain-baseline-20261118/redo3/reviewed/`에 남아 있다.

## 재조형 전 4단계의 재질

[BasaltSectionA 재질](../../client/Assets/_Project/Materials/BasaltSectionA.mat)은 URP/Lit를 사용한다. 세 장의 2048×2048 텍스처는 대표 구간 전체에서 같은 좌표를 쓴다.

| 텍스처 | 사용한 채널 |
| --- | --- |
| [색과 매끄러움](../../client/Assets/_Project/Art/VolcanicMeshes/Stage4BasaltV2BaseSmooth.png) | RGB는 암판과 재의 색, 알파는 매끄러움이다. 재가 쌓인 곳은 반사가 약하다. |
| [표면 방향](../../client/Assets/_Project/Art/VolcanicMeshes/Stage4BasaltV2Normal.png) | 깨진 단면, 주름, 기공의 방향에 따라 빛을 받도록 노멀 맵에 기록했다. |
| [잔열과 세부 요철](../../client/Assets/_Project/Art/VolcanicMeshes/Stage4BasaltV2EmissionDetail.png) | RGB는 잔열 강도, 알파는 세부 노멀의 강도다. 재질의 Emission Color로 잔열의 색과 밝기를 조절한다. |

프로젝트에서 보유한 Poly Haven의 Rock Face 04 표면과 기존에 생성한 현무암 이미지를 재사용했다. [CC0 원본 기록](../third-party.md) · [현무암 이미지 제작 기록](2026-11-18-walkable-volcanic-ground.md)

## 확인 조건

로컬 일반 월드의 본진 좌표는 X=656, Z=336이다. 1920×1080 실제 게임 화면에서 카메라 직교 반높이 30m로 잔열을 켜고 끈 뒤, 20.83m와 10m에서도 촬영했다. 카메라를 좌우로 이동하는 검토 영상은 넓은 시점과 중간 시점을 각각 65프레임씩 담았다. 캡처와 영상은 `.artifacts/terrain-baseline-20261118/stage4/`에 보관한다.

# MapTest 부채꼴 화산 평원

본진 앞에서는 먹회색 암판을 넓게 남겼다. 화면 오른쪽으로 갈수록 용암이 밀려 접힌 주름이 겹치고, 일부 틈에서만 적주황빛이 비친다. 중앙 교전지에는 방향이 다른 흐름이 만나고, 외곽에는 재가 쌓인 완만한 등성이가 이어진다. [Unity 씬](../../client/Assets/_Project/Scenes/Preview/MapTest.unity) · [제작 계획](../Plans/2026-11-19-maptest-lava-fan.md)

## 구도와 표면

두 시안에는 같은 본진과 분대를 같은 크기와 위치로 합성했다. 세 단계의 회색과 잔열색으로 용암의 진행 방향, 등성이와 균열의 횡단 위치를 표시했다. 축소 화면에서는 A의 넓은 암판과 오른쪽에 겹친 띠가 남고, B에서는 분화구 둘레의 원호가 먼저 눈에 들어온다. 사용자가 선택한 A를 실제 지형에 적용했다. [A 원본](../Art/Concepts/2026-11-19-maptest/A-1920.png) · [B 원본](../Art/Concepts/2026-11-19-maptest/B-1920.png) · [축소 비교](../Art/Concepts/2026-11-19-maptest/comparison-480.png)

전후 비교는 1920×1080에서 월드 X656, Z355.5를 향해 촬영했다. 카메라 높이 48m, 후방 거리 25m, 직교 반높이 30m로 가로 106.67m가 보인다. 두 캡처에 같은 80번째 서버 시뮬레이션 틱의 야전 분대원 8기, 수비대 4기, 본진과 HUD를 그렸다. [변경 전](../../.artifacts/maptest-fan/before-hud.png) · [변경 후](../../.artifacts/maptest-fan/after-hud.png) · [나란히 보기](../../.artifacts/maptest-fan/before-after.jpg)

회색 모드에서는 한 방향광 아래 암판과 등성이의 큰 기울기를 확인했다. 발광을 끈 재질에서는 넓고 무광인 암판, 가는 반사광이 걸리는 주름, 돌결과 반사가 약한 잿빛 골이 드러난다. 깨진 단면에는 프로젝트에 있는 Rock Face 04의 색·노멀·거칠기 지도를 사용했다. 고정된 암석 가장자리 안쪽의 열빛과 지면 위의 넓은 구름 그림자만 천천히 변한다. [회색 지형](../../.artifacts/maptest-fan/grey-hud.png) · [발광을 끈 재질](../../.artifacts/maptest-fan/noemission-hud.png) · [단계별 비교](../../.artifacts/maptest-fan/material-stages.jpg) · [Rock Face 04](https://polyhaven.com/a/rock_face_04) · [CC0 이용 조건](https://polyhaven.com/license)

본진·중앙·외곽에서 모두 8기의 윤곽을 배경과 구분할 수 있었다. 같은 화면에서 청록색 이동 표식이 차지한 픽셀을 지면만 촬영한 동일 위치와 비교했다. 상대 휘도비의 중앙값은 밝은 균열에서 6.50배, 어두운 암판에서 7.53배였다. [본진](../../.artifacts/maptest-fan/after-hud.png) · [중앙](../../.artifacts/maptest-fan/central-hud.png) · [외곽](../../.artifacts/maptest-fan/outer-hud.png) · [밝은 균열](../../.artifacts/maptest-fan/bright-marker-hud.png) · [어두운 암판](../../.artifacts/maptest-fan/dark-marker-hud.png) · [픽셀 측정](../../.artifacts/maptest-fan/readability.json)

## 높이와 보행

1,680×1,680m 전장을 56m 메시 900개로 덮었다. 색·그림자·깊이·깊이 노멀 패스는 같은 버텍스 변형을 사용한다. 화면 클릭, 분대원별 몸체 접점, 선택 원과 이동 표식은 같은 1m 격자와 삼각형 대각선으로 표면 높이를 계산한다. 이동과 건물 충돌은 서버의 기존 XZ 판정을 사용한다. [HLSL 셰이더](../../client/Assets/_Project/Scenes/Preview/MapTestBasalt.shader) · [지면 연결](../../client/Assets/_Project/Scripts/Runtime/Legion/MapTestTerrain.cs) · [클릭·높이 계산](../../client/Assets/_Project/Scripts/Runtime/Legion/ElementalVisuals.PreviewGround.cs)

전체 2,822,400개 격자 셀의 5,644,800개 삼각형을 검사했다. 지정한 카메라 각도에서 뒤집히거나 등성이 뒤 지면을 가리는 면은 0개였다. URP가 실제로 그린 깊이를 별도로 확인한 9개 시점의 18,272픽셀에서 CPU가 찾은 표면은 광선 방향 ±1mm 안에 들어왔다. 이 가운데 330픽셀은 타일 경계 30cm 이내에 있었다. [전역 격자 검사](../../.artifacts/maptest-fan/global-height.json) · [클릭 투영 검사](../../.artifacts/maptest-fan/projection-unity.json) · [GPU 깊이 검사](../../.artifacts/maptest-fan/gpu-depth.json)

정확히 경계 위인 124개를 포함해 카메라로 검사한 54,076개 지점이 모두 투영됐다. 경계 2cm 바깥의 124개는 모두 거절됐다. 목표 좌표와 투영 좌표의 최대 거리는 X1286.25, Z1560.25에서 0.301mm였다. 등성이 뒤 표본 10,800개의 최대 오차는 0.280mm, 타일 경계 표본 5,220개는 0.273mm였다. Unity EditMode의 지면 회귀 검사 5개도 통과했다. [MapTest 검사 3개](../../.artifacts/maptest-fan/tests-maptest.json) · [기존 프리뷰 검사 2개](../../.artifacts/maptest-fan/tests-preview-ground.json)

별도 로컬 서버를 띄우고 저장된 MapTest 씬의 Game 뷰에 마우스 오른쪽 버튼 입력을 보냈다. 분대는 마루 앞·뒤, 분화구 중심, 밝은 균열, 타일 경계 등을 지나는 11개 명령을 모두 수행했다. 마지막 촬영에서 클릭한 암석의 XZ와 서버가 확정한 도착 XZ의 차이는 11회 모두 0m였다. 의도한 월드 지점을 정수 화면 픽셀로 반올림하면서 생긴 최대 차이는 등성이 진입점 X667, Z368에서 3.39cm였다. 첫 실행에서는 타일 경계 X672, Z350에서 3.51cm였다. [실제 UDP Play 영상](../../.artifacts/maptest-fan/udp-traversal.mp4) · [최종 클릭·도착 기록](../../.artifacts/maptest-fan/udp-play.json) · [첫 실행 기록](../../.artifacts/maptest-fan/udp-play-first.json)

같은 이동을 두 카메라로 비교하기 위해 서버 시뮬레이션에 연속 명령을 내려 20Hz로 다시 촬영했다. 분대는 비스듬한 마루에 앞줄부터 올라 4.01m 높이를 넘고, 얕은 분화구 중심을 지나 균열을 가로질렀다. 균열 횡단선의 표면 높이는 북쪽 껍질 1.25m, 잔열 위 발판 0.76m, 남쪽 껍질 1.42m였다. 측면에서 물 원소가 떠 보이던 문제를 고친 뒤 8기 × 210프레임에서 CPU가 계산한 몸체 하단과 지면의 간격은 −0.0065~+0.00072mm였다. 실제 렌더 행렬에 셰이더의 최대 변형량을 대입해 구한 보수적인 접점 범위는 −0.030~+0.019mm다. [최소 줌 영상](../../.artifacts/maptest-fan/traversal-hud.mp4) · [같은 동작의 측면 영상](../../.artifacts/maptest-fan/traversal-side.mp4) · [주요 프레임](../../.artifacts/maptest-fan/traversal-keyframes.jpg) · [프레임별 좌표](../../.artifacts/maptest-fan/traversal.json) · [셰이더 변형을 포함한 접점 계산](../../.artifacts/maptest-fan/water-contact-envelope.json)

측면에서 이동 표식이 몸체와 겹치는 프레임은 발밑을 볼 수 있도록 표식을 숨기고 같은 경로를 다시 촬영했다. 두 영상은 210틱과 분대원 1,680개 위치가 모두 일치한다. 접지 그림자와 최종 암석 재질은 두 영상 모두에 들어 있다. 회색 지형에서도 8기가 모두 이동 중인 77·110·154번째 프레임을 촬영해 마루, 분화구, 균열 위의 대형을 비교했다. [발밑을 볼 수 있는 측면 영상](../../.artifacts/maptest-fan/traversal-contact.mp4) · [마루·분화구·균열의 측면 비교](../../.artifacts/maptest-fan/contact-progression.jpg) · [회색 지형에서의 횡단](../../.artifacts/maptest-fan/contact/grey-crossings.jpg) · [측면 영상 검증](../../.artifacts/maptest-fan/contact/video-check.json)

카메라를 동쪽으로 432m, 약 4.05화면 너비만큼 이동했다. 이어지는 장면에서 같은 위치의 지면끼리 맞춰 비교한 밝기 차이의 p95는 255단계 중 3이었다. 반 픽셀씩 움직여 확인한 구간은 4였다. 비교에는 구름, 그림자, 압축 오차가 함께 들어간다. 표본 화면에서 벌어진 타일은 보이지 않았다. 본진 오른쪽은 접혀 겹친 끝으로 흐른 방향을 읽기 쉽고, 중앙과 외곽의 평탄한 부분에서는 그 방향이 상대적으로 약하다. 측면으로 확대하면 잔열 일부가 매끈한 띠처럼 보인다. [패닝 영상](../../.artifacts/maptest-fan/pan.mp4) · [여섯 위치 비교](../../.artifacts/maptest-fan/pan-views.jpg) · [프레임 비교 수치](../../.artifacts/maptest-fan/pan-check.json)

## GPU 시간

RTX 3060 Ti, Direct3D 11, 같은 Unity 에디터, 해상도, 카메라와 유닛 수에서 측정했다. 각 조건에서 60회 예열 후 카메라 렌더 시간을 120회 읽었다. 에디터 전체 프레임은 별도 타임스탬프로 중복 프레임을 제외했다. p95는 전체 표본의 95%가 그 이하였던 시간이다.

| 조건 | 카메라 중앙값 / p95 (ms) | 에디터 전체 중앙값 / p95 (ms) | 전체 프레임 표본 |
| --- | ---: | ---: | ---: |
| 변경 전 | 7.126 / 11.233 | 6.895 / 12.939 | 33 |
| 변경 후 | 6.260 / 10.713 | 6.030 / 10.670 | 44 |
| 변경 후, 구름 끔 | 5.538 / 10.567 | 5.553 / 10.809 | 37 |
| 회색 지형 | 0.921 / 6.616 | 0.920 / 6.394 | 50 |

카메라 측정에는 지면, 분대, 본진과 HUD가 포함된다. 에디터 전체 시간에는 다른 카메라와 에디터 다시 그리기도 포함된다. 독립 실행 Player와 다른 GPU의 프레임 시간은 측정하지 않았다. [GPU 요약](../../.artifacts/maptest-fan/gpu-summary.json) · [변경 전 원본](../../.artifacts/maptest-fan/before-gpu.json) · [변경 후 원본](../../.artifacts/maptest-fan/after-gpu.json)

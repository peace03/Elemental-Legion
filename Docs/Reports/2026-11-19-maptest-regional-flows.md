# MapTest 전역 지형과 용암 흐름

본진 앞에 있던 부채꼴 암판을 기준으로, 1,680×1,680m 전장에 방향과 냉각 상태가 다른 용암류 15개를 배치했다. 지류가 본류에 합류하거나 먼저 굳은 판 아래로 들어가는 곳에서는 실제 높이, 돌결의 방향, 열이 드러나는 폭을 함께 바꿨다. [Unity 씬](../../client/Assets/_Project/Scenes/Preview/MapTest.unity) · [전체 용암 흐름도와 본진 후보 30곳](../Art/Concepts/2026-11-19-maptest/flow-overview.png)

## 실제 화면과 수정한 부분

같은 직교 반높이 30m, 높이 48m, 후방 거리 25m에서 16×27 격자와 실제 본진 후보를 촬영했다. 전체 조사본은 640×360이며 대표 지점과 취약 구간의 원본은 1920×1080이다. 낮은 대비의 사진을 먼저 추려 육안으로 비교한 결과 동쪽 끝 (1627.5, 155.6), 서쪽 평원 (52.5, 280), 북서 외곽 (367.5, 1648.9)에서 비슷한 암반 사진 조각이 반복됐다. 사진의 대비는 후보를 추리는 데만 사용했다.

- 중앙 (840, 840)에서는 들린 판 안쪽으로 넓은 용암 면이 열리고, 검은 껍질 사이의 열선이 돌다리 아래로 들어갔다가 하류에서 다시 나타난다. 1차 적용 때에는 바닥이 둥근 주황색 반점처럼 보여, 흐름을 따라 길게 갈라지는 용융 표면으로 교체했다.
- 통로 (980, 355)에서는 남북으로 엇갈린 높이의 암판 사이에 가느다란 열이 보인다. 외곽 (1430, 150)에는 네 겹의 굽은 주름과 재를 쌓고 작은 열 노출부 세 곳을 남겼다. 같은 105×67m에서 열린 바닥 마스크가 25%를 넘는 면적은 중앙 7.93%, 통로 0.97%, 외곽 0.34%였다. 이 수치는 지형 제어맵의 면적이다. [같은 축척의 높이·노출 비교](../../.artifacts/maptest-flow/staging/regional-relief-comparison.jpg)
- 본진 앞 (656, 355.5)의 암판·마루·분화구 높이는 보존했다. 주름 아래에서도 기존 잔열이 강한 일부 틈에만 적색 포켓과 한쪽 단면의 반사광을 더했다.

외곽의 네 능선을 다시 촬영하자 각 능선에 같은 갈고리 모양의 돌결이 반복됐다. 압축이 강한 지층에서 흐름의 장축을 유지하면서 주름마다 사진에서 가져오는 위치·배율·옆축을 달리했다. 같은 위치에서 비교한 45개 돌결 패치의 이웃 능선과의 최대 상관계수 중앙값은 0.146에서 0.125로 낮아졌다. 이 값은 반복 여부를 살핀 해당 화면의 국소 측정이다. [수정 전후 근접 비교](../../.artifacts/maptest-flow/alternate/fold-comparison.jpg)

## 구현

1m 격자의 R16 높이를 공유하는 셰이더와 유닛 표시 경로에 새 높이 원본을 연결했다. 월드 제어맵은 흐름 접선, 실제로 열려 있는 바닥, 암판 겹침·주름의 정도를 담는다. 지형 셰이더는 지역 방향을 따라 암판·주름·파단·재의 네 표면을 섞는다. 용암에서는 고정된 껍질 사이의 열선만 흐르게 한다. 목업과 검증에 쓰던 기존 URP 프리뷰, 프로젝트에 있는 Rock Face 04와 이번 작업에서 만든 표면 원화 두 장을 사용했다. [지형 생성기](../../Tools/Art/generate_maptest_fan.py) · [전역 유로와 높이 계산](../../Tools/Art/maptest_flow_field.py) · [HLSL](../../client/Assets/_Project/Scenes/Preview/MapTestBasalt.shader) · [재질](../../client/Assets/_Project/Scenes/Preview/MapTestBasalt.mat)

MapTest가 참조하는 재질과 메시를 Unity에서 다시 불러와 타일 900개, 색·깊이·그림자·깊이 노멀 패스와 텍스처 연결을 확인했다. 셰이더 임포트 오류는 없었다. 전체 5,644,800개 삼각형에서 지정한 카메라 각도로 뒤집히거나 뒤를 가리는 면은 0개였다. [Unity 임포트 확인](../../.artifacts/maptest-flow/import-check.json) · [전역 삼각형 검사](../../.artifacts/maptest-flow/staging/triangles.json)

## 비교 화면

기준 카메라에서 본진·중앙·통로·외곽을 같은 분대 배치로 다시 렌더했다. 고정한 시간의 회색·비발광·최종 재질을 비교했다. GPU를 측정할 때는 실시간 흐름을 다시 켰다. [지역별 전후 비교](../../.artifacts/maptest-flow/after/locations-compare.jpg) · [약했던 세 지점의 전후 비교](../../.artifacts/maptest-flow/after/quiet-compare.jpg) · [회색·비발광·최종](../../.artifacts/maptest-flow/after/stages.jpg) · [30개 본진 후보](../../.artifacts/maptest-flow/after/settlements.jpg) · [432개 격자](../../.artifacts/maptest-flow/after/survey-grid.jpg)

중앙 고정 카메라에서는 6초 동안 용암 속 열무늬를 추적했다. 다섯 구간 모두 ⅓초당 오른쪽 4픽셀, 아래쪽 2픽셀로 이동했다. 구름을 끈 대조 화면에서 돌다리 4,935픽셀은 RGB 변화가 255단계 중 3을 초과한 곳이 없었다. 상류에서 중앙을 지나 동쪽 암판까지 촬영한 영상은 18.04초다. 영상에서 중앙 노출부와 돌다리는 뚜렷했고, 상류와 동쪽의 완만한 암판은 단독 화면에서 상대적으로 비슷해 보였다. [용암 고정 촬영](../../.artifacts/maptest-flow/film/fixed.mp4) · [카메라 이동](../../.artifacts/maptest-flow/film/pan.mp4) · [시간·속도 대조 측정](../../.artifacts/maptest-flow/film/verified.json)

## 지면을 찍고 분대로 횡단한 결과

카메라로 투영한 전장 안 54,076점은 모두 지면에 닿았다. 최대 오차는 0.302mm 미만이었다. 맵 경계 2cm 밖의 124점은 모두 거절됐다. 9개 카메라 시점에서 GPU가 그린 지면 깊이 18,272점을 따로 검사했을 때도 모든 표본이 클릭 광선 방향 ±1mm 범위에 들었다. [클릭 투영](../../.artifacts/maptest-flow/validation/projection-unity.json) · [GPU 깊이](../../.artifacts/maptest-flow/validation/gpu-depth.json)

중앙에서는 같은 시뮬레이션 틱을 게임 카메라와 측면 카메라로 기록했다. 물 원소 8기가 남쪽 턱에서 바닥으로 내려갔다 북쪽 턱에 올랐고, 곁의 돌다리를 건너 돌아왔다. 노출부 (838, 842)는 높이 1.21m, 돌다리 (849, 838)는 2.12m였다. 245프레임에서 추출한 1,960개 자세에 몸체 셰이더의 최대 변형을 적용해 계산한 접점과 지면의 차이는 −0.025~+0.031mm였다. [게임 카메라](../../.artifacts/maptest-flow/validation/traversal-hud.mp4) · [측면 카메라](../../.artifacts/maptest-flow/validation/traversal-side.mp4) · [구간별 사진](../../.artifacts/maptest-flow/validation/contact-triptych.jpg) · [접점 계산](../../.artifacts/maptest-flow/validation/water-contact-envelope.json)

별도로 저장된 MapTest를 Play 모드로 열고 실제 로컬 UDP 서버에 접속했다. 본진 경로의 우클릭 명령 11회에서 화면이 찍은 XZ와 서버가 확정한 도착 XZ가 모두 일치했다. 목표를 정수 픽셀로 반올림한 오차는 (667, 368)에서 최대 3.39cm였다. [UDP 클릭·도착 기록](../../.artifacts/maptest-flow/validation/udp-play.json)

같은 방식으로 본진에서 중앙까지 이동한 실행에서는 8기가 중간 지점 26개와 중앙 횡단 지점 8개를 차례로 통과했다. 34개 명령 모두 정상 Game 뷰 업데이트에서 오른쪽 버튼 이벤트를 받아 서버에 전송됐다. 94.68초 동안 서버가 확정한 34개 도착 XZ가 모두 실제로 찍은 지면과 일치했다. 화면 픽셀 반올림까지 포함해 의도한 위치와의 최대 차이는 중앙 진입점 (833, 828)에서 3.88cm였다. 영상은 중앙에 도착한 이후만 담았다. [실제 서버에 연결한 중앙 횡단](../../.artifacts/maptest-flow/validation/central-udp/udp-traversal.mp4) · [34개 명령의 클릭·도착 기록](../../.artifacts/maptest-flow/validation/central-udp/udp-play.json)

기존 지면과 전장 경계 회귀 검사 5개를 Unity EditMode에서 실행해 모두 통과했다. D3D11 컴파일 16개 조합도 통과했다. 그중 두 전방 조명 조합에서 FXC가 주름 색의 반환값에 대해 X4000 경고를 냈다. 함수의 모든 경로에서 반환값을 대입하는 것을 확인했고, 최종 셰이더로 다시 촬영해 화면을 검수했다. [지면 회귀 3개](../../.artifacts/maptest-flow/validation/tests-MapTestGroundTests.json) · [프리뷰 회귀 2개](../../.artifacts/maptest-flow/validation/tests-PreviewGroundTests.json) · [컴파일러 비교](../../.artifacts/maptest-flow/alternate/compiler-comparison.json)

## GPU 시간과 가독성

RTX 3060 Ti와 Direct3D 11에서 실제 HUD·본진·유닛 12기를 포함한 1920×1080 카메라를 측정했다. GPU 클럭이 측정 시점에 따라 달라져 이전·최종 버전을 같은 에디터 세션에서 순서를 바꿔 두 번씩 렌더했다. 각 실행에서 60회 예열한 뒤 유효한 GPU 타임스탬프를 최대 120개 읽었다. 아래는 지역·버전별 240개 측정의 합산 결과다. [교차 측정 원본·실행별 표본 수](../../.artifacts/maptest-flow/perf/report.json) · [GPU 상태와 클럭](../../.artifacts/maptest-flow/perf/verified/telemetry.csv)

| 지역 | 변경 전 중앙값 → 최종 (ms) | 변경 전 p95 → 최종 (ms) |
| --- | ---: | ---: |
| 본진 | 5.63 → 5.90 | 10.13 → 11.31 |
| 중앙 | 6.53 → 6.43 | 11.98 → 10.91 |
| 동쪽 통로 | 8.38 → 6.61 | 11.95 → 12.45 |
| 남동 외곽 | 6.49 → 7.42 | 10.57 → 12.35 |

밝은 노출부와 어두운 암판에 실제 청록색 표식을 놓고, 지면만 그린 같은 위치와 비교했다. 네 지역의 8컷에서 표식과 바탕의 휘도비 중앙값은 6.44~10.80배였다. 8기의 위치가 각각 투영된 21×21픽셀 영역에서도 분대 표시를 확인했다. 독립 실행 Player와 다른 하드웨어의 GPU 시간은 측정하지 않았다. [표식 비교](../../.artifacts/maptest-flow/after/movement-markers.jpg) · [가독성 측정](../../.artifacts/maptest-flow/after/readability.json)

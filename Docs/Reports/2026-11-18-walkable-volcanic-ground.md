# 전체 통행 가능한 화산암 평지 적용

사용자 승인에 따라 중앙 암반 두 곳의 통행·건설 제한을 제거했다. 플레이 지면은 Y=0이며, 외곽 암석은 맵 밖에만 배치한다. 건물 충돌과 맵 경계는 유지한다. 본진·정착지 좌표, 맵 크기, 게임 수치는 변경하지 않았다.

기존 저장의 지형 우회 참조 -1/-2는 배치 1에서만 안전하게 해제한다. 원본 저장 객체와 유닛 좌표는 보존한다. 이동 예측이 다른 구형 클라이언트를 막기 위해 프로토콜은 29로 변경했으므로 서버·클라이언트를 함께 갱신해야 한다.

## 표면 제작

`client/Assets/_Project/Art/VolcanicTextures/CooledBasaltSurface.png`는 이번 작업에서 ImageGen으로 생성한 색상 텍스처다. 스캔한 PBR 세트가 아니며, 같은 텍스처에서 노멀과 거칠기, 주황색 균열의 잔열을 계산한다. 텍스처 내부 영역을 위치·방향을 달리해 혼합하여 반복을 줄였다. 액체 용암이나 이동을 막는 물길은 만들지 않았다.

생성 방식: 내장 `image_gen.imagegen`, 신규 이미지, 불투명 배경. 요청한 해상도는 실제 반환 해상도를 보증하지 않는다. 원본 생성 파일은 `C:/Users/mbc/.codex/generated_images/01a1e71c-aca1-7c72-beb4-71e1c80ee692/exec-acc15c1a-1fd2-4913-9ba5-1d274e389f89.png`다.

생성 프롬프트:

> Create a production-ready seamless square 2048x2048 PBR BASE COLOR texture for a premium realistic RTS volcanic ground, directly overhead orthographic material scan, flat uniform diffuse illumination, no perspective, no horizon, no objects, no text. Entire surface is flat walkable solidified lava. Charcoal black angular basalt crust plates with sharp broken edges, broad smooth black pahoehoe cooling crust transitioning into compressed directional folds, thin fractured flakes and dusty ash trapped in crevices. Layered scale: irregular black plates 0.3–1.2 meters, thin chipped crust along some edges, fine basalt pores. A few hairline branching burnt-orange ember fissures between plates, emissive-looking orange only inside narrow deep cracks occupying 1% of image, solid crust 99%. No liquid lava, no rivers, no channels, no isolated boulders, no sand dunes, no round pebbles. Strong material identity black volcanic glass and weathered charcoal basalt, restrained dark warm-gray ash only in recesses. No brown soil. Organic asymmetrical texture with quiet large cooled surface patches, areas of sharply shattered crust and occasional short ropey folds integrated into the same crust. Natural geologic coherence, premium physically-based environment art, detailed high frequency surface relief encoded by subtle intrinsic color variation, avoid baked cast shadows/specular shine. Tile seamlessly on all four edges. Show about 8x8 meters of ground. Natural black rock grayscale base values ~40-80 sRGB, edges charcoal gray, occasional warm orange thin cracks. Not a landscape painting, single full-frame tileable material albedo texture.

## 검증과 캡처

- .NET 전체 963/963 통과. 기존 저장·승계의 지형 우회 해제, 잘못된 참조 거절, 건물 우회 유지 포함. 결과: `.artifacts/volcanic-battlefield/walkable-tests/fully-walkable-final.trx`.
- Unity 지면·프리팹 검사 4/4 통과. 결과: `.artifacts/volcanic-battlefield/walkable-flat-editmode.xml`.
- Unity PlayMode에서 실제 시뮬레이션의 이동 명령으로 이전 중앙을 112틱 동안 39.2m 통과했다. 목표까지 오차 0.8m. 실제 프리팹·HUD·LegionCamera로 촬영했으며 외부 접속 세션은 아니다.
- 본진 화면: `.artifacts/volcanic-battlefield/walkable-flat/volcanic-plain-1920x1080-100.png`.
- 중앙 화면: `.artifacts/volcanic-battlefield/walkable-flat/volcanic-plain-central-1920x1080-100.png`.

독립 시각 검토에서 촘촘한 암판 경계와 어두운 유닛의 낮은 대비가 지적됐다. 마지막 재질 보정은 노멀 강도를 0.25, 광택을 0.18로 낮추는 범위다. 시안과 동일한 완성도나 AAA 품질에 도달했다고 판정하지 않았다. GPU 비용·외부 서버 접속·배포 빌드는 이번 작업에서 검증하지 않았다.

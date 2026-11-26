# MapTest 우주 전장 구현 계획

**목표** — MapTest에 땅 없는 우주 전장을 표시한다. 카메라를 움직이면 맨 아래 별밭과 중간 깊이의 빅뱅이 서로 다른 속도로 지나간다. 청록색 성운은 구 안에 옅게 퍼지고 가장자리는 스며들듯 사라진다.

**범위** — MapTest의 편집·플레이 프리뷰. 기존 화산 지형과 클라이언트 인스턴스는 씬에 보존하고 우주 프리뷰에서 비활성화한다. 카메라를 움직이기 위한 입력만 연결한다.

**기술** — Unity 6000.6.0f1, URP 17.6, Render Graph, 기존 3D 노이즈, 별밭과 빅뱅 텍스처.

## 작업과 검증

- [x] MapTest 카메라에 중심, 성운 반경과 고도, 별밭과 빅뱅의 깊이·시차를 직렬화한다. 카메라 이동에 따라 렌더링용 좌표만 조정하고, 시차가 깊이 순서에 맞는지 EditMode에서 확인한다.
- [x] 구 내부의 노이즈 밀도와 빅뱅 앞쪽의 누적 밀도를 가로·세로 각각 절반 해상도에서 계산한다. 별밭과 발광 텍스처를 전체 해상도에서 합성한다. 패스는 우주 프리뷰 카메라에만 추가한다.
- [x] MapTest 씬에 재질, 카메라, Bloom을 연결하고 화산 루트를 비활성화한다. 씬 로드 시 서버 연결 없이 열리는지, URP에서 셰이더 컴파일 오류가 없는지 확인한다.
- [x] 정사각형 전체 구도, 좌우 이동, 근접 줌, 구 바깥을 실제 카메라에서 확인한다. 시각 검토와 측정 범위를 기록한다.

## 초기 구현과 확인 결과

- MapTest의 기본 카메라는 직교 탑다운으로 배치했다. 가운데 버튼을 드래그하면 이동하고, 휠로 확대·축소하며, Home으로 처음 구도로 돌아간다. MapTest 카메라만 전용 레이어의 Bloom을 읽는다.
- 별밭은 고정 시드로 그린 반복 텍스처를 사용했다. 빅뱅은 승인된 시안의 중앙 섬광을 참조해, 검은 바탕 위에 청백색 중심과 푸른빛·금빛 가닥이 있는 발광 텍스처를 ImageGen으로 별도 제작했다. [별밭](../../client/Assets/_Project/Art/MapTestSpace/Starfield.png) · [빅뱅](../../client/Assets/_Project/Art/MapTestSpace/BigBang.png)
- Unity Editor 컴파일과 관련 EditMode 테스트 25개가 통과했다. Play에서 서버 클라이언트가 비활성인 상태로 열렸고, 가운데 버튼 드래그, 휠 확대, Home 복귀가 입력에 따라 동작했다. [EditMode 결과](../../.artifacts/maptest-space-20261123/maptest-tests.json) · [Play 입력 기록](../../.artifacts/maptest-space-20261123/play-controls.json)
- Unity 카메라에서 기본·이동·확대·사선·구 바깥을 확인했다. RTX 3060 Ti, Direct3D 11, 1920×1080, 기본 직교 크기에서 48프레임을 측정했다. 패스별 GPU 시간 중앙값은 성운 0.219ms, 배경 합성 0.046ms였다. [1:1 카메라 캡처](../../.artifacts/maptest-space-20261123/overview.png) · [1920×1080 Play 캡처](../../.artifacts/maptest-space-20261123/play-final-1920.png) · [GPU 기록](../../.artifacts/maptest-space-20261123/play-gpu.json)

## 움직이는 우주와 카메라 검증

- [x] 별마다 다른 밝기 변화를 주고, 성운의 넓은 흐름과 잔결은 속도를 달리한다. 빅뱅의 빛은 중심에서 바깥으로 맥동한다. 카메라를 고정한 두 프레임으로 세 레이어가 스스로 움직이는지 확인한다.
- [x] MapTest Play에서 실제 카메라가 부드럽게 이동하고 줌을 바꾸는 16초 경로를 반복한다. Space로 자동 이동을 멈추거나 같은 경로를 이어 간다. WASD·방향키나 마우스를 조작하면 수동으로 전환한다. Home은 자동 이동을 멈추고 초기 위치와 배율로 복귀한다.
- [x] MapTest 관련 EditMode 26개가 통과했다. Unity Play에서 실제 카메라가 약 485m 움직였고, Space 정지·재개, 키보드·마우스 이동, 휠 확대와 Home 복귀가 동작했다. 카메라를 고정하고 2.5초 간격으로 찍은 화면에서도 별빛·성운·빅뱅이 각각 움직였다. [카메라 이동 영상](../../.artifacts/maptest-space-motion-20261123/camera-tour.webp) · [Play 입력 결과](../../.artifacts/maptest-space-motion-20261123/play-motion.json) · [레이어별 픽셀 비교](../../.artifacts/maptest-space-motion-20261123/layer-motion.json)

## 우주 맵의 깊이

- [x] MapTest의 기본 구도를 가파르게 내려다보는 원근 카메라로 바꿨다. 빅뱅은 원소 이동 기준면 아래 850m, 별밭은 4,400m에 고정했다. 카메라를 옆으로 430m 옮긴 정사각형 캡처에서 전경·빅뱅·별밭 기준점은 각각 화면 너비의 37.52%, 18.81%, 7.56%만큼 움직였다. [Unity 카메라 투영](https://docs.unity.com/en-us/engine/6000.6/manual/cameras/overview) · [캡처 좌표](../../.artifacts/maptest-space-depth-20261123/rendered-depth.json)
- [x] 구 안에 얇은 성운을 채우고 높이에 따라 결이 달라지게 했다. 빅뱅 주변의 안개에 청백색 빛이 번진다. 전경 가닥을 추가한 전후 캡처에서는 중심의 픽셀 밝기가 같고 오른쪽 바깥 가닥 일부가 어두워졌다. 구 바깥에서는 별밭이 보인다. [기본 구도](../../.artifacts/maptest-space-depth-20261123/overview-final.png) · [전경 가닥 픽셀 비교](../../.artifacts/maptest-space-depth-20261123/front-veil-review.json)
- [x] 관련 EditMode 테스트 28개가 통과했다. Play에서 자동 카메라 이동, Space 정지·재개, 키보드 이동, 마우스 드래그, Home 복귀를 확인했다. 휠을 최대 확대하자 카메라가 약 907m 내려가 성운 구 안으로 들어갔다. [Play 카메라 이동](../../.artifacts/maptest-space-depth-20261123/depth-tour.webp) · [마우스 조작 기록](../../.artifacts/maptest-space-depth-20261123/play-mouse.json)

## 성운과 빅뱅 사이의 깊이 단서

- [x] 빅뱅의 월드 위치와 폭을 유지했다. 구 안에 휘어진 전경 가닥을 두고 바깥 광선 일부를 감쇠시켰다. 원소가 움직이는 높이 근처에 놓은 두 먼지 무리는 높이와 간격을 달리했다. 빅뱅 주변의 후광은 기존 성운 입자에 더했다. 먼지의 감쇠는 빅뱅까지 적분한 안개의 밀도를 먼지까지의 거리 비율로 근사한다. [기본 구도](../../.artifacts/maptest-space-overlap-20261123/overview.png)
- [x] 1:1 화면에서 시야각을 52°로 고정하고 430m 이동했다. 캡처에서 전경 성운과 같은 먼지 무리는 화면 너비의 38.18%, 31.70% 이동했다. 빅뱅은 18.81% 이동했다. 전경 가닥만 껐을 때와 비교하면 빅뱅 오른쪽 광선의 밝은 픽셀은 255단계 중 평균 13.99 어두워졌다. 이전 화면과 비교한 핵의 27×27 픽셀 평균 밝기 차이는 0.05였다. 근접·사선에서 화면을 확인했고 구 바깥은 이전 캡처와 픽셀이 같았다. [세 카메라 화면](../../.artifacts/maptest-space-overlap-20261123/camera-comparison.png) · [픽셀 비교](../../.artifacts/maptest-space-overlap-20261123/image-comparison.json)
- [x] Unity Editor에서 셰이더 오류 0건과 MapTest EditMode 테스트 28건 통과를 확인했다. Play에서 자동 이동, Space 정지·재개, 키보드 이동과 Home 복귀를 확인했다. Player 빌드와 GPU 시간은 이번 변경에서 측정하지 않았다. [EditMode 결과](../../.artifacts/maptest-space-overlap-20261123/editmode.json) · [Play 카메라](../../.artifacts/maptest-space-overlap-20261123/camera-tour.webp) · [Play 기록](../../.artifacts/maptest-space-overlap-20261123/play-motion.json)

## 전투 HUD와 원소로 보는 우주 맵

- MapTest Play에서 실제 `LegionClient`를 켜고 `127.0.0.1:27946`의 `m3-demo`에 연결한다. 서버가 첫 시작 원소를 배치하며 분대 선택, 이동, 카메라 추종에는 일반 전투에서 쓰는 경로를 사용한다.
- 전투 카메라에서는 원근 투영과 우주 재질을 사용한다. 우클릭은 월드 Y=0에 투영하며, 지면 메시는 만들지 않는다. 편집 상태에서 우주 전체를 보는 카메라를 사용할 수 있다.
- 1920×1080 Play에서 물 원소 12기와 전투 HUD가 보였다. 1분대에 우클릭 명령을 보내자 서버 확정 위치가 16.10m 바뀌었고, 요청 지점과 도착점의 차이는 0.016m였다. [Play 화면](../../.artifacts/maptest-space-ingame-20261123/play-start.png) · [이동 표식](../../.artifacts/maptest-space-ingame-20261123/play-moving.png) · [서버 확정 좌표](../../.artifacts/maptest-space-ingame-20261123/gameplay-verification.json)
- MapTest EditMode 28개와 군단 카메라 EditMode 12개가 통과했다. [MapTest 결과](../../.artifacts/maptest-space-ingame-20261123/editmode-maptest.json) · [카메라 결과](../../.artifacts/maptest-space-ingame-20261123/editmode-camera.json)
- 데모 서버를 끈 상태로 Play한 뒤 서버를 다시 띄웠다. 연결 화면의 재시도로 포트 27946에 접속했고 물 원소 12기가 표시됐다. [재접속 결과](../../.artifacts/maptest-space-ingame-20261123/retry-verification.json)

로컬 서버를 다시 띄울 때는 저장소 루트에서 아래 명령을 실행한 뒤 MapTest를 Play한다.

```powershell
dotnet run --project server/Server -- --listen --scenario m3-demo --port 27946
```

## 메인 전장 적용

- 메인 `Legion` 씬에서 원근 카메라에 별밭, 구형 성운과 빅뱅을 연결했다. 서버에서 받은 전장 크기로 성운의 중심을 정하며, 빅뱅은 그 중심에서 월드 XZ로 `(860, 1400)m` 떨어진 깊이 2,550m에 고정했다. 기존 배치에서는 북쪽 시작점에서 빅뱅이 화면 밖에 있었다. 보정 뒤 1,680m 전장의 네 모서리와 같은 북쪽 시작점에서 빅뱅의 핵이 화면에 보였다. [카메라 좌표와 결과](../../.artifacts/legion-space-main-20261123/view-coverage.json)
- 이 단계에서 `LegionSpace` 재질은 MapTest 재질을 상속하고 먼 별무리 밝기를 따로 조절했다. 별무리를 켠 1920×1080 비교 화면에서 밝기가 변한 픽셀은 왼쪽에 모였다. [별무리 비교 수치](../../.artifacts/legion-space-main-20261123/star-comparison.json)
- Bootstrap에서 로컬 일반 서버의 배치 1 전장에 들어갔다. 지면 표시 없이 HUD와 물 원소 12기가 보였고, 우클릭으로 1분대를 16.12m 움직인 뒤 서버가 목적지 도착을 확정했다. 셰이더 진단은 0건이고 관련 EditMode 테스트 46개가 통과했다. [메인 Play 화면](../../.artifacts/legion-space-main-20261123/play-start.png) · [서버 확정 좌표](../../.artifacts/legion-space-main-20261123/gameplay-verification.json)

## MapTest의 먼 별밭

- MapTest의 별은 월드의 시선 방향에 고정한다. 기존 별 텍스처를 방향으로 샘플링하고 희미한 별과 밝은 별의 대비를 높인다. 처음에는 MapTest 카메라 두 대가 쓰는 재질에 이 표현을 적용했다.
- Unity Editor의 1600×900 캡처에서 카메라를 옆으로 430m 옮겼을 때 RGB 채널이 2단계를 넘게 변한 별 배경 픽셀은 0%였다. 제자리에서 8° 돌렸을 때는 15.1%가 변했다. 비교 중에는 별빛의 반짝임을 껐다. 성운과 빅뱅을 합성한 기본 화면에서도 별의 형태를 확인했다. 셰이더 진단은 0건이고 MapTest 관련 EditMode 테스트 30개가 통과했다. [기본 화면](../../.artifacts/maptest-distant-stars-20261124/after-overview.png) · [픽셀 비교](../../.artifacts/maptest-distant-stars-20261124/comparison.json) · [EditMode 결과](../../.artifacts/maptest-distant-stars-20261124/editmode.json)
- 2026-11-24에 Shadertoy와 제작자의 NPGS 소스를 확인했다. 제작자의 배경 코드는 광선 방향으로 큐브맵을 읽고 밝기에 따라 별을 구분한다. 이 원리를 URP에 맞게 구현하며 NPGS(GPL-3.0)의 소스와 텍스처는 가져오지 않는다. [Shadertoy](https://www.shadertoy.com/view/wXdfzj) · [NPGS 셰이더](https://github.com/baopinshui/NPGS/blob/91305ca1661f18b60d6d33ed4616e4cd5b977b9f/NPGS/Sources/Engine/Shaders/BlackHole_common.glsl#L252) · [라이선스](https://github.com/baopinshui/NPGS/blob/91305ca1661f18b60d6d33ed4616e4cd5b977b9f/LICENSE)

## 최신 MapTest 배경을 메인 전장에 적용

- 메인 `LegionSpace`가 MapTest의 먼 별밭과 별빛 밝기 0.84를 상속한다. 성운과 빅뱅은 기존에 전장 시작 위치에 맞춘 배치와 공용 재질을 사용한다.
- 씬의 재질 참조와 부모 재질을 파일에서 확인했다. 16:9 전투 카메라의 투영식으로 계산했을 때 메인 전장 정착 지점 30곳 모두에서 빅뱅 중심이 화면 안에 들어왔다. 두 재질의 연결과 밝기, 먼 별밭 설정을 확인하도록 기존 EditMode 검사를 갱신했다. Unity Editor가 닫혀 있어 실제 화면 확인과 EditMode 실행은 남아 있다. [투영 계산](../../.artifacts/legion-maptest-space-20261125/projected-coverage.json)

## 메인 전장의 배경 배치 맞추기

- MapTest의 전투 카메라에 설정된 성운 중심 높이와 반경, 빅뱅의 상대 위치·깊이·크기를 메인 `Legion`의 전투 카메라에 적용한다. 서버에서 받은 방 크기로 배경의 기준점을 정한다.
- 공용 우주 재질과 Bloom 프로필을 계속 사용한다. 동일한 전장 크기와 카메라 위치에서 두 씬의 배경 좌표와 렌더를 비교한다. 작은 방에서도 배경의 기준점이 방 중앙인지 확인한다.
- `Legion`에 배치를 적용한 뒤 1600×900 전투 카메라로 전장 중앙과 남북 정착 지점을 캡처했다. 세 위치 모두 MapTest 캡처와 동일했다. 600m 방에서는 성운과 빅뱅이 배경의 XZ 중심인 `(300, 300)m`에 배치됐다. 1,680m 전장에서는 정착 지점 30곳 중 16곳에서 빅뱅 중심이 화면에 들어왔다. [캡처](../../.artifacts/legion-maptest-layout-20261125/main-after-south.png) · [카메라 검증 데이터](../../.artifacts/legion-maptest-layout-20261125/camera-check.json)
- Unity Editor 컴파일과 씬·배경·카메라 EditMode 테스트 28개가 통과했고, 우주 셰이더 진단은 0건이었다. 전체 EditMode는 355개 중 353개가 통과했으며, 기존 조명 테스트 2개가 실패했다. 실제 경기 Play는 미실행이다.

## 메인 LAN 방에서 플레이 검증

- 진행 중인 경기와 분리한 Unity 복사본에서 `Bootstrap`의 방 만들기로 새 LAN 방을 열었다. 원본과 복사본 `Legion` 씬의 해시가 일치했다. 방 서버는 별도 저장 경로를 사용했다. 플레이어 1명과 AI 1명이 준비했고, 첫 시작 요청에서 대기실에 머문 뒤 시작 버튼을 다시 눌러 600×600m 전장에 들어갔다. [대기실 화면](../../.artifacts/main-map-live-20261125/lobby-ready.png) · [접속 상태](../../.artifacts/main-map-live-20261125/room-started.json)
- Play에서 1분대에 우클릭으로 이동을 명령했다. 서버가 16.10m 이동을 확정했고 목적지 오차는 0.013m였다. 카메라가 분대를 따라가는 동안 MapTest의 별밭·성운·빅뱅이 표시됐으며, 당시 셰이더 진단은 0건이었다. [이동 후 화면](../../.artifacts/main-map-live-20261125/play-arrived.png) · [배경 화면](../../.artifacts/main-map-live-20261125/play-background.png) · [측정값](../../.artifacts/main-map-live-20261125/play-check.json)

## 전장 먼지에 닿는 빅뱅 빛

- 첫 적용에서 Legion의 전장 먼지는 빅뱅과 가까운 짙은 결에서 푸른빛을 산란시켰다. 빛은 앞에 겹친 먼지를 지나며 약해졌고, 사이의 성긴 먼지층은 어두운 청회색으로 보였다. 당시 메인 재질에서 강도 0.78, 수평 반경 275m를 적용했다.
- 2026-11-26에 영상 7~15초를 확인했다. 난간 사이에서 광원 주변의 공기가 밝아지고 멀어질수록 어두워지는 연출을 참고했다. 제작자의 MIT 패키지는 광원과 그림자를 3D 격자에 기록한다. Legion의 전장 먼지 적분에는 기존 월드 광원과 거리 감쇠를 사용한다. [영상](https://www.youtube.com/watch?v=d10TSOa8c84&t=7s) · [제작자 소스](https://github.com/votizlov/unity-volumetric-urp)
- Unity 에디터에서 Legion 전투 카메라로 유닛 여덟 기와 시설을 표시하고 같은 시뮬레이션 틱에서 산란을 켜기 전후를 비교했다. 중앙과 남북에서 화면을 확인했으며 Play 모드에서 직접 전투를 실행하는 검증은 남아 있다. [산란 끔](../../.artifacts/legion-burst-dust-20261126/battle-without-light.png) · [산란 켬](../../.artifacts/legion-burst-dust-20261126/battle-with-light.png)
- Unity 컴파일 오류는 없었다. EditMode에서 MapTest 관련 34건과 ClientAssetTests 7건이 통과했으며, 여기에는 가까운 먼지의 청색 산란과 도달 범위 밖의 밝기, 거리에 따른 불투명 물체의 대비를 검사하는 항목이 포함된다. 입자 셰이더의 `GasBody` 경고는 변경 전 소스에서도 재현됐다. [MapTest 테스트](../../.artifacts/legion-burst-dust-20261126/editmode-MapTest.json) · [클라이언트 에셋 테스트](../../.artifacts/legion-burst-dust-20261126/editmode-ClientAssetTests.json)

### 빅뱅 핵에서 시작하는 산란광

- 메인 Legion에서 빅뱅 핵과 전장 먼지 사이에 있는 성운을 기존의 입체 성운 패스로 밝힌다. 빅뱅 이미지와 성운, 전장 먼지가 핵에서의 거리에 같은 빛결을 적용한다. 핵 주변에서 좁게 모인 빛은 전장 쪽으로 넓어진다. 성운으로 이어지는 빛을 강조하고 전장 먼지의 강도를 0.78에서 0.38로 낮췄다.
- Unity Editor에서 전투 카메라와 시뮬레이션 틱 40을 고정하고 빛결의 위상을 바꿔 비교했다. 핵 주변은 초기에 가장 밝고, 중간 성운과 전장 먼지는 뒤에 밝아졌다. 빅뱅 이미지와 전장 먼지의 산란을 끈 비교에서도 성운 경로의 청색 채널 중앙값이 44에서 58로 올라갔고 경로 옆은 33에서 37로 올랐다. 수치는 각 지점의 21×21px 영역에서 측정한 8비트 값이다. [핵 주변](../../.artifacts/legion-burst-propagation-20261126/battle-core.png) · [중간 성운](../../.artifacts/legion-burst-propagation-20261126/battle-mid.png) · [전장 먼지](../../.artifacts/legion-burst-propagation-20261126/battle-dust.png)
- Unity 컴파일과 배경 셰이더 진단에 오류가 없었다. EditMode에서 MapTest 관련 35건과 ClientAssetTests 7건이 통과했다. 실제 경기에서의 재생은 확인하지 않았다. [MapTest 테스트](../../.artifacts/legion-burst-propagation-20261126/editmode-MapTest.json) · [클라이언트 에셋 테스트](../../.artifacts/legion-burst-propagation-20261126/editmode-ClientAssetTests.json)

### 빅뱅과 전장 사이의 먼지층

- 빅뱅 높이부터 전장 가까이까지 옅은 먼지를 이어서 깔고, 기존 성운 노이즈로 중간에 짙은 층 두 곳을 둔다. 전장 가까이서는 추가 먼지를 줄여 유닛이 지나는 기존 먼지층과 잇는다. Legion 재질에서 기본 밀도 0.11, 뭉친 층의 추가 밀도 0.41을 적용했다.
- 빅뱅 산란광은 먼지의 밝기에만 영향을 준다. 에디터에서 같은 전투 카메라를 고정하고 빅뱅 조명을 끈 상태에서도 중간 먼지가 남는 것을 확인했다. 광원 반경 밖에서 먼지가 뒤쪽 빛을 가리는 EditMode 테스트도 통과했다. MapTest 관련 35건과 ClientAssetTests 7건이 통과했고, 실제 경기 재생은 확인하지 않았다. [전투 화면](../../.artifacts/legion-dust-density-20261126/battle-mid.png) · [조명만 끈 화면](../../.artifacts/legion-dust-density-20261126/unlit-with-layers.png) · [조명과 추가 먼지를 끈 화면](../../.artifacts/legion-dust-density-20261126/unlit-without-layers.png)

### URP 화면 합성으로 빅뱅 산란광 그리기

- 설명서의 전체 화면 산란 합성을 메인 Legion에 적용한다. 빅뱅 위치와 기존 먼지 밀도를 재사용한다. 카메라 깊이로 불투명 물체 앞까지 적분하고, 낮은 해상도의 산란 결과를 깊이에 맞춰 합성한다. 투명 유닛과 효과는 그 뒤에 그려 윤곽을 보존한다.
- PC 렌더러와 Legion 재질에서 켠다. 재질에서 끄면 기존 방식으로 돌아가며, MapTest와 모바일 렌더러는 기존 방식으로 그린다. 같은 카메라에서 재질을 켜고 끈 화면과 불투명 가림 시험을 비교한다.
- 2026-11-26에 Unity의 전체 화면 렌더 피처 주입 시점과 Render Graph 자원 연결 방식을 확인했다. 기존에 검토한 제작자 예제는 광원별 그림자를 계산하는 프러스텀 격자 방식을 사용한다. Legion에는 한 광원과 기존 성운 밀도에 맞춘 화면 적분을 구현한다. [Unity 전체 화면 렌더 피처](https://docs.unity3d.com/6000.0/Documentation/Manual/urp/renderer-features/renderer-feature-full-screen-pass.html) · [Unity Render Graph 렌더 패스](https://docs.unity3d.com/6000.0/Documentation/Manual/urp/render-graph-write-render-pass.html) · [제작자 예제](https://github.com/votizlov/unity-volumetric-urp)
- PC 렌더러에서 깊이 복사 뒤, 투명 재질의 굴절에 쓰는 색 복사 전에 합성했다. 기본 설정은 가로·세로 해상도를 각각 1/3로 줄여 최대 20개 시선 표본을 계산한다. 광원과 각 표본 사이의 먼지 밀도로 빛의 감쇠를 근사한다.
- 같은 전투 카메라와 시뮬레이션 틱 40으로 기존 방식과 새 방식을 비교했다. 새 방식에서는 화면 양옆의 푸른빛이 줄고 핵 근처에 빛이 더 모였다. 1280×720에서 유닛과 시설 윤곽을 확인했다. [기존 방식](../../.artifacts/legion-urp-volumetric-20261126/battle-legacy.png) · [새 방식](../../.artifacts/legion-urp-volumetric-20261126/battle-volumetric.png)
- Unity 컴파일과 셰이더 진단 오류가 없었다. 가까운 불투명 표식 뒤의 산란을 제외하고 먼 표식까지의 산란을 합성하는 테스트를 포함해 MapTest 36건과 ClientAssetTests 7건이 통과했다. 에디터에서 GPU 프로파일러 표본이 수집되지 않아 패스 비용을 확정하지 못했다. 실제 경기와 모바일 기기 실행은 이번에 비교하지 않았다. [깊이 테스트](../../.artifacts/legion-urp-volumetric-20261126/editmode-VolumetricComposite.json) · [Editor GPU 프로파일러 결과](../../.artifacts/legion-urp-volumetric-20261126/profile-active-volumetric.csv)

### 메인 전장 바깥의 검은 배경

- Legion의 카메라가 보는 광선을 유닛의 이동 기준면에 투영해, 실제 방의 전장 경계 안쪽에 별밭과 성운을 그린다. 경계 밖 배경은 검게 합성하며 배경에 더해지는 볼류메트릭 산란도 같은 경계를 적용한다.
- Unity Editor의 Legion 카메라에서 600m 전장의 동쪽과 모서리, 1680m 전장의 모서리를 비교했다. 안쪽 별밭이 보였고 경계에서 2m 이상 떨어진 바깥쪽 표본에는 배경 빛이 남지 않았다. 기존 산란과 볼류메트릭 산란에 대한 경계 테스트 2건, MapTest 관련 38건과 ClientAssetTests 8건이 통과했다. [600m 전장 동쪽](../../.artifacts/legion-space-edge-20261126/east-600.png) · [1680m 전장 모서리](../../.artifacts/legion-space-edge-20261126/corner-1680.png)

## 참고 자료

2026-11-23 기준으로 프로젝트의 `SpaceFogNoise`와 볼륨 안개의 저해상도 패스 구조를 재사용한다. Unity의 Render Graph 문서에서 카메라 타깃과 중간 텍스처의 연결을 확인했다. 공개 MIT 예제는 직교 카메라를 지원하지 않고, Asset Store 제품은 이 프리뷰보다 범위가 넓은 유료 도구다. 외부 코드와 패키지를 가져오지 않는다. [Unity Render Graph](https://docs.unity3d.com/6000.0/Documentation/Manual/urp/render-graph-write-render-pass.html) · [UnityVolumetricCloudsURP](https://github.com/jiaozi158/UnityVolumetricCloudsURP) · [Asset Store 성운 도구](https://assetstore.unity.com/packages/3d/environments/sci-fi/volumetric-nebula-generator-fly-through-3d-space-nebulae-urp-hdr-414068)

성운 후광에는 Hillaire의 논문에서 빛 투과와 산란 원리를 참고했다. MapTest의 두 렌더 패스와 3D 노이즈로 적용했다. [Production Ready Atmosphere Rendering](https://sebh.github.io/publications/egsr2020.pdf)

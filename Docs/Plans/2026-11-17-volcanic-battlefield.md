# 화산 전장 제작 계획

## 2026-11-18 전체 평지와 통행 승인

사용자는 중앙 암반의 이동 금지까지 해제하고 모든 지형을 통행 가능한 평지로 바꾸도록 승인했다. 공개 배치의 장애물 목록을 비우고 서버 이동·건설·증원·귀환과 클라이언트 예측·미니맵이 같은 결과를 사용한다. 정착 좌표와 기존 저장의 좌표를 유지하며, 구 클라이언트가 남은 장애물을 예측하지 않도록 접속 버전을 함께 갱신한다. 지면은 높이 0으로 만들고 플레이 영역 내부의 장식 암석도 제거한다.

바닥은 새로 제작한 검은 냉각 현무암 텍스처를 사용한다. 큰 판상 면, 각진 파쇄 경계, 방향성 있는 냉각 주름과 가는 주황 균열을 한 표면에 담고, 같은 표면에서 요철·거칠기·잔열을 유도한다. 기존 이미지의 대비만 조정하던 방식에서 생긴 갈색 얼룩과 낙서형 균열을 해결하는 것이 목적이다. 최종 검증은 실제 시뮬레이션의 옛 중앙 좌표 통과, PlayMode의 인게임 프리팹·카메라 캡처, 서버 회귀 검사로 수행한다.

## 2026-11-17 평지 디테일 개선 승인

사용자는 구역별 시안을 검토한 뒤 전체를 평지로 간주하고 표면 디테일부터 개선하도록 범위를 좁혔다. 아래 기존 물길·암반 제작 단계보다 이 승인 범위를 우선한다.

- 넓은 화산재와 현무암, 부분적으로 반사되는 냉각면을 월드 좌표로 혼합한다. 빈 정착 후보와 점유 후보에 같은 바닥을 표시한다.
- 유닛 축척에 맞춰 균열을 줄이고, 파쇄 흔적·기공·부분적인 짧은 주름으로 표면 크기의 단계를 만든다. 잔열은 드문 균열 끝에 낮게 표현한다.
- 실제 본진과 군단 아래의 넓은 면은 대비를 낮춰 실루엣과 접지 그림자가 읽히게 한다.
- 기존 Rock Face 04의 색상·노멀·거칠기를 재사용하고 표면 혼합 수치를 재질 인스펙터에 노출한다. 기존 자산의 CC0 조건은 이번 작업에서 다시 확인했다. [원본](https://polyhaven.com/a/rock_face_04) · [이용 조건](https://polyhaven.com/license)
- 실제 플레이 경로의 지면 재질 연결을 확인한다. 동일 카메라·조명·시설·군단의 수정 전후 화면을 1920×1080과 1280×720에서 비교하고, 확대 및 다른 위치에서 반복 무늬를 확인한다.
- 지형 높이와 맵 배치 변경은 보류한다. Unity 임포트·관련 EditMode 검사·실제 카메라 렌더를 각각 기록하며, 정지 캡처를 Play 성능 검증으로 보고하지 않는다.

2026-11-17 · Elemental Legion · 제작 계획

평지 개선 실행 기록 — `Battlefield.shader`에 선택형 화산재·현무암·냉각면 혼합을 추가하고 `VolcanicGround.mat`을 실제 배치가 있는 전장의 프리팹에 연결했다. 같은 카메라와 광원으로 기본·확대·이동 위치의 전후 이미지를 렌더링했고 5차 보정에서 큰 얼룩과 반복 주름을 줄였다. 격리 Unity 6000.6.0f1 프로젝트의 최종 EditMode 검사 4건이 통과했다. 결과는 `.artifacts/volcanic-battlefield/flat-ground-editmode-final.xml`, 캡처는 `.artifacts/volcanic-battlefield/project/.artifacts/volcanic-battlefield/volcanic-plain/captures/`에 있다. 오른쪽 재 영역과 현무암의 경계는 시안보다 부드럽고 파쇄 표현은 부족하다. Play에서의 연속 이동과 GPU 시간은 미검증이다.

**목표** 이 채팅에서 만든 인게임 시안의 검은 현무암, 주황빛 용암, 암반 틈의 증기를 실제 플레이 화면에 옮긴다. 시작 본진에서 군단을 볼 때는 굳은 현무암과 가는 장식 균열이 보인다. 중앙으로 이동하면 기존 암반 자리를 흐르는 용암과 낮은 현무암 둑이 나타난다.

**적용 대상** 현재 배치 1로 생성하는 메인 월드와 새 일반 LAN·인터넷 방이다. 배치 1을 복원할 때도 같은 좌표에 같은 화산 지형이 보인다. 배치 0으로 이관한 기존 월드와 데모는 기존 표시 경로를 사용한다. 운영 중인 메인 월드는 저장의 배치 번호로 적용 여부를 확인한다. [일반 월드 생성](../../server/Server/NetworkWorld.cs) · [저장과 복원](../../shared/Runtime/Sim/WorldCheckpoint.cs)

## 현재 구조

평지 후속 보정 기록 — v7은 암석 텍스처의 선형 밝기를 기준으로 재가 틈에 쌓이도록 혼합하고 중간·미세 크기의 암반 결을 조합한다. 둥근 등고선형 발광을 제거하고 냉각면 원본의 좁은 균열만 잔열에 사용한다. 기본·확대·다른 위치의 Unity D3D11 렌더를 확인했으며 `flat-ground-render-v7.log`는 종료 코드 0이다. 비교본은 `.artifacts/volcanic-battlefield/volcanic-plain-v5/`부터 `volcanic-plain-v7/`에 보존한다. 넓게 흐릿하던 면과 발광 군집은 개선됐지만 기본 줌에서는 표면의 크기·색 변화가 여전히 균일하다. 연속 이동과 GPU 성능은 미검증이다.

- 메인 월드의 한 변은 1,680m다. 2인 방은 720m에서 시작하고 인원에 따라 최대 1,680m까지 커진다. `WorldMapLayout`은 방 크기와 인원으로 정착·철수 후보와 중앙 남북의 원형 장애물 최대 두 개를 재현한다. 장애물 반경의 설정 상한은 65m이며, 정착·철수 구역과 초기 이동로의 여유에 따라 줄거나 배치에서 빠진다. [게임 데이터](../../shared/Data/gamedata.json) · [방 크기 계산](../../shared/Runtime/Data/GameRules.cs) · [전장 배치](../../shared/Runtime/Sim/WorldMapLayout.cs)
- 서버는 그 원을 방향 이동, 지점 이동의 우회, 유닛 합류와 건설 판정에 사용한다. 클라이언트는 접속 때 받은 배치 버전과 방 크기로 같은 원을 만들고, 이동 예측과 미니맵에도 전달한다. 화면에서 지점을 찍을 때는 렌더링된 암반 높이와 별개로 지면 `Y=0`에 명령을 투영한다. [서버 지형 등록](../../shared/Runtime/Sim/WorldState.cs) · [우회](../../shared/Runtime/Sim/BuildingNavigation.cs) · [건설](../../shared/Runtime/Sim/ConstructionSystem.cs) · [클라이언트 연결](../../client/Assets/_Project/Scripts/Runtime/Bootstrap/ClientBootstrap.cs)
- Unity는 `BattlefieldPresentation`에서 얕은 요철이 있는 바닥, 경계 장식 암석, 장애물마다 솟은 암반 메시를 만든다. 현무암의 색·노멀·거칠기와 젖은 표면은 기존 URP 셰이더에 연결돼 있다. 런타임 클라이언트는 카메라 연무를 끄고, 서버의 시야 판정과 미니맵 탐색 표시는 사용한다. [지형 생성](../../client/Assets/_Project/Scripts/Runtime/Legion/BattlefieldPresentation.cs) · [전장 셰이더](../../client/Assets/_Project/Shaders/Battlefield.shader) · [클라이언트 초기화](../../client/Assets/_Project/Scripts/Runtime/Bootstrap/ClientBootstrap.cs)
- `LegionCamera`의 높이 48m와 뒤쪽 거리 25m는 약 62.5°의 직교 시점을 만든다. 현재 설정에서 16:9 최대 줌아웃이 비추는 바닥은 약 107×68m다. 카메라를 시작 본진에 놓고 현재 배치로 계산하면 메인 월드의 정착 후보 30곳 모두에서 기존 장애물의 바닥 영역이 화면 밖이다. 이 수치는 지면 투영 계산이며 실제 캡처에서 대조한다. [카메라](../../client/Assets/_Project/Scripts/Runtime/Camera/LegionCamera.cs) · [인게임 프리팹](../../client/Assets/_Project/Prefabs/LegionClient.prefab)

## 지형과 판정

| 장소 | 실제 카메라에서 보여줄 모습 | 플레이 동작 |
| --- | --- | --- |
| 시작 본진과 일반 이동로 | 넓게 이어지는 검은 현무암 바닥, 낮은 대비의 가는 균열. 원시핵 아래와 건설 범위는 바닥 윤곽이 잘 읽히게 둔다. | 지형의 균열 위로 이동할 수 있다. 건설은 현재 범위·겹침 규칙을 따른다. |
| 기존 중앙 암반 자리 | 굽은 용암 물길과 식어 굳은 표면, 그 바깥을 두르는 낮고 층이 진 현무암 둑. 둑과 물길이 하나의 막힌 지대로 읽히게 한다. | 기존 원형 장애물 전체에서 이동과 건설이 막힌다. 방향 이동은 경계에서 멈추고, 반대편으로 지점 이동하면 우회한다. |
| 맵 바깥 | 경계 너머의 현무암 단층, 더 굵은 용암과 증기. 플레이 바닥의 끝선이 드러나게 둔다. | 현재 월드 경계가 이동 범위를 정한다. |

**구현 선택** 기존 원의 중심과 반경을 그대로 사용하고, 원 안에서만 용암 물길의 모양을 만든다. 물길 사이의 암반도 막혀 있으므로 평평한 이동로처럼 이어지는 면을 만들지 않는다. 플레이어가 경계를 판단할 때에는 밝기와 함께 단차, 굳은 바닥의 연속 여부, 둑의 실루엣을 본다. 이 배치라면 직선·우회 경로와 저장된 좌표는 기존 판정으로 재현되며, 서버 데이터와 패킷은 현재 버전을 사용한다.

## 사용할 자산과 기법

- 이미 가져온 Rock 08의 색상·노멀·거칠기 맵과 `Battlefield.shader`를 이용한다. 화산 바닥용 재질에서 검은 암반의 큰 색 변화, 거친 건조 지면, 균열 가장자리의 색을 조정한다. 증기는 프로젝트에 들어 있는 Particle Pack의 연기 텍스처로 만든다. [저장소 자산 기록](../third-party.md) · [Rock 08](https://polyhaven.com/a/rock_08) · [Poly Haven CC0 조건](https://polyhaven.com/license)
- 용암은 흐름 방향을 따라 텍스처가 천천히 움직이는 불투명 메시로 만든다. 붉게 빛나는 액체와 어두운 표면이 같은 깊이에서 겹쳐 깜빡이지 않도록 하나의 표면에서 섞는다. 옆 둑의 따뜻한 빛은 재질의 색 변화로 표현한다. 이 방식으로 Unity 6000.6.0f1·URP 17.6.0의 기존 조명과 실루엣을 활용한다. [Unity의 발광 재질 설명](https://docs.unity.com/en-us/engine/6000.6/manual/lighting-overview/ts-emissive-mats-not-rendering)
- 외부 후보는 2026-11-17에 확인했다. Daniel Ilett의 MIT 예제는 Unity 2022.3에서 만든 다각형 균열 표현을 참고할 수 있다. Asset Store의 Free Lava Shader 1.0은 Unity 2022.3 URP 호환과 표준 EULA가 표시돼 있다. 기존 월드 좌표와 암반의 실루엣에 맞추기 위해, 첫 제작에서는 프로젝트에 있는 표면 자산과 작은 전용 셰이더를 사용한다. [GitHub 예제와 라이선스](https://github.com/daniel-ilett/shaders-stylised-lava) · [Free Lava Shader의 배포 조건](https://assetstore.unity.com/packages/vfx/shaders/free-lava-shader-292492)

## 제작 순서

### 1. 실제 카메라로 기준 화면을 만든다

- [ ] 같은 `LegionClient`의 카메라, 시설, 원소, HUD로 현재 화면을 캡처한다. 첫 표본은 2인 방의 시작 본진, 두 번째 표본은 기존 중앙 암반의 서쪽 가장자리다. 두 번째 표본에는 색·크기 비교용 본진과 분대를 배치한다. 정식 월드의 정착 좌표는 현재 데이터를 사용한다.
- [ ] 시안처럼 검은 바닥에서 청록 원시핵과 원소의 작은 실루엣을 읽을 수 있는지, HUD와 분대 표식이 용암색에 묻히는지 비교한다. 1920×1080과 1280×720에서 카메라의 기본 위치와 줌 양 끝을 기록한다. 기존 HUD 프리뷰에는 별도 카메라 값과 바닥만 들어가 있으므로, 이번 캡처 표본은 실제 카메라와 `WorldMapLayout.Create`로 만든 2인 배치를 사용한다. [기존 캡처 도구](../../client/Assets/_Project/Scripts/Editor/UiPreviewRenderer.cs)

### 2. 한 구역에서 현무암과 용암을 맞춘다

- [ ] `client/Assets/_Project/Materials/BattlefieldGround.mat`를 바탕으로 같은 폴더에 `VolcanicGround.mat`를 만든다. 층리와 거친 질감은 노멀·거칠기로 표현한다. 장식 균열은 이어지는 굳은 지면 위에 어두운 적갈색 무늬로 그린다. 첫 표본에서 원시핵 바닥과 유닛 그림자가 끊기거나 떠 보이는지 확인한다.
- [ ] `BattlefieldPresentation`의 기존 장애물 렌더링에서 `MapObstacle.Position`과 `Radius`로 용암 바닥과 외곽 둑을 만든다. 둑의 바닥 윤곽은 이 원을 따라간다. 시험용으로 원 둘레를 64등분하면 최대 65m 반경에서 직선으로 연결한 변과 실제 원의 차이는 약 8cm다. 물길은 이 윤곽 안에서 굽고 갈라지며, 둑은 부서진 면을 낮게 쌓아 경계에 접근하는 유닛을 오래 가리지 않게 한다.
- [ ] `client/Assets/_Project/Shaders/VolcanicLava.shader`와 `client/Assets/_Project/Materials/VolcanicLava.mat`를 추가한다. 물길의 길이 방향 UV로 흐름을 표현하고, 표면은 기존 지면과 깊이가 겹치지 않게 배치한다. 기존 URP 렌더러가 참조하는 깊이와 노멀 입력도 확인한다. 밝기와 속도는 재질에서, 둑의 높이와 증기 밀도는 컴포넌트 인스펙터에서 조절한다. 증기는 암반 틈과 물길 굽이에만 두고, 물길의 외곽과 분대 표식이 동시에 보이도록 맞춘다.
- [ ] 카메라를 실제 경계에서 이동시키며 플레이어가 어디까지 갈 수 있다고 보는지 확인한다. 밝기를 줄인 화면과 증기가 겹친 화면에서도 굳은 장식 균열, 통행 가능한 바닥, 막힌 둑을 형태로 구별한다.

### 3. 배치 1의 플레이 경로에 연결한다

- [ ] `ClientBootstrap.ConfigureWorld`에서 `LegionPresentation.ConfigureGround`를 거쳐 들어오는 `WorldMapLayout`으로 화산 지형을 만든다. 재질 생성은 `BattlefieldArtSetup`, 참조 연결은 `IngameVisualArtSetup`과 `LegionClient.prefab`에서 처리한다. 배치 0에서 `layout`이 없을 때는 기존 재질과 표시 경로를 사용한다. [재질 생성](../../client/Assets/_Project/Scripts/Editor/BattlefieldArtSetup.cs) · [프리팹 연결](../../client/Assets/_Project/Scripts/Editor/IngameVisualArtSetup.cs) · [런타임 표시](../../client/Assets/_Project/Scripts/Runtime/Legion/LegionPresentation.cs)
- [ ] 맵 바깥쪽은 기존 경계 암석을 기반으로 현무암 단층과 용암 띠를 만든다. 플레이 영역을 가리는 큰 암석은 경계 바깥에 둔다. 지형 메시와 증기 발생점은 초기화할 때 만들고, 이후 물길의 흐름은 셰이더 시간으로 움직인다. 입장·재입장, 방 크기 변경 및 종료 때 `BattlefieldPresentation.Release`가 생성물만 정리하도록 확인한다.
- [ ] `BattlefieldPresentationTests`에서 배치 1의 용암 표면이 각 장애물 원 안에 있고, 배치 0에는 생성되지 않으며, 두 번 초기화·정리한 뒤 메시와 증기가 중복되지 않는지 검사한다. 기존 테스트로 바닥 범위, 기준 높이, 공유 재질 수명과 Unity 충돌체가 없는지도 확인한다. [EditMode 검사](../../client/Assets/_Project/Tests/EditMode/BattlefieldPresentationTests.cs)

### 4. 통행·건설·가독성을 실플레이에서 확인한다

- [ ] 메인 월드와 2인·3인·15인 일반 방에서 시작 본진, 중앙 물길, 맵 경계, 미니맵을 확인한다. 3인 방은 현재 수치에서 암반이 한 곳인 표본이다. LAN·인터넷 새 방과 재접속에서도 동일한 배치가 보이는지 확인한다. 배치 0 복원에서는 구형의 지형과 좌표가 재현돼야 한다.
- [ ] 둑의 여러 방향에서 방향 이동은 경계에서 멈추고, 반대편의 합법 지점으로 보내면 분대원과 증원이 모두 돌아 나오는지 확인한다. 기존 중앙·측면 통과, 초기 정착과 첫 채집, 귀환·철수 후보를 같은 시드에서 다시 확인한다. 건설은 기존 반경 검사를 거쳐 용암 구역에서 거절되고 비용을 차감하지 않아야 한다. 실제 시작 후보의 건설 범위는 장애물을 피하므로, 안쪽 배치 거절은 검증용 배치에서도 확인한다. 서버 회귀 검사는 저장소 루트에서 `dotnet test server/ElementalLegion.sln -m:1 -nodeReuse:false --filter FullyQualifiedName~MainWorldMapTests`로 실행한다. [서버의 경로·귀환·건설 검사](../../server/Tests/MainWorldMapTests.cs)
- [ ] 같은 카메라 위치·해상도·유닛 수로 Unity Profiler에서 전후 CPU·GPU 프레임 시간, 드로 콜, 삼각형 수와 GC 할당량을 기록한다. 물길을 가까이 볼 때, 증기와 유닛이 겹칠 때, 경계를 따라 이동할 때를 비교한다. Frame Debugger로 용암의 깊이 처리와 입자 패스를 확인한다. 비용이 크면 먼저 증기 수와 겹침을 줄이고 다시 잰다. [Unity URP 성능 검증](https://docs.unity.com/en-us/engine/6000.6/manual/render-pipelines/universal-render-pipeline/introduction/configure-for-better-performance)

**완료 기준** 시작 화면에서 본진과 군단이 읽히고, 중앙에서는 막힌 구역의 외곽을 판정 경계로 알아볼 수 있다. 원래 통과하던 경로와 저장된 위치에서 같은 동작을 재현한다. 두 해상도의 전후 캡처와 프레임 측정으로 용암 효과의 비용을 확인한다. 이 문서는 현행 소스와 합의한 범위를 기준으로 작성했으며, 제작 후의 Unity 화면·성능은 위 단계에서 확인한다.
